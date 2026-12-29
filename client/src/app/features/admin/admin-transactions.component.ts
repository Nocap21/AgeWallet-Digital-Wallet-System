import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { AdminTransactionDto } from '../../core/models/admin.models';
import { ParsedApiError, parseApiError } from '../../core/models/problem-details';
import { TransactionQueryParams } from '../../core/models/wallet.models';
import { AdminService } from '../../core/services/admin.service';
import {
  localDateToExclusiveToUtcIso,
  localDateToFromUtcIso,
} from '../../core/utils/transaction-query.utils';

@Component({
  selector: 'app-admin-transactions',
  imports: [ReactiveFormsModule, CurrencyPipe, DatePipe],
  templateUrl: './admin-transactions.component.html',
  styleUrl: './admin-transactions.component.css',
})
export class AdminTransactionsComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly adminService = inject(AdminService);

  readonly pageSize = 20;

  protected readonly loading = signal(true);
  protected readonly error = signal<ParsedApiError | null>(null);
  protected readonly filterError = signal<string | null>(null);

  protected readonly items = signal<AdminTransactionDto[]>([]);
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

  amountSign(tx: AdminTransactionDto): string {
    if (tx.type === 'Deposit') {
      return '+';
    }
    if (tx.type === 'Withdrawal') {
      return '−';
    }
    return '';
  }

  private loadTransactions(): void {
    this.loading.set(true);
    this.error.set(null);

    const { type, from, to } = this.filterForm.getRawValue();
    const query: TransactionQueryParams = {
      type: type || undefined,
      from: from ? localDateToFromUtcIso(from) : undefined,
      to: to ? localDateToExclusiveToUtcIso(to) : undefined,
      page: this.page(),
      pageSize: this.pageSize,
    };

    this.adminService.getTransactions(query).subscribe({
      next: (res) => {
        this.items.set(res.items);
        this.totalCount.set(res.totalCount);
        this.page.set(res.page);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.error.set(parseApiError(err));
      },
    });
  }
}
