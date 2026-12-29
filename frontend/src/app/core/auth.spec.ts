import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  provideRouter,
  Router,
  RouterStateSnapshot,
  UrlTree,
} from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { authGuard, guestGuard, safeReturnUrl } from './auth.guards';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

const session = (accessToken: string) => ({
  accessToken,
  expiresAtUtc: '2030-01-01T00:00:00Z',
  user: {
    id: '1',
    email: 'a@example.com',
    displayName: 'A',
    emailConfirmed: true,
    createdAtUtc: '2026-01-01T00:00:00Z',
  },
});

const tick = () => new Promise((resolve) => setTimeout(resolve));

describe('Auth', () => {
  let auth: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function signIn(token = 'one') {
    const done = auth.login('a@example.com', 'Passw0rd');
    const req = http.expectOne('/api/auth/login');
    expect(req.request.withCredentials).toBe(true);
    expect(req.request.headers.get('X-DynaRes-Client')).toBe('web');
    req.flush(session(token));
    await done;
  }

  function runGuard(guard: typeof authGuard, url = '/dashboard') {
    const result = TestBed.runInInjectionContext(() =>
      guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );
    return result instanceof UrlTree ? TestBed.inject(Router).serializeUrl(result) : result;
  }

  it('sends visitors away from private pages', () => {
    expect(runGuard(authGuard)).toBe('/login?returnUrl=%2Fdashboard');
    expect(runGuard(guestGuard)).toBe(true);
  });

  it('lets signed-in users into private pages', async () => {
    await signIn();
    expect(runGuard(authGuard)).toBe(true);
    expect(runGuard(guestGuard)).toBe('/dashboard');
  });

  it('never stores the access token in the browser', async () => {
    await signIn('secret-token');
    expect(JSON.stringify({ ...localStorage })).not.toContain('secret-token');
    expect(sessionStorage.length).toBe(0);
  });

  it('refreshes once and retries after a 401', async () => {
    await signIn('old');
    const result = firstValueFrom(TestBed.inject(HttpClient).get('/api/resumes'));
    const first = http.expectOne('/api/resumes');
    expect(first.request.headers.get('Authorization')).toBe('Bearer old');
    first.flush(null, { status: 401, statusText: 'Unauthorized' });

    await tick();
    http.expectOne('/api/auth/refresh').flush(session('new'));
    await tick();
    const retry = http.expectOne('/api/resumes');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer new');
    retry.flush([]);
    expect(await result).toEqual([]);
  });

  it('clears the session on logout', async () => {
    await signIn();
    const done = auth.logout();
    http.expectOne('/api/auth/logout').flush(null);
    await done;
    expect(auth.isSignedIn()).toBe(false);
    expect(auth.accessToken).toBeNull();
  });

  it('only follows return URLs inside the app', () => {
    expect(safeReturnUrl('/settings')).toBe('/settings');
    expect(safeReturnUrl('//evil.example')).toBe('/dashboard');
    expect(safeReturnUrl('https://evil.example')).toBe('/dashboard');
  });
});
