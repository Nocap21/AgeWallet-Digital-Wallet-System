import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ParsedApiError, parseApiError } from '../../../core/models/problem-details';
import {
  TransactionQueryParams,
  WalletTransactionDto,
} from '../../../core/models/wallet.models';
import { WalletService } from '../../../core/services/wallet.service';
import {
  localDateToExclusiveToUtcIso,
  localDateToFromUtcIso,
} from '../../../core/utils/transaction-query.utils';

@Component({
  selector: 'app-wallet-transactions',
  imports: [ReactiveFormsModule, CurrencyPipe, DatePipe, RouterLink],
  templateUrl: './wallet-transactions.component.html',
  styleUrl: './wallet-transactions.component.css',
})
export class WalletTransactionsComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly walletService = inject(WalletService);

  readonly pageSize = 20;

  protected readonly loading = signal(true);
  protected readonly walletNotFound = signal(false);
  protected readonly error = signal<ParsedApiError | null>(null);
  protected readonly filterError = signal<string | null>(null);

  protected readonly items = signal<WalletTransactionDto[]>([]);
  protected readonly totalCount = signal(0);
  protected readonly page = signal(1);
  protected readonly totalPages = computed(() =>
    Math.max(1, Math.ceil(this.totalCount() / this.pageSize)),
  );

  protected readonly filterForm = this.fb.nonNullable.group({
    type: [''],
    from: [''],
    to: [''],
  });

  ngOnInit(): void {
    this.loadTransactions();
  }

  applyFilters(): void {
    const { from, to } = this.filterForm.getRawValue();
    if (from && to && from > to) {
      this.filterError.set('"From" date must be on or before "To" date.');
      return;
    }
    this.filterError.set(null);
    this.page.set(1);
    this.loadTransactions();
  }

  resetFilters(): void {
    this.filterForm.reset({ type: '', from: '', to: '' });
    this.filterError.set(null);
    this.page.set(1);
    this.loadTransactions();
  }

  goToPage(nextPage: number): void {
    if (nextPage < 1 || nextPage > this.totalPages() || nextPage === this.page()) {
      return;
    }
    this.page.set(nextPage);
    this.loadTransactions();
  }

  directionLabel(tx: WalletTransactionDto): string {
    if (tx.type === 'Transfer') {
      return tx.direction === 'Credit' ? 'Incoming (Credit)' : 'Outgoing (Debit)';
    }
    return tx.direction;
  }

  amountSign(tx: WalletTransactionDto): '+' | '−' {
    if (tx.type === 'Transfer') {
      return tx.direction === 'Credit' ? '+' : '−';
    }
    return tx.type === 'Deposit' ? '+' : '−';
  }

  private loadTransactions(): void {
    this.loading.set(true);
    this.error.set(null);
    this.walletNotFound.set(false);

    const { type, from, to } = this.filterForm.getRawValue();
    const query: TransactionQueryParams = {
      type: type || undefined,
      from: from ? localDateToFromUtcIso(from) : undefined,
      to: to ? localDateToExclusiveToUtcIso(to) : undefined,
      page: this.page(),
      pageSize: this.pageSize,
    };

    this.walletService.getTransactions(query).subscribe({
      next: (res) => {
        this.items.set(res.items);
        this.totalCount.set(res.totalCount);
        this.page.set(res.page);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        if (err instanceof HttpErrorResponse && err.status === 404) {
          this.walletNotFound.set(true);
          this.items.set([]);
          this.totalCount.set(0);
          return;
        }
        this.error.set(parseApiError(err));
      },
    });
  }
}
