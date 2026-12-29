import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AUTH_SESSION_STORAGE_KEY } from '../services/auth.service';
import { authInterceptor } from './auth.interceptor';

describe('authInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    sessionStorage.clear();
    sessionStorage.setItem(
      AUTH_SESSION_STORAGE_KEY,
      JSON.stringify({
        token: 'test-jwt-token',
        expiresAt: new Date(Date.now() + 60_000).toISOString(),
        user: {
          id: 1,
          email: 'user@example.com',
          fullName: 'Test User',
          role: 'User',
          createdAt: new Date().toISOString(),
        },
      }),
    );

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });

    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('adds Bearer token only to /api calls', () => {
    http.get('/api/wallet').subscribe();
    const apiReq = httpMock.expectOne('/api/wallet');
    expect(apiReq.request.headers.get('Authorization')).toBe('Bearer test-jwt-token');
    apiReq.flush({});

    http.get('https://example.com/public').subscribe();
    const extReq = httpMock.expectOne('https://example.com/public');
    expect(extReq.request.headers.has('Authorization')).toBe(false);
    extReq.flush({});
  });

  it('logs out and redirects to /login on 401 for non-login /api calls', () => {
    const navSpy = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    http.get('/api/wallet').subscribe({ error: () => {} });
    const req = httpMock.expectOne('/api/wallet');
    req.flush({}, { status: 401, statusText: 'Unauthorized' });

    expect(sessionStorage.getItem(AUTH_SESSION_STORAGE_KEY)).toBeNull();
    expect(navSpy).toHaveBeenCalledWith(['/login']);
  });

  it('does not log out or redirect on 401 from /api/auth/login', () => {
    const navSpy = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    http.post('/api/auth/login', {}).subscribe({ error: () => {} });
    const req = httpMock.expectOne('/api/auth/login');
    req.flush({}, { status: 401, statusText: 'Unauthorized' });

    expect(sessionStorage.getItem(AUTH_SESSION_STORAGE_KEY)).not.toBeNull();
    expect(navSpy).not.toHaveBeenCalled();
  });
});
