export interface AdminUserDto {
  id: number;
  email: string;
  fullName: string;
  role: string;
  createdAt: string;
  walletId: number | null;
  isFrozen: boolean | null;
}

export interface AdminTransactionDto {
  id: number;
  type: string;
  amount: number;
  fromWalletId: number | null;
  fromUserName: string | null;
  fromUserEmail: string | null;
  toWalletId: number | null;
  toUserName: string | null;
  toUserEmail: string | null;
  createdAt: string;
}
