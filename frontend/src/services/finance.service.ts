import { api } from "./api";
import type { ApiResult, PagedResponse } from "@/types";
import type {
  BackfillSettlementsResponseDto,
  OrderSettlementDto,
  PlatformFinanceSummaryDto,
  PlatformTransactionDto,
  PlatformWalletWithdrawRequest,
  UpdatePlatformFinanceSettingsRequest,
} from "@/types/finance";

export const financeService = {
  getSummary: async (): Promise<PlatformFinanceSummaryDto> => {
    const { data } = await api.get<ApiResult<PlatformFinanceSummaryDto>>("/admin/finance/summary");
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể tải tổng quan tài chính nền tảng.");
    }
    return data.data;
  },

  getTransactions: async (params?: {
    page?: number;
    pageSize?: number;
    type?: string;
  }): Promise<PagedResponse<PlatformTransactionDto>> => {
    const { data } = await api.get<ApiResult<PagedResponse<PlatformTransactionDto>>>(
      "/admin/finance/transactions",
      { params }
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể tải lịch sử giao dịch quỹ sàn.");
    }
    return data.data;
  },

  getSettlements: async (params?: {
    page?: number;
    pageSize?: number;
  }): Promise<PagedResponse<OrderSettlementDto>> => {
    const { data } = await api.get<ApiResult<PagedResponse<OrderSettlementDto>>>(
      "/admin/finance/settlements",
      { params }
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể tải danh sách đối soát đơn hàng.");
    }
    return data.data;
  },

  updateSettings: async (
    payload: UpdatePlatformFinanceSettingsRequest
  ): Promise<PlatformFinanceSummaryDto> => {
    const { data } = await api.put<ApiResult<PlatformFinanceSummaryDto>>(
      "/admin/finance/settings",
      payload
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Cập nhật cấu hình hoa hồng thất bại.");
    }
    return data.data;
  },

  withdraw: async (payload: PlatformWalletWithdrawRequest): Promise<PlatformTransactionDto> => {
    const { data } = await api.post<ApiResult<PlatformTransactionDto>>(
      "/admin/finance/withdraw",
      payload
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Rút quỹ nền tảng thất bại.");
    }
    return data.data;
  },

  backfillCompletedOrders: async (): Promise<BackfillSettlementsResponseDto> => {
    const { data } = await api.post<ApiResult<BackfillSettlementsResponseDto>>(
      "/admin/finance/backfill-completed"
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể đối soát các đơn hoàn thành cũ.");
    }
    return data.data;
  },
};
