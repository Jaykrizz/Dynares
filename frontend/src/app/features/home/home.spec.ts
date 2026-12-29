import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Home } from './home';

describe('Home', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [Home],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('shows API and database status', async () => {
    const fixture = TestBed.createComponent(Home);
    http.expectOne('/api/system/status').flush({
      name: 'DynaRes',
      environment: 'Development',
      database: { connected: true, latestMigration: 'InitialCreate', pendingMigrations: 0 },
    });
    await fixture.whenStable();
    const text = (fixture.nativeElement as HTMLElement).textContent;
    expect(text).toContain('Connected');
    expect(text).toContain('InitialCreate');
  });

  it('reports when the API cannot be reached', async () => {
    const fixture = TestBed.createComponent(Home);
    http.expectOne('/api/system/status').flush(null, { status: 502, statusText: 'Bad Gateway' });
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Cannot reach the API');
  });
});
