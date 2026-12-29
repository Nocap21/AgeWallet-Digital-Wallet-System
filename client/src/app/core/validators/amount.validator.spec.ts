import { FormControl } from '@angular/forms';
import { amountValidator } from './amount.validator';

describe('amountValidator', () => {
  const validator = amountValidator();

  it('allows null or empty values (handled by Validators.required)', () => {
    expect(validator(new FormControl(null))).toBeNull();
    expect(validator(new FormControl(''))).toBeNull();
  });

  it('allows valid positive amounts with up to 2 decimal places up to 1,000,000.00', () => {
    expect(validator(new FormControl(1))).toBeNull();
    expect(validator(new FormControl('10.5'))).toBeNull();
    expect(validator(new FormControl('99.99'))).toBeNull();
    expect(validator(new FormControl('1000000.00'))).toBeNull();
  });

  it('rejects 0 and negative amounts', () => {
    expect(validator(new FormControl(0))).toEqual({ minAmount: true });
    expect(validator(new FormControl(-5))).toEqual({ minAmount: true });
  });

  it('rejects amounts over 1,000,000.00', () => {
    expect(validator(new FormControl(1_000_000.01))).toEqual({ maxAmount: true });
  });

  it('rejects more than 2 decimal places', () => {
    expect(validator(new FormControl('10.123'))).toEqual({ maxDecimals: true });
    expect(validator(new FormControl('10.120'))).toEqual({ maxDecimals: true });
  });

  it('rejects non-numeric values', () => {
    expect(validator(new FormControl('abc'))).toEqual({ invalidNumber: true });
  });
});
