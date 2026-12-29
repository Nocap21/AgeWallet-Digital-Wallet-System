import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  RouterStateSnapshot,
  UrlTree,
  provideRouter,
} from '@angular/router';
import { AUTH_SESSION_STORAGE_KEY } from '../services/auth.service';
import { adminRoleGuard, authGuard, guestGuard, userRoleGuard } from './auth.guard';

describe('auth guards', () => {
  const route = {} as ActivatedRouteSnapshot;
  const state = {} as RouterStateSnapshot;

  function setSession(role: 'User' | 'Admin', expiresOffsetMs: number): void {
    sessionStorage.setItem(
      AUTH_SESSION_STORAGE_KEY,
      JSON.stringify({
        token: 'jwt',
        expiresAt: new Date(Date.now() + expiresOffsetMs).toISOString(),
        user: {
          id: 1,
          email: 'u@example.com',
          fullName: 'User',
          role,
          createdAt: new Date().toISOString(),
        },
      }),
    );
  }

  beforeEach(() => {
    sessionStorage.clear();
  });

  function setup(): void {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideRouter([])],
    });
  }

  it('redirects unauthenticated users to /login', () => {
    setup();
    const res = TestBed.runInInjectionContext(() => authGuard(route, state));
    expect(res instanceof UrlTree).toBe(true);
    expect((res as UrlTree).toString()).toBe('/login');
  });

  it('treats a token past expiresAt as logged out', () => {
    setSession('User', -10_000);
    setup();

    const authRes = TestBed.runInInjectionContext(() => authGuard(route, state));
    expect((authRes as UrlTree).toString()).toBe('/login');

    const userRes = TestBed.runInInjectionContext(() => userRoleGuard(route, state));
    expect((userRes as UrlTree).toString()).toBe('/login');

    const guestRes = TestBed.runInInjectionContext(() => guestGuard(route, state));
    expect(guestRes).toBe(true);
  });

  it('enforces User and Admin roles', () => {
    setSession('User', 60_000);
    setup();

    expect(TestBed.runInInjectionContext(() => userRoleGuard(route, state))).toBe(true);
    const adminCheckForUser = TestBed.runInInjectionContext(() => adminRoleGuard(route, state));
    expect((adminCheckForUser as UrlTree).toString()).toBe('/wallet');

    TestBed.resetTestingModule();
    setSession('Admin', 60_000);
    setup();

    expect(TestBed.runInInjectionContext(() => adminRoleGuard(route, state))).toBe(true);
    const userCheckForAdmin = TestBed.runInInjectionContext(() => userRoleGuard(route, state));
    expect((userCheckForAdmin as UrlTree).toString()).toBe('/admin');
  });
});
