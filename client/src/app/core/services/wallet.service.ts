import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  PagedResult,
  TransactionQueryParams,
  TransactionResultDto,
  TransferResultDto,
  WalletDto,
  WalletTransactionDto,
} from '../models/wallet.models';
import { buildTransactionQueryParams } from '../utils/transaction-query.utils';

@Injectable({ providedIn: 'root' })
export class WalletService {
  private readonly http = inject(HttpClient);

  getWallet(): Observable<WalletDto> {
    return this.http.get<WalletDto>('/api/wallet');
  }

  createWallet(): Observable<WalletDto> {
    return this.http.post<WalletDto>('/api/wallet', {});
  }

  deposit(amount: number, idempotencyKey: string): Observable<TransactionResultDto> {
    const headers = new HttpHeaders({ 'Idempotency-Key': idempotencyKey });
    return this.http.post<TransactionResultDto>('/api/wallet/deposit', { amount }, { headers });
  }

  withdraw(amount: number, idempotencyKey: string): Observable<TransactionResultDto> {
    const headers = new HttpHeaders({ 'Idempotency-Key': idempotencyKey });
    return this.http.post<TransactionResultDto>('/api/wallet/withdraw', { amount }, { headers });
  }

  transfer(
    recipientEmail: string,
    amount: number,
    idempotencyKey: string,
  ): Observable<TransferResultDto> {
    const headers = new HttpHeaders({ 'Idempotency-Key': idempotencyKey });
    return this.http.post<TransferResultDto>(
      '/api/transfers',
      { recipientEmail, amount },
      { headers },
    );
  }

  getTransactions(
    query: TransactionQueryParams = {},
  ): Observable<PagedResult<WalletTransactionDto>> {
    const params = buildTransactionQueryParams(query);
    return this.http.get<PagedResult<WalletTransactionDto>>('/api/wallet/transactions', {
      params,
    });
  }
}
