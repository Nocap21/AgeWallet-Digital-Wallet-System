import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { AdminUserDto } from '../../core/models/admin.models';
import { ParsedApiError, parseApiError } from '../../core/models/problem-details';
import { AdminService } from '../../core/services/admin.service';

interface PendingWalletAction {
  user: AdminUserDto;
  freeze: boolean;
}

@Component({
  selector: 'app-admin-users',
  imports: [DatePipe],
  templateUrl: './admin-users.component.html',
  styleUrl: './admin-users.component.css',
})
export class AdminUsersComponent implements OnInit {
  private readonly adminService = inject(AdminService);

  protected readonly loading = signal(true);
  protected readonly error = signal<ParsedApiError | null>(null);
  protected readonly actionError = signal<ParsedApiError | null>(null);
  protected readonly actionSuccess = signal<string | null>(null);
  protected readonly users = signal<AdminUserDto[]>([]);

  protected readonly pendingConfirmation = signal<PendingWalletAction | null>(null);
  protected readonly processingWalletId = signal<number | null>(null);

  ngOnInit(): void {
    this.loadUsers();
  }

  loadUsers(): void {
    this.loading.set(true);
    this.error.set(null);

    this.adminService.getUsers().subscribe({
      next: (users) => {
        this.users.set(users);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.error.set(parseApiError(err));
      },
    });
  }

  requestStatusChange(user: AdminUserDto, freeze: boolean): void {
    if (user.walletId === null || this.processingWalletId() !== null) {
      return;
    }
    this.actionError.set(null);
    this.actionSuccess.set(null);
    this.pendingConfirmation.set({ user, freeze });
  }

  cancelStatusChange(): void {
    if (this.processingWalletId() !== null) {
      return;
    }
    this.pendingConfirmation.set(null);
  }

  confirmStatusChange(): void {
    const pending = this.pendingConfirmation();
    if (!pending || pending.user.walletId === null || this.processingWalletId() !== null) {
      return;
    }

    const walletId = pending.user.walletId;
    const freeze = pending.freeze;
    this.processingWalletId.set(walletId);
    this.actionError.set(null);
    this.actionSuccess.set(null);

    const request$ = freeze
      ? this.adminService.freezeWallet(walletId)
      : this.adminService.unfreezeWallet(walletId);

    request$.subscribe({
      next: (updatedWallet) => {
        this.users.update((list) =>
          list.map((u) =>
            u.walletId === updatedWallet.id ? { ...u, isFrozen: updatedWallet.isFrozen } : u,
          ),
        );
        this.processingWalletId.set(null);
        this.pendingConfirmation.set(null);
        this.actionSuccess.set(
          `Wallet #${updatedWallet.id} is now ${updatedWallet.isFrozen ? 'Frozen' : 'Active'}.`,
        );
      },
      error: (err) => {
        this.processingWalletId.set(null);
        this.pendingConfirmation.set(null);
        this.actionError.set(parseApiError(err));
      },
    });
  }

  walletStatusLabel(user: AdminUserDto): string {
    if (user.walletId === null) {
      return 'No wallet';
    }
    return user.isFrozen ? 'Frozen' : 'Active';
  }
}
