import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { AuthResponse, LoginRequest, RegisterRequest, UserDto } from '../models/auth.models';

export const AUTH_SESSION_STORAGE_KEY = 'age_wallet_auth';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly sessionSignal = signal<AuthResponse | null>(this.readValidSession());

  readonly currentUser = computed<UserDto | null>(() => {
    const session = this.getValidSession();
    return session?.user ?? null;
  });

  readonly isLoggedIn = computed<boolean>(() => this.getValidSession() !== null);

  readonly role = computed(() => this.currentUser()?.role ?? null);

  register(request: RegisterRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/register', request)
      .pipe(tap((res) => this.saveSession(res)));
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/login', request)
      .pipe(tap((res) => this.saveSession(res)));
  }

  logout(navigateToLogin = true): void {
    // Only remove the auth session; pending idempotency keys must persist across logout/re-login.
    sessionStorage.removeItem(AUTH_SESSION_STORAGE_KEY);
    this.sessionSignal.set(null);
    if (navigateToLogin) {
      void this.router.navigate(['/login']);
    }
  }

  getToken(): string | null {
    return this.getValidSession()?.token ?? null;
  }

  getUserId(): number | null {
    return this.getValidSession()?.user.id ?? null;
  }

  private saveSession(response: AuthResponse): void {
    sessionStorage.setItem(AUTH_SESSION_STORAGE_KEY, JSON.stringify(response));
    this.sessionSignal.set(response);
  }

  private getValidSession(): AuthResponse | null {
    const current = this.sessionSignal();
    if (!current) {
      return null;
    }

    if (this.isExpired(current.expiresAt)) {
      sessionStorage.removeItem(AUTH_SESSION_STORAGE_KEY);
      this.sessionSignal.set(null);
      return null;
    }

    return current;
  }

  private readValidSession(): AuthResponse | null {
    try {
      const raw = sessionStorage.getItem(AUTH_SESSION_STORAGE_KEY);
      if (!raw) {
        return null;
      }

      const parsed = JSON.parse(raw) as AuthResponse;
      if (!parsed?.token || !parsed?.expiresAt || !parsed?.user || this.isExpired(parsed.expiresAt)) {
        sessionStorage.removeItem(AUTH_SESSION_STORAGE_KEY);
        return null;
      }

      return parsed;
    } catch {
      sessionStorage.removeItem(AUTH_SESSION_STORAGE_KEY);
      return null;
    }
  }

  private isExpired(expiresAt: string): boolean {
    const expiresMs = Date.parse(expiresAt);
    return Number.isNaN(expiresMs) || expiresMs <= Date.now();
  }
}
