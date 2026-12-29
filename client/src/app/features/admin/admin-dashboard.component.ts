import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { AdminUserDto } from '../../core/models/admin.models';
import { ParsedApiError, parseApiError } from '../../core/models/problem-details';
import { AdminService } from '../../core/services/admin.service';

@Component({
  selector: 'app-admin-dashboard',
  imports: [RouterLink],
  templateUrl: './admin-dashboard.component.html',
  styleUrl: './admin-dashboard.component.css',
})
export class AdminDashboardComponent implements OnInit {
  private readonly adminService = inject(AdminService);

  protected readonly loading = signal(true);
  protected readonly error = signal<ParsedApiError | null>(null);
  protected readonly users = signal<AdminUserDto[]>([]);
  protected readonly totalTransactions = signal(0);

  protected readonly totalUsers = computed(() => this.users().length);
  protected readonly activeWallets = computed(
    () => this.users().filter((u) => u.walletId !== null && u.isFrozen === false).length,
  );
  protected readonly frozenWallets = computed(
    () => this.users().filter((u) => u.walletId !== null && u.isFrozen === true).length,
  );
  protected readonly usersWithoutWallet = computed(
    () => this.users().filter((u) => u.walletId === null).length,
  );

  ngOnInit(): void {
    this.loadOverview();
  }

  loadOverview(): void {
    this.loading.set(true);
    this.error.set(null);

    forkJoin({
      users: this.adminService.getUsers(),
      transactions: this.adminService.getTransactions({ page: 1, pageSize: 1 }),
    }).subscribe({
      next: ({ users, transactions }) => {
        this.users.set(users);
        this.totalTransactions.set(transactions.totalCount);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.error.set(parseApiError(err));
      },
    });
  }
}
