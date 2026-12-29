import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AUTH_SESSION_STORAGE_KEY, AuthService } from './auth.service';
import { IdempotencyKeyService } from './idempotency-key.service';

describe('IdempotencyKeyService', () => {
  let service: IdempotencyKeyService;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideRouter([])],
    });
    service = TestBed.inject(IdempotencyKeyService);
  });

  it('generates a UUID key and reuses it for matching inputs on network, timeout, 5xx, 401, 408, 429', () => {
    const key = service.getOrCreateKey(1, 'deposit', { amount: 100 });
    expect(key).toMatch(/^[0-9a-f-]{36}$/i);

    for (const status of [0, 500, 503, 401, 408, 429]) {
      service.handleError(1, 'deposit', new HttpErrorResponse({ status }));
      expect(service.getOrCreateKey(1, 'deposit', { amount: 100 })).toBe(key);
    }

    const timeoutErr = new Error('Timed out');
    timeoutErr.name = 'TimeoutError';
    service.handleError(1, 'deposit', timeoutErr);
    expect(service.getOrCreateKey(1, 'deposit', { amount: 100 })).toBe(key);
  });

  it('renews the key on success and on other 4xx errors (400, 404, 409, 422)', () => {
    const first = service.getOrCreateKey(1, 'withdraw', { amount: 50 });
    service.handleSuccess(1, 'withdraw');
    const second = service.getOrCreateKey(1, 'withdraw', { amount: 50 });
    expect(second).not.toBe(first);

    for (const status of [400, 404, 409, 422]) {
      const before = service.getOrCreateKey(1, 'withdraw', { amount: 50 });
      service.handleError(1, 'withdraw', new HttpErrorResponse({ status }));
      const after = service.getOrCreateKey(1, 'withdraw', { amount: 50 });
      expect(after).not.toBe(before);
    }
  });

  it('keeps separate pending keys for deposit, withdraw, and transfer', () => {
    const depKey = service.getOrCreateKey(1, 'deposit', { amount: 10 });
    const wdKey = service.getOrCreateKey(1, 'withdraw', { amount: 20 });
    const txKey = service.getOrCreateKey(1, 'transfer', {
      amount: 30,
      recipientEmail: 'bob@example.com',
    });

    expect(depKey).not.toBe(wdKey);
    expect(wdKey).not.toBe(txKey);
    expect(depKey).not.toBe(txKey);

    // Completing withdraw does not discard deposit or transfer keys
    service.handleSuccess(1, 'withdraw');
    expect(service.getOrCreateKey(1, 'deposit', { amount: 10 })).toBe(depKey);
    expect(
      service.getOrCreateKey(1, 'transfer', {
        amount: 30,
        recipientEmail: '  BOB@example.com ',
      }),
    ).toBe(txKey);
  });

  it('renews the key when amount or recipient changes', () => {
    const key1 = service.getOrCreateKey(1, 'transfer', {
      amount: 25,
      recipientEmail: 'alice@example.com',
    });

    const key2 = service.getOrCreateKey(1, 'transfer', {
      amount: 26,
      recipientEmail: 'alice@example.com',
    });
    expect(key2).not.toBe(key1);

    const key3 = service.getOrCreateKey(1, 'transfer', {
      amount: 26,
      recipientEmail: 'charlie@example.com',
    });
    expect(key3).not.toBe(key2);
  });

  it('persists pending keys in sessionStorage per user id and survives logout', () => {
    const user1Key = service.getOrCreateKey(1, 'deposit', { amount: 75 });
    const user2Key = service.getOrCreateKey(2, 'deposit', { amount: 75 });
    expect(user1Key).not.toBe(user2Key);

    sessionStorage.setItem(
      AUTH_SESSION_STORAGE_KEY,
      JSON.stringify({
        token: 'tok',
        expiresAt: new Date(Date.now() + 60_000).toISOString(),
        user: { id: 1, email: 'a@b.com', fullName: 'A', role: 'User', createdAt: '' },
      }),
    );

    const authService = TestBed.inject(AuthService);
    authService.logout(false);

    // Simulate page refresh by creating a new service instance
    const freshService = new IdempotencyKeyService();
    expect(freshService.getOrCreateKey(1, 'deposit', { amount: 75 })).toBe(user1Key);
    expect(freshService.getOrCreateKey(2, 'deposit', { amount: 75 })).toBe(user2Key);
  });
});
