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
