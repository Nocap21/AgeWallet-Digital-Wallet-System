import { HttpErrorResponse } from '@angular/common/http';

export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}

export interface ParsedApiError {
  message: string;
  fieldErrors: string[];
  isAmbiguousOutcome: boolean;
}

export const AMBIGUOUS_PAYMENT_MESSAGE =
  "We couldn't confirm this payment. Check your balance before trying again.";

export function isAmbiguousPaymentError(error: unknown): boolean {
  if (error instanceof HttpErrorResponse) {
    return error.status === 0 || error.status >= 500 || error.status === 408;
  }
  if (error instanceof Error && error.name === 'TimeoutError') {
    return true;
  }
  return false;
}

export function parseApiError(error: unknown, forPayment = false): ParsedApiError {
  if (forPayment && isAmbiguousPaymentError(error)) {
    return {
      message: AMBIGUOUS_PAYMENT_MESSAGE,
      fieldErrors: [],
      isAmbiguousOutcome: true,
    };
  }

  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return {
        message: 'Could not reach the server. Please check your connection and try again.',
        fieldErrors: [],
        isAmbiguousOutcome: false,
      };
    }

    const body = error.error as ProblemDetails | string | null | undefined;
    if (body && typeof body === 'object') {
      const fieldErrors: string[] = [];
      if (body.errors && typeof body.errors === 'object') {
        for (const key of Object.keys(body.errors)) {
          const messages = body.errors[key];
          if (Array.isArray(messages)) {
            for (const msg of messages) {
              if (typeof msg === 'string' && msg.trim().length > 0) {
                fieldErrors.push(msg);
              }
            }
          }
        }
      }

      const detail =
        typeof body.detail === 'string' && body.detail.trim().length > 0
          ? body.detail
          : typeof body.title === 'string' && body.title.trim().length > 0
            ? body.title
            : `Request failed (HTTP ${error.status}).`;

      return {
        message: detail,
        fieldErrors,
        isAmbiguousOutcome: false,
      };
    }

    if (typeof body === 'string' && body.trim().length > 0) {
      return {
        message: body,
        fieldErrors: [],
        isAmbiguousOutcome: false,
      };
    }

    return {
      message: `Request failed (HTTP ${error.status}).`,
      fieldErrors: [],
      isAmbiguousOutcome: false,
    };
  }

  return {
    message: 'Something went wrong. Please try again.',
    fieldErrors: [],
    isAmbiguousOutcome: false,
  };
}
