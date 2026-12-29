import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { routes } from '../../app.routes';
import { AUTH_SESSION_STORAGE_KEY } from '../../core/services/auth.service';
import { AdminDashboardComponent } from './admin-dashboard.component';

describe('Admin routes and dashboard', () => {
  function setSession(role: 'User' | 'Admin'): void {
    sessionStorage.setItem(
      AUTH_SESSION_STORAGE_KEY,
      JSON.stringify({
        token: 'jwt',
        expiresAt: new Date(Date.now() + 60_000).toISOString(),
        user: {
          id: 1,
          email: 'test@example.com',
          fullName: 'Test User',
          role,
          createdAt: new Date().toISOString(),
        },
      }),
    );
  }

  beforeEach(() => {
    sessionStorage.clear();
  });

  it('blocks unauthenticated and User role access to /admin routes', async () => {
    TestBed.configureTestingModule({
      providers: [provideRouter(routes), provideHttpClient(), provideHttpClientTesting()],
    });
    const router = TestBed.inject(Router);

    await router.navigateByUrl('/admin/users');
    expect(router.url).toBe('/login');

    TestBed.resetTestingModule();
    setSession('User');
    TestBed.configureTestingModule({
      providers: [provideRouter(routes), provideHttpClient(), provideHttpClientTesting()],
    });
    const userRouter = TestBed.inject(Router);

    await userRouter.navigateByUrl('/admin/transactions');
    expect(userRouter.url).toBe('/wallet');
  });

  it('allows Admin role access to /admin/users and /admin/transactions', async () => {
    setSession('Admin');
    TestBed.configureTestingModule({
      providers: [provideRouter(routes), provideHttpClient(), provideHttpClientTesting()],
    });
    const router = TestBed.inject(Router);

    await router.navigateByUrl('/admin/users');
    expect(router.url).toBe('/admin/users');

    await router.navigateByUrl('/admin/transactions');
    expect(router.url).toBe('/admin/transactions');
  });

  it('renders Total Transactions metric on AdminDashboardComponent', async () => {
    TestBed.configureTestingModule({
      imports: [AdminDashboardComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const httpMock = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AdminDashboardComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/admin/users').flush([
      {
        id: 1,
        email: 'admin@example.com',
        fullName: 'Admin',
        role: 'Admin',
        createdAt: '2026-12-28T08:00:00Z',
        walletId: null,
        isFrozen: null,
      },
      {
        id: 2,
        email: 'u@example.com',
        fullName: 'User',
        role: 'User',
        createdAt: '2026-12-28T09:00:00Z',
        walletId: 1,
        isFrozen: false,
      },
    ]);
    httpMock
      .expectOne((r) => r.url === '/api/admin/transactions' && r.params.get('pageSize') === '1')
      .flush({ items: [], totalCount: 42, page: 1, pageSize: 1 });

    fixture.detectChanges();
    await fixture.whenStable();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Total Transactions');
    expect(text).toContain('42');
    httpMock.verify();
  });
});
