import { api } from './api';
import type {
  ApiResult,
  AvailableVoucher,
  CreateVoucherRequest,
  PagedResponse,
  UpdateVoucherRequest,
  VoucherDiscountType,
  VoucherItem,
  VoucherPreviewRequest,
  VoucherPreviewResponse,
  VoucherScope,
} from '@/types';

export type {
  AvailableVoucher,
  CreateVoucherRequest,
  UpdateVoucherRequest,
  VoucherDiscountType,
  VoucherItem,
  VoucherPreviewRequest,
  VoucherPreviewResponse,
  VoucherScope,
};

export const voucherService = {
  // ─── Public & Customer ────────────────────────────────────────────
  getPublicPromotions: async (params?: {
    restaurantId?: string;
    discountType?: VoucherDiscountType;
  }): Promise<ApiResult<VoucherItem[]>> => {
    const { data } = await api.get<ApiResult<VoucherItem[]>>('/vouchers/public', { params });
    return data;
  },

  getAvailableForCheckout: async (
    restaurantId: string,
    subtotal: number,
    shippingFee: number
  ): Promise<ApiResult<AvailableVoucher[]>> => {
    const { data } = await api.get<ApiResult<AvailableVoucher[]>>('/vouchers/available', {
      params: { restaurantId, subtotal, shippingFee },
    });
    return data;
  },

  preview: async (request: VoucherPreviewRequest): Promise<ApiResult<VoucherPreviewResponse>> => {
    const { data } = await api.post<ApiResult<VoucherPreviewResponse>>('/vouchers/preview', request);
    return data;
  },

  // ─── Admin ────────────────────────────────────────────────────────
  getAdminVouchers: async (params: {
    search?: string;
    scope?: VoucherScope;
    discountType?: VoucherDiscountType;
    isActive?: boolean;
    page?: number;
    pageSize?: number;
  }): Promise<ApiResult<PagedResponse<VoucherItem>>> => {
    const { data } = await api.get<ApiResult<PagedResponse<VoucherItem>>>('/admin/vouchers', {
      params,
    });
    return data;
  },

  createAdminVoucher: async (
    request: CreateVoucherRequest
  ): Promise<ApiResult<VoucherItem>> => {
    const { data } = await api.post<ApiResult<VoucherItem>>('/admin/vouchers', request);
    return data;
  },

  updateAdminVoucher: async (
    voucherId: string,
    request: UpdateVoucherRequest
  ): Promise<ApiResult<VoucherItem>> => {
    const { data } = await api.put<ApiResult<VoucherItem>>(`/admin/vouchers/${voucherId}`, request);
    return data;
  },

  toggleAdminVoucher: async (voucherId: string): Promise<ApiResult<null>> => {
    const { data } = await api.patch<ApiResult<null>>(`/admin/vouchers/${voucherId}/toggle`);
    return data;
  },

  deleteAdminVoucher: async (voucherId: string): Promise<ApiResult<null>> => {
    const { data } = await api.delete<ApiResult<null>>(`/admin/vouchers/${voucherId}`);
    return data;
  },

  // ─── Restaurant ───────────────────────────────────────────────────
  getRestaurantVouchers: async (params: {
    search?: string;
    discountType?: VoucherDiscountType;
    isActive?: boolean;
    page?: number;
    pageSize?: number;
  }): Promise<ApiResult<PagedResponse<VoucherItem>>> => {
    const { data } = await api.get<ApiResult<PagedResponse<VoucherItem>>>('/restaurant/vouchers', {
      params,
    });
    return data;
  },

  createRestaurantVoucher: async (
    request: CreateVoucherRequest
  ): Promise<ApiResult<VoucherItem>> => {
    const { data } = await api.post<ApiResult<VoucherItem>>('/restaurant/vouchers', request);
    return data;
  },

  updateRestaurantVoucher: async (
    voucherId: string,
    request: UpdateVoucherRequest
  ): Promise<ApiResult<VoucherItem>> => {
    const { data } = await api.put<ApiResult<VoucherItem>>(
      `/restaurant/vouchers/${voucherId}`,
      request
    );
    return data;
  },

  toggleRestaurantVoucher: async (voucherId: string): Promise<ApiResult<null>> => {
    const { data } = await api.patch<ApiResult<null>>(`/restaurant/vouchers/${voucherId}/toggle`);
    return data;
  },

  deleteRestaurantVoucher: async (voucherId: string): Promise<ApiResult<null>> => {
    const { data } = await api.delete<ApiResult<null>>(`/restaurant/vouchers/${voucherId}`);
    return data;
  },
};
