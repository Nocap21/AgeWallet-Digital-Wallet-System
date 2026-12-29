import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

export const MAX_AMOUNT = 1_000_000;

export function amountValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const raw = control.value;
    if (raw === null || raw === undefined || raw === '') {
      return null;
    }

    const str = String(raw).trim();
    if (str.length === 0) {
      return null;
    }

    const num = Number(str);
    if (!Number.isFinite(num)) {
      return { invalidNumber: true };
    }

    if (num <= 0) {
      return { minAmount: true };
    }

    if (num > MAX_AMOUNT) {
      return { maxAmount: true };
    }

    // Check at most 2 decimal places on the string representation
    // (handles inputs like 10.123, 10.120, or scientific notation)
    if (!/^\d+(\.\d{1,2})?$/.test(str) && Math.round(num * 100) !== num * 100) {
      return { maxDecimals: true };
    }

    const dotIndex = str.indexOf('.');
    if (dotIndex !== -1 && str.length - dotIndex - 1 > 2) {
      return { maxDecimals: true };
    }

    return null;
  };
}
