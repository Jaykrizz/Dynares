import {
  HttpErrorResponse,
  HttpHeaders,
  HttpInterceptorFn,
  HttpResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { of, throwError } from 'rxjs';
import { routes } from './app.routes';
import { authInterceptor } from './core/auth.interceptor';
import { AuthService } from './core/auth.service';
import { ResumeDetail } from './features/resumes/resume.model';

const PASSWORD = 'Str0ngPassw0rd';
const NOW = '2026-01-01T00:00:00Z';

/** A small in-memory stand-in for the DynaRes API. */
class FakeApi {
  user = {
    id: 'u1',
    email: 'pat@example.com',
    displayName: 'Pat',
    emailConfirmed: true,
    createdAtUtc: NOW,
  };
  settings = { requireEmailVerification: false, passwordResetAvailable: true };
  registered: unknown = null;
  verified = false;
  deleted = false;
  resumes: ResumeDetail[] = [];
  calls: string[] = [];
  private next = 1;

  readonly handle: HttpInterceptorFn = (req) => {
    const path = req.url.replace(/^.*\/api/, '');
    const key = `${req.method} ${path}`;
    this.calls.push(key);
    const body = req.body as any;
    const ok = (value: unknown, status = 200, headers?: HttpHeaders) =>
      of(new HttpResponse({ status, body: structuredClone(value), headers }));
    const fail = (status: number, error: unknown) =>
      throwError(() => new HttpErrorResponse({ status, error }));

    if (key === 'GET /system/status') {
      return ok({
        name: 'DynaRes',
        environment: 'Test',
        database: { connected: true, latestMigration: null, pendingMigrations: 0 },
      });
    }
    if (key === 'POST /auth/register') {
      if (this.settings.requireEmailVerification) {
        this.registered = body;
        return ok({ message: 'ok' }, 202);
      }
      if (this.registered) {
        return fail(409, {
          code: 'EmailTaken',
          messages: ['An account with this email already exists.'],
        });
      }
      this.registered = body;
      return ok({
        accessToken: 'token',
        expiresAtUtc: NOW,
        user: { ...this.user, emailConfirmed: false },
      });
    }
    if (key === 'GET /auth/settings') {
      return ok(this.settings);
    }
    if (key === 'POST /auth/forgot-password') {
      return ok({ message: 'ok' }, 202);
    }
    if (key === 'POST /auth/verify-email') {
      this.verified = true;
      return ok(null, 204);
    }
    if (key === 'POST /auth/login') {
      return body.password === PASSWORD
        ? ok({ accessToken: 'token', expiresAtUtc: NOW, user: this.user })
        : fail(401, {
            code: 'InvalidCredentials',
            messages: ['The email or password is incorrect.'],
          });
    }
    if (key === 'POST /auth/logout') {
      return ok(null, 204);
    }
    if (req.headers.get('Authorization') !== 'Bearer token') {
      return fail(401, {});
    }
    if (key === 'GET /resumes') {
      return ok({
        items: this.resumes,
        page: 1,
        pageSize: 12,
        totalCount: this.resumes.length,
        totalPages: 1,
      });
    }
    if (key === 'POST /resumes') {
      const resume: ResumeDetail = {
        id: `r${this.next++}`,
        title: body.title,
        templateKey: 'classic',
        version: 1,
        createdAtUtc: NOW,
        updatedAtUtc: NOW,
        content: {
          schemaVersion: 1,
          contact: {
            fullName: '',
            headline: '',
            email: '',
            phone: '',
            location: '',
            links: [],
            customFields: [],
          },
          sections: [
            {
              id: 'summary',
              type: 'summary',
              title: 'Summary',
              visible: true,
              text: '',
              entries: [],
              customFields: [],
            },
          ],
        },
      };
      this.resumes.push(resume);
      return ok(resume, 201);
    }
    if (key === 'GET /account/export') {
      return of(new HttpResponse({ status: 200, body: new Blob(['{}']) }));
    }
    if (key === 'DELETE /account/resumes') {
      if (body.password !== PASSWORD) {
        return fail(400, { messages: ['The password is incorrect.'] });
      }
      const deleted = this.resumes.length;
      this.resumes = [];
      return ok({ deleted });
    }
    if (key === 'DELETE /account') {
      this.deleted = true;
      return ok(null, 204);
    }

    const [, id, action, format] = path.match(/^\/resumes\/([^/]+)(?:\/(\w+))?(?:\/(\w+))?$/) ?? [];
    const resume = this.resumes.find((r) => r.id === id);
    if (!resume) {
      return fail(404, {});
    }
    if (action === 'export') {
      return of(
        new HttpResponse({
          status: 200,
          body: new Blob(['file']),
          headers: new HttpHeaders({
            'Content-Disposition': `attachment; filename=resume.${format}`,
          }),
        }),
      );
    }
    if (action === 'duplicate') {
      const copy = {
        ...structuredClone(resume),
        id: `r${this.next++}`,
        title: `${resume.title} (copy)`,
      };
      this.resumes.push(copy);
      return ok(copy, 201);
    }
    if (req.method === 'DELETE') {
      this.resumes = this.resumes.filter((r) => r !== resume);
      return ok(null, 204);
    }
    if (req.method === 'PUT' || req.method === 'PATCH') {
      Object.assign(resume, structuredClone(body), { version: resume.version + 1 });
    }
    return ok(resume);
  };
}

describe('User journeys', () => {
  let api: FakeApi;
  let harness: RouterTestingHarness;
  let downloads: string[];

  const root = () => harness.fixture.nativeElement as HTMLElement;
  const url = () => TestBed.inject(Router).url;

  async function settle(): Promise<void> {
    for (let i = 0; i < 5; i++) {
      harness.detectChanges();
      await harness.fixture.whenStable();
      await new Promise((r) => setTimeout(r));
    }
    harness.detectChanges();
  }

  async function go(path: string): Promise<void> {
    await harness.navigateByUrl(path);
    await settle();
  }

  async function type(selector: string, value: string): Promise<void> {
    const input = root().querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await settle();
  }

  async function click(label: string): Promise<void> {
    const target = [...root().querySelectorAll<HTMLElement>('button, a')].find(
      (el) => el.textContent?.trim() === label || el.getAttribute('aria-label') === label,
    );
    expect(target, `No button "${label}"`).toBeTruthy();
    target!.click();
    await settle();
  }

  async function signIn(): Promise<void> {
    await TestBed.inject(AuthService).login('pat@example.com', PASSWORD);
  }

  beforeEach(async () => {
    localStorage.clear();
    sessionStorage.clear();
    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe() {}
        disconnect() {}
      },
    );
    downloads = [];
    URL.createObjectURL = () => 'blob:test';
    URL.revokeObjectURL = () => undefined;
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      downloads.push(this.download);
    });
    api = new FakeApi();
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes, withComponentInputBinding()),
        provideHttpClient(withInterceptors([authInterceptor, api.handle])),
      ],
    });
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
    localStorage.clear();
    sessionStorage.clear();
  });

  async function signUp(): Promise<void> {
    await go('/signup');
    await type('#displayName', 'Pat');
    await type('#email', 'pat@example.com');
    await type('#password', PASSWORD);
    await type('#confirm', PASSWORD);
    await click('Sign up');
  }

  it('signs up straight to the dashboard when verification is off', async () => {
    await signUp();
    expect(url()).toBe('/dashboard');
    expect(root().textContent).not.toContain('Check your email');

    await go('/settings');
    expect(root().textContent).toContain('Member since');
    expect(root().textContent).not.toContain('Not verified');
  });

  it('says when an email is already used and signs nobody in', async () => {
    api.registered = {};
    await signUp();
    expect(url()).toBe('/signup');
    expect(root().textContent).toContain('An account with this email already exists.');
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(false);
  });

  it('explains when password reset has no email to use', async () => {
    api.settings.passwordResetAvailable = false;
    await go('/forgot-password');
    expect(root().textContent).toContain('Password reset is not available right now');
    expect(root().querySelector('form')).toBeNull();

    api.settings.passwordResetAvailable = true;
    await go('/login');
    await go('/forgot-password');
    await type('#email', 'pat@example.com');
    await click('Send reset link');
    expect(root().textContent).toContain('a reset link is on its way');
  });

  it('signs up and verifies an email', async () => {
    api.settings.requireEmailVerification = true;
    await signUp();
    expect(url()).toBe('/signup');
    expect(root().textContent).toContain('Check your email');
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(false);
    expect(api.registered).toEqual({
      email: 'pat@example.com',
      password: PASSWORD,
      displayName: 'Pat',
    });

    await go('/verify-email?userId=u1&token=abc');
    expect(api.verified).toBe(true);
  });

  it('sends visitors to log in and returns them afterwards', async () => {
    await go('/settings');
    expect(url()).toContain('/login');
    await type('#email', 'pat@example.com');
    await type('#password', 'wrong');
    await click('Log in');
    expect(root().textContent).toContain('The email or password is incorrect.');
    await type('#password', PASSWORD);
    await click('Log in');
    expect(url()).toBe('/settings');
  });

  it('creates, edits, styles, and downloads a resume', async () => {
    await signIn();
    await go('/dashboard');
    await click('New resume');
    await type('#new-title', 'Engineer');
    await click('Create');
    expect(url()).toBe('/resumes/r1');

    await type('#c-name', 'Pat Lee');
    await click('Design & template');
    root().querySelector<HTMLInputElement>('input[value=modern]')!.click();
    await settle();
    expect(root().querySelector('.doc')?.getAttribute('data-template')).toBe('modern');

    const font = root().querySelector<HTMLSelectElement>('#p-font')!;
    font.value = 'lora';
    font.dispatchEvent(new Event('change'));
    await settle();
    root().querySelector<HTMLButtonElement>('.preview-pane [aria-label="Larger text"]')!.click();
    await settle();
    expect(root().querySelector<HTMLSelectElement>('#d-font')!.value).toBe('lora');
    expect(root().querySelector<HTMLElement>('.doc')!.style.getPropertyValue('--r-font')).toContain(
      'Lora',
    );

    await click('Download PDF');
    await click('Download DOCX');
    expect(downloads).toEqual(['resume.pdf', 'resume.docx']);
    expect(api.resumes[0].content.contact.fullName).toBe('Pat Lee');
    expect(api.resumes[0].templateKey).toBe('modern');
    expect(api.resumes[0].content.style).toMatchObject({ font: 'lora', fontSize: 10.5 });
  });

  it('shows resume text as plain text', async () => {
    await signIn();
    await go('/dashboard');
    await click('New resume');
    await type('#new-title', '<b>Title</b>');
    await click('Create');
    await type('#c-name', '<i>Pat</i>');
    const name = root().querySelector('.name')!;
    expect(name.textContent).toBe('<i>Pat</i>');
    expect(name.children.length).toBe(0);
  });

  it('copies, renames, and deletes resumes from the dashboard', async () => {
    await signIn();
    await go('/dashboard');
    await click('New resume');
    await type('#new-title', 'First');
    await click('Create');
    await go('/dashboard');
    await click('Duplicate First');
    expect(api.resumes.map((r) => r.title)).toEqual(['First', 'First (copy)']);
    await click('Rename First');
    await type('#rename-r1', 'Renamed');
    await click('Save');
    expect(api.resumes[0].title).toBe('Renamed');
    await click('Delete Renamed');
    await click('Yes, delete');
    expect(api.resumes.map((r) => r.title)).toEqual(['First (copy)']);
  });

  it('exports data, deletes all resumes, and deletes the account', async () => {
    await signIn();
    await go('/dashboard');
    await click('New resume');
    await type('#new-title', 'Mine');
    await click('Create');
    await go('/settings');
    localStorage.setItem('dynares.draft.u1.r1', '{}');

    await click('Download my data');
    expect(downloads).toEqual(['dynares-data.json']);

    await click('Delete all resumes');
    await type('#clear-password', 'wrong');
    await click('Yes, delete all resumes');
    expect(root().textContent).toContain('The password is incorrect.');
    await type('#clear-password', PASSWORD);
    await click('Yes, delete all resumes');
    expect(root().textContent).toContain('Deleted 1 resume.');
    expect(localStorage.getItem('dynares.draft.u1.r1')).toBeNull();

    sessionStorage.setItem('dynares.ai.u1', '{}');
    await click('Delete account');
    await type('#delete-password', PASSWORD);
    await click('Delete my account');
    expect(api.deleted).toBe(true);
    expect(url()).toBe('/');
    expect(sessionStorage.getItem('dynares.ai.u1')).toBeNull();
  });
});
