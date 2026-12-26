export type PlatformTransactionType =
  | "RestaurantCommission"
  | "ShipperCommission"
  | "PlatformFee"
  | "VoucherSubsidy"
  | "AdminAdjustment"
  | "AdminWithdraw";

export interface PlatformFinanceSummaryDto {
  walletId: string;
  walletCode: string;
  balance: number;
  totalRestaurantCommission: number;
  totalShipperCommission: number;
  totalPlatformFee: number;
  totalVoucherSubsidy: number;
  totalWithdrawn: number;
  totalSettledGmv: number;
  totalRestaurantNetPayout: number;
  totalShipperNetPayout: number;
  totalPlatformNetRevenue: number;
  settledOrderCount: number;
  unsettledCompletedOrderCount: number;
  restaurantCommissionRate: number;
  shipperCommissionRate: number;
  platformFeePerOrder: number;
  shipperCodCreditLimit: number;
  totalShipperCodDebt: number;
  debtShipperCount: number;
  updatedAt: string;
  updatedByAdminId: string | null;
  updatedByAdminName: string | null;
}

export interface PlatformTransactionDto {
  id: string;
  orderId: string | null;
  orderCode: string | null;
  type: PlatformTransactionType | string;
  amount: number;
  balanceAfter: number;
  description: string;
  performedByAdminId: string | null;
  performedByAdminName: string | null;
  createdAt: string;
}

export interface OrderSettlementDto {
  id: string;
  orderId: string;
  orderCode: string;
  restaurantId: string;
  restaurantName: string;
  shipperId: string | null;
  paymentMethod: string;
  orderSubtotal: number;
  shippingFee: number;
  platformFee: number;
  voucherDiscountTotal: number;
  platformVoucherSubsidy: number;
  restaurantCommissionRate: number;
  shipperCommissionRate: number;
  restaurantCommissionAmount: number;
  shipperCommissionAmount: number;
  restaurantNetPayout: number;
  shipperNetPayout: number;
  platformNetRevenue: number;
  shipperCodDeductionAmount: number;
  partnerWalletsCredited: boolean;
  settledAt: string;
}

export interface UpdatePlatformFinanceSettingsRequest {
  restaurantCommissionRate: number;
  shipperCommissionRate: number;
  platformFeePerOrder: number;
  shipperCodCreditLimit?: number;
}

export interface PlatformWalletWithdrawRequest {
  amount: number;
  description: string;
}

export interface BackfillSettlementsResponseDto {
  settledCount: number;
  skippedCount: number;
  addedPlatformNetRevenue: number;
}

export interface ShipperCodDebtItemDto {
  shipperId: string;
  userId: string;
  fullName: string;
  phone: string;
  vehiclePlate: string;
  isActive: boolean;
  isAvailable: boolean;
  totalDeliveredOrders: number;
  walletBalance: number;
  currentCodDebt: number;
  codCreditLimit: number;
  availableCodCapacity: number;
  isCodLocked: boolean;
}

export interface SettleShipperCodDebtRequest {
  amount: number;
  description: string;
}

export interface ShipperCodWalletStatusDto {
  walletBalance: number;
  codCreditLimit: number;
  currentCodDebt: number;
  availableCodCapacity: number;
  isCodLocked: boolean;
  statusMessage: string;
}
