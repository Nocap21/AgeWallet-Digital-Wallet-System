import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AdminTransactionDto, AdminUserDto } from '../models/admin.models';
import { PagedResult, TransactionQueryParams, WalletDto } from '../models/wallet.models';
import { buildTransactionQueryParams } from '../utils/transaction-query.utils';

@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);

  getUsers(): Observable<AdminUserDto[]> {
    return this.http.get<AdminUserDto[]>('/api/admin/users');
  }

  freezeWallet(walletId: number): Observable<WalletDto> {
    return this.http.post<WalletDto>(`/api/admin/wallets/${walletId}/freeze`, {});
  }

  unfreezeWallet(walletId: number): Observable<WalletDto> {
    return this.http.post<WalletDto>(`/api/admin/wallets/${walletId}/unfreeze`, {});
  }

  getTransactions(
    query: TransactionQueryParams = {},
  ): Observable<PagedResult<AdminTransactionDto>> {
    const params = buildTransactionQueryParams(query);
    return this.http.get<PagedResult<AdminTransactionDto>>('/api/admin/transactions', {
      params,
    });
  }
}
