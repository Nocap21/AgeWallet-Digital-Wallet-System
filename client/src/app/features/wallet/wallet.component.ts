import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  AMBIGUOUS_PAYMENT_MESSAGE,
  ParsedApiError,
  isAmbiguousPaymentError,
  parseApiError,
} from '../../core/models/problem-details';
import { WalletDto } from '../../core/models/wallet.models';
import { AuthService } from '../../core/services/auth.service';
import {
  IdempotencyKeyService,
  MoneyOperation,
} from '../../core/services/idempotency-key.service';
import { WalletService } from '../../core/services/wallet.service';
import { amountValidator } from '../../core/validators/amount.validator';

interface TransferConfirmation {
  recipientEmail: string;
  amount: number;
}

@Component({
  selector: 'app-wallet',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './wallet.component.html',
  styleUrl: './wallet.component.css',
})
export class WalletComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly walletService = inject(WalletService);
  private readonly idempotencyKeyService = inject(IdempotencyKeyService);

  private readonly inrFormatter = new Intl.NumberFormat('en-IN', {
    style: 'currency',
    currency: 'INR',
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });

  protected readonly loadingWallet = signal(true);
  protected readonly walletNotFound = signal(false);
  protected readonly creatingWallet = signal(false);
  protected readonly wallet = signal<WalletDto | null>(null);
  protected readonly walletError = signal<ParsedApiError | null>(null);

  protected readonly depositing = signal(false);
  protected readonly depositError = signal<ParsedApiError | null>(null);
  protected readonly depositSuccess = signal<string | null>(null);

  protected readonly withdrawing = signal(false);
  protected readonly withdrawError = signal<ParsedApiError | null>(null);
  protected readonly withdrawSuccess = signal<string | null>(null);

  protected readonly transferring = signal(false);
  protected readonly transferError = signal<ParsedApiError | null>(null);
  protected readonly transferSuccess = signal<string | null>(null);
  protected readonly transferConfirmation = signal<TransferConfirmation | null>(null);

  protected readonly depositForm = this.fb.nonNullable.group({
    amount: ['', [Validators.required, amountValidator()]],
  });

  protected readonly withdrawForm = this.fb.nonNullable.group({
    amount: ['', [Validators.required, amountValidator()]],
  });

  protected readonly transferForm = this.fb.nonNullable.group({
    recipientEmail: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    amount: ['', [Validators.required, amountValidator()]],
  });

  ngOnInit(): void {
    this.loadWallet();
  }

  loadWallet(): void {
    this.loadingWallet.set(true);
    this.walletError.set(null);

    this.walletService.getWallet().subscribe({
      next: (w) => {
        this.wallet.set(w);
        this.walletNotFound.set(false);
        this.loadingWallet.set(false);
      },
      error: (err) => {
        this.loadingWallet.set(false);
        if (err instanceof HttpErrorResponse && err.status === 404) {
          this.wallet.set(null);
          this.walletNotFound.set(true);
          return;
        }
        this.walletError.set(parseApiError(err));
      },
    });
  }

  createWallet(): void {
    this.creatingWallet.set(true);
    this.walletError.set(null);

    this.walletService.createWallet().subscribe({
      next: (w) => {
        this.wallet.set(w);
        this.walletNotFound.set(false);
        this.creatingWallet.set(false);
      },
      error: (err) => {
        this.creatingWallet.set(false);
        this.walletError.set(parseApiError(err));
      },
    });
  }

  submitDeposit(): void {
    this.depositError.set(null);
    this.depositSuccess.set(null);
    if (this.depositForm.invalid) {
      this.depositForm.markAllAsTouched();
      return;
    }

    const userId = this.authService.getUserId();
    if (userId === null) {
      return;
    }

    const amount = Number(this.depositForm.controls.amount.value);
    const key = this.idempotencyKeyService.getOrCreateKey(userId, 'deposit', { amount });

    this.depositing.set(true);
    this.walletService.deposit(amount, key).subscribe({
      next: (res) => {
        this.depositing.set(false);
        this.idempotencyKeyService.handleSuccess(userId, 'deposit');
        this.updateBalance(res.balanceAfter);
        this.depositSuccess.set(`Deposited ${this.formatInr(res.amount)}.`);
        this.depositForm.reset({ amount: '' });
      },
      error: (err) => {
        this.depositing.set(false);
        this.handleMoneyError(userId, 'deposit', err, this.depositError);
      },
    });
  }

  submitWithdraw(): void {
    this.withdrawError.set(null);
    this.withdrawSuccess.set(null);
    if (this.withdrawForm.invalid) {
      this.withdrawForm.markAllAsTouched();
      return;
    }

    const userId = this.authService.getUserId();
    if (userId === null) {
      return;
    }

    const amount = Number(this.withdrawForm.controls.amount.value);
    const key = this.idempotencyKeyService.getOrCreateKey(userId, 'withdraw', { amount });

    this.withdrawing.set(true);
    this.walletService.withdraw(amount, key).subscribe({
      next: (res) => {
        this.withdrawing.set(false);
        this.idempotencyKeyService.handleSuccess(userId, 'withdraw');
        this.updateBalance(res.balanceAfter);
        this.withdrawSuccess.set(`Withdrew ${this.formatInr(res.amount)}.`);
        this.withdrawForm.reset({ amount: '' });
      },
      error: (err) => {
        this.withdrawing.set(false);
        this.handleMoneyError(userId, 'withdraw', err, this.withdrawError);
      },
    });
  }

  reviewTransfer(): void {
    this.transferError.set(null);
    this.transferSuccess.set(null);
    if (this.transferForm.invalid) {
      this.transferForm.markAllAsTouched();
      return;
    }

    const raw = this.transferForm.getRawValue();
    this.transferConfirmation.set({
      recipientEmail: raw.recipientEmail.trim().toLowerCase(),
      amount: Number(raw.amount),
    });
  }

  cancelTransferConfirmation(): void {
    this.transferConfirmation.set(null);
  }

  confirmTransfer(): void {
    const confirmation = this.transferConfirmation();
    if (!confirmation) {
      return;
    }

    const userId = this.authService.getUserId();
    if (userId === null) {
      return;
    }

    this.transferError.set(null);
    this.transferSuccess.set(null);

    const key = this.idempotencyKeyService.getOrCreateKey(userId, 'transfer', {
      amount: confirmation.amount,
      recipientEmail: confirmation.recipientEmail,
    });

    this.transferring.set(true);
    this.walletService.transfer(confirmation.recipientEmail, confirmation.amount, key).subscribe({
      next: (res) => {
        this.transferring.set(false);
        this.idempotencyKeyService.handleSuccess(userId, 'transfer');
        this.updateBalance(res.balanceAfter);
        this.transferSuccess.set(
          `Sent ${this.formatInr(res.amount)} to ${res.recipientEmail}.`,
        );
        this.transferConfirmation.set(null);
        this.transferForm.reset({ recipientEmail: '', amount: '' });
      },
      error: (err) => {
        this.transferring.set(false);
        this.handleMoneyError(userId, 'transfer', err, this.transferError);
      },
    });
  }

  formatInr(amount: number): string {
    return this.inrFormatter.format(amount);
  }

  getAmountErrorMessage(control: FormControl<string>): string | null {
    if (!control.touched || !control.errors) {
      return null;
    }
    if (control.errors['required']) {
      return 'Amount is required.';
    }
    if (control.errors['invalidNumber']) {
      return 'Enter a valid number.';
    }
    if (control.errors['minAmount']) {
      return 'Amount must be greater than 0.';
    }
    if (control.errors['maxAmount']) {
      return 'Amount must be at most ₹10,00,000.00.';
    }
    if (control.errors['maxDecimals']) {
      return 'Amount can have at most 2 decimal places.';
    }
    return 'Invalid amount.';
  }

  private handleMoneyError(
    userId: number,
    operation: MoneyOperation,
    error: unknown,
    targetErrorSignal: ReturnType<typeof signal<ParsedApiError | null>>,
  ): void {
    this.idempotencyKeyService.handleError(userId, operation, error);

    if (isAmbiguousPaymentError(error)) {
      this.loadWallet();
      targetErrorSignal.set({
        message: AMBIGUOUS_PAYMENT_MESSAGE,
        fieldErrors: [],
        isAmbiguousOutcome: true,
      });
      return;
    }

    targetErrorSignal.set(parseApiError(error, true));
  }

  private updateBalance(balanceAfter: number): void {
    const current = this.wallet();
    if (current) {
      this.wallet.set({ ...current, balance: balanceAfter });
    }
  }
}
