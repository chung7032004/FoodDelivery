import { api } from "./api";
import type { ApiResult, PagedResponse, WalletTopUpDto, WithdrawalRequestDto } from "@/types";
import type {
  BackfillSettlementsResponseDto,
  OrderSettlementDto,
  PlatformFinanceSummaryDto,
  PlatformTransactionDto,
  PlatformWalletWithdrawRequest,
  SettleShipperCodDebtRequest,
  ShipperCodDebtItemDto,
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

  getShipperCodDebts: async (onlyDebtors = false): Promise<ShipperCodDebtItemDto[]> => {
    const { data } = await api.get<ApiResult<ShipperCodDebtItemDto[]>>(
      "/admin/finance/shipper-debts",
      { params: { onlyDebtors } }
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể tải danh sách công nợ COD shipper.");
    }
    return data.data;
  },

  settleShipperCodDebt: async (
    shipperId: string,
    payload: SettleShipperCodDebtRequest
  ): Promise<ShipperCodDebtItemDto> => {
    const { data } = await api.post<ApiResult<ShipperCodDebtItemDto>>(
      `/admin/finance/shipper-debts/${shipperId}/settle`,
      payload
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể xác nhận nộp bù công nợ COD.");
    }
    return data.data;
  },

  getAdminTopUps: async (params?: {
    status?: number;
    page?: number;
    pageSize?: number;
  }): Promise<PagedResponse<WalletTopUpDto>> => {
    const { data } = await api.get<ApiResult<PagedResponse<WalletTopUpDto>>>(
      "/admin/finance/topups",
      { params }
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể tải danh sách yêu cầu nạp ví.");
    }
    return data.data;
  },

  approveTopUp: async (
    topUpId: string,
    payload: { gatewayTransactionNo?: string; note?: string }
  ): Promise<WalletTopUpDto> => {
    const { data } = await api.post<ApiResult<WalletTopUpDto>>(
      `/admin/finance/topups/${topUpId}/approve`,
      payload
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Duyệt nạp ví thất bại.");
    }
    return data.data;
  },

  rejectTopUp: async (topUpId: string, reason: string): Promise<WalletTopUpDto> => {
    const { data } = await api.post<ApiResult<WalletTopUpDto>>(
      `/admin/finance/topups/${topUpId}/reject`,
      { reason }
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Từ chối nạp ví thất bại.");
    }
    return data.data;
  },

  getAdminWithdrawals: async (params?: {
    status?: number;
    page?: number;
    pageSize?: number;
  }): Promise<PagedResponse<WithdrawalRequestDto>> => {
    const { data } = await api.get<ApiResult<PagedResponse<WithdrawalRequestDto>>>(
      "/admin/finance/withdrawals",
      { params }
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Không thể tải danh sách yêu cầu rút tiền.");
    }
    return data.data;
  },

  approveWithdrawal: async (
    withdrawalId: string,
    payload: { bankTransferReference: string; adminNote?: string }
  ): Promise<WithdrawalRequestDto> => {
    const { data } = await api.post<ApiResult<WithdrawalRequestDto>>(
      `/admin/finance/withdrawals/${withdrawalId}/approve`,
      payload
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Duyệt rút tiền thất bại.");
    }
    return data.data;
  },

  rejectWithdrawal: async (withdrawalId: string, adminNote: string): Promise<WithdrawalRequestDto> => {
    const { data } = await api.post<ApiResult<WithdrawalRequestDto>>(
      `/admin/finance/withdrawals/${withdrawalId}/reject`,
      { adminNote }
    );
    if (!data.isSuccess || !data.data) {
      throw new Error(data.message || "Từ chối rút tiền thất bại.");
    }
    return data.data;
  },
};
