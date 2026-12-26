import type { PaginationMeta } from './common';

export interface WalletBalanceResponse {
  balance: number;
}

export type WalletTransactionTypeName =
  | 'OrderRefund'
  | 'OrderPayment'
  | 'TopUp'
  | 'Withdraw'
  | 'RestaurantPayout'
  | 'ShipperPayout'
  | 'CodSettlementDeduction'
  | 'CodDebtRepayment'
  | 'WithdrawalRefund';

export interface WalletTransactionResponse {
  id: string;
  type: WalletTransactionTypeName;
  amount: number;
  balanceAfter: number;
  orderId: string | null;
  description: string;
  createdAt: string;
}

export interface WalletHistoryPage {
  data: WalletTransactionResponse[];
  meta: PaginationMeta;
}

export interface CreateWalletTopUpRequest {
  amount: number;
  method: 'VnPay' | 'BankTransfer';
  note?: string;
}

export interface WalletTopUpDto {
  id: string;
  referenceCode: string;
  userId: string;
  userFullName: string;
  userPhone: string;
  amount: number;
  method: 'VnPay' | 'BankTransfer' | string;
  status: 'Pending' | 'Completed' | 'Failed' | 'Cancelled' | string;
  note: string | null;
  gatewayTransactionNo: string | null;
  paymentUrl: string | null;
  reviewedByAdminName: string | null;
  createdAt: string;
  completedAt: string | null;
}

export interface CreateWithdrawalRequestDto {
  amount: number;
  bankName: string;
  bankAccountNumber: string;
  bankAccountHolder: string;
  userNote?: string;
}

export interface WithdrawalRequestDto {
  id: string;
  requestCode: string;
  userId: string;
  userFullName: string;
  userPhone: string;
  amount: number;
  bankName: string;
  bankAccountNumber: string;
  bankAccountHolder: string;
  status: 'Pending' | 'Approved' | 'Rejected' | string;
  userNote: string | null;
  adminNote: string | null;
  bankTransferReference: string | null;
  reviewedByAdminName: string | null;
  createdAt: string;
  reviewedAt: string | null;
}
