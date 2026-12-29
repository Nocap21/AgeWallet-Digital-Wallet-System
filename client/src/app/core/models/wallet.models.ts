export interface WalletDto {
  id: number;
  balance: number;
  isFrozen: boolean;
  createdAt: string;
}

export interface MoneyAmountRequest {
  amount: number;
}

export interface TransferRequest {
  recipientEmail: string;
  amount: number;
}

export interface TransactionResultDto {
  transactionId: number;
  type: string;
  amount: number;
  balanceAfter: number;
  createdAt: string;
}

export interface TransferResultDto {
  transactionId: number;
  type: string;
  amount: number;
  balanceAfter: number;
  recipientEmail: string;
  createdAt: string;
}

export type TransactionType = 'Deposit' | 'Withdrawal' | 'Transfer';
export type TransactionDirection = 'Credit' | 'Debit';

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface WalletTransactionDto {
  id: number;
  type: TransactionType | string;
  direction: TransactionDirection | string;
  amount: number;
  balanceAfter: number;
  counterpartyName: string | null;
  counterpartyEmail: string | null;
  createdAt: string;
}

export interface TransactionQueryParams {
  type?: string;
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
}
