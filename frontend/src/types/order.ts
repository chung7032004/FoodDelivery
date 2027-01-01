import type { SelectedModifierSnapshot } from "./modifier";

export type ShippingService = "Standard" | "Express";
export type PaymentMethod = 0 | 1 | 2 | 3 | 4; // 0: Cash, 1: Card, 2: Momo, 3: VnPay, 4: Wallet
export type OrderStatus = 'pending' | 'preparing' | 'delivering' | 'completed' | 'cancelled';

export interface CheckoutRequest {
  addressId: string;
  cartItemIds: string[];
  shippingService: ShippingService;
  paymentMethod: PaymentMethod;
  voucherCode?: string;
  note?: string;
}

export interface BuyNowRequest {
  productId: string;
  quantity: number;
  modifierOptionIds?: string[];
  addressId: string;
  shippingService: ShippingService;
  paymentMethod: PaymentMethod;
  voucherCode?: string;
  note?: string;
}

export interface DirectOrderItemRequest {
  productId: string;
  quantity: number;
  modifierOptionIds?: string[];
}

export interface DirectOrderRequest {
  items: DirectOrderItemRequest[];
  addressId: string;
  shippingService: ShippingService;
  paymentMethod: PaymentMethod;
  voucherCode?: string;
  note?: string;
}

export interface CreatedOrder {
  orderId: string;
  orderCode: string;
  status: number;
  subtotal: number;
  foodDiscountAmount?: number;
  shippingDiscountAmount?: number;
  totalDiscountAmount?: number;
  voucherCode?: string | null;
  totalAmount: number;
  shippingFee: number;
  platformFee?: number;
  estimatedDeliveryTime: string;
  paymentUrl?: string;
}

export interface ShippingFeeEstimate {
  shippingFee: number;
  platformFee?: number;
  distance: number;
  estimatedMinutes: number;
}

export interface OrderHistoryItem {
  orderId: string;
  orderCode: string;
  createdAt: string;
  subtotal: number;
  totalAmount: number;
  shippingFee: number;
  estimatedDeliveryTime: string | null;
  currentStatus: number | string;
  paymentMethod?: number | string;
  paymentStatus?: number | string;
  paymentExpiresAt?: string | null;
}

export interface RetryVnPayPaymentResponse {
  orderId: string;
  orderCode: string;
  paymentUrl: string;
  paymentExpiresAt: string;
}

export interface OrderItemDetail {
  orderItemId: string;
  productName: string;
  productImage: string;
  quantity: number;
  unitPrice: number;
  totalPrice: number;
  isRemoved: boolean;
  isReviewed: boolean;
  removeReason: string | null;
  modifiers?: SelectedModifierSnapshot[];
}

export interface OrderStatusHistory {
  status: number | string;
  changedAt: string;
  changedBy: string;
  note: string;
}

export interface OrderDetail {
  orderId: string;
  orderCode: string;
  createdAt: string;
  shippingAddress: string;
  receiverName: string;
  receiverPhone: string;
  shippingFee: number;
  estimatedDeliveryTime: string | null;
  actualDeliveryTime: string | null;
  paymentMethod: number | string;
  paymentStatus: number | string;
  paymentExpiresAt?: string | null;
  currentStatus: number | string;
  cancelReason: string | null;
  subtotal: number;
  foodDiscountAmount?: number;
  shippingDiscountAmount?: number;
  totalDiscountAmount?: number;
  voucherCode?: string | null;
  totalAmount: number;
  items: OrderItemDetail[];
  statusHistories: OrderStatusHistory[];
}

