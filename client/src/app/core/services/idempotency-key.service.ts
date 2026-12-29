import { HttpErrorResponse } from '@angular/common/http';
import { Injectable } from '@angular/core';

export type MoneyOperation = 'deposit' | 'withdraw' | 'transfer';

export interface MoneyRequestInputs {
  amount: number;
  recipientEmail?: string;
}

interface PendingKeyEntry {
  key: string;
  amount: number;
  recipientEmail?: string;
}

@Injectable({ providedIn: 'root' })
export class IdempotencyKeyService {
  getOrCreateKey(userId: number, operation: MoneyOperation, inputs: MoneyRequestInputs): string {
    const normalized = this.normalizeInputs(inputs);
    const storageKey = this.storageKey(userId, operation);
    const existing = this.readEntry(storageKey);

    if (
      existing &&
      existing.amount === normalized.amount &&
      existing.recipientEmail === normalized.recipientEmail
    ) {
      return existing.key;
    }

    const key = crypto.randomUUID();
    const entry: PendingKeyEntry = {
      key,
      amount: normalized.amount,
      ...(normalized.recipientEmail !== undefined
        ? { recipientEmail: normalized.recipientEmail }
        : {}),
    };
    sessionStorage.setItem(storageKey, JSON.stringify(entry));
    return key;
  }

  handleSuccess(userId: number, operation: MoneyOperation): void {
    sessionStorage.removeItem(this.storageKey(userId, operation));
  }

  handleError(userId: number, operation: MoneyOperation, error: unknown): void {
    if (error instanceof HttpErrorResponse) {
      const status = error.status;
      // Keep the same key on network errors (0), timeouts (408), auth expiry (401), rate limit (429), and 5xx.
      if (status === 0 || status >= 500 || status === 401 || status === 408 || status === 429) {
        return;
      }

      if (status >= 400 && status < 500) {
        sessionStorage.removeItem(this.storageKey(userId, operation));
      }
      return;
    }

    // Non-HTTP errors (e.g., TimeoutError) keep the pending key.
  }

  getPendingKey(userId: number, operation: MoneyOperation): string | null {
    return this.readEntry(this.storageKey(userId, operation))?.key ?? null;
  }

  private storageKey(userId: number, operation: MoneyOperation): string {
    return `age_wallet_idempotency:${userId}:${operation}`;
  }

  private normalizeInputs(inputs: MoneyRequestInputs): {
    amount: number;
    recipientEmail?: string;
  } {
    return {
      amount: Number(inputs.amount),
      recipientEmail:
        inputs.recipientEmail !== undefined
          ? inputs.recipientEmail.trim().toLowerCase()
          : undefined,
    };
  }

  private readEntry(storageKey: string): PendingKeyEntry | null {
    try {
      const raw = sessionStorage.getItem(storageKey);
      if (!raw) {
        return null;
      }
      const parsed = JSON.parse(raw) as PendingKeyEntry;
      if (!parsed?.key || typeof parsed.amount !== 'number') {
        return null;
      }
      return parsed;
    } catch {
      return null;
    }
  }
}
