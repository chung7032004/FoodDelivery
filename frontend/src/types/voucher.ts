export type VoucherScope = 0 | 1; // 0: Platform, 1: Restaurant
export type VoucherDiscountType = 0 | 1 | 2; // 0: Percentage, 1: FixedAmount, 2: FreeShip
export type VoucherStatus = 'Upcoming' | 'Active' | 'Paused' | 'Depleted' | 'Expired';

export interface VoucherItem {
  id: string;
  code: string;
  title: string;
  description: string | null;
  scope: VoucherScope;
  restaurantId: string | null;
  restaurantName: string | null;
  discountType: VoucherDiscountType;
  discountValue: number;
  maxDiscountAmount: number | null;
  minOrderAmount: number;
  firstOrderOnly: boolean;
  startAt: string;
  endAt: string;
  usageLimit: number | null;
  usedCount: number;
  usageLimitPerUser: number;
  isActive: boolean;
  status: VoucherStatus;
  createdAt: string;
}

export interface AvailableVoucher extends VoucherItem {
  isEligible: boolean;
  ineligibleReason: string | null;
  estimatedFoodDiscount: number;
  estimatedShippingDiscount: number;
  estimatedTotalDiscount: number;
  userUsedCount: number;
}

export interface CreateVoucherRequest {
  code: string;
  title: string;
  description?: string;
  discountType: VoucherDiscountType;
  discountValue: number;
  maxDiscountAmount?: number | null;
  minOrderAmount: number;
  firstOrderOnly: boolean;
  startAt: string;
  endAt: string;
  usageLimit?: number | null;
  usageLimitPerUser: number;
  isActive: boolean;
}

export interface UpdateVoucherRequest {
  title: string;
  description?: string;
  discountType: VoucherDiscountType;
  discountValue: number;
  maxDiscountAmount?: number | null;
  minOrderAmount: number;
  firstOrderOnly: boolean;
  startAt: string;
  endAt: string;
  usageLimit?: number | null;
  usageLimitPerUser: number;
  isActive: boolean;
}

export interface VoucherPreviewRequest {
  code: string;
  restaurantId: string;
  subtotal: number;
  shippingFee: number;
}

export interface VoucherPreviewResponse {
  voucherId: string;
  code: string;
  title: string;
  scope: VoucherScope;
  discountType: VoucherDiscountType;
  foodDiscountAmount: number;
  shippingDiscountAmount: number;
  totalDiscountAmount: number;
  finalTotalAmount: number;
}
