import { api } from './api';
import type {
  ApiResult,
  PagedResponse,
  WalletBalanceResponse,
  WalletTransactionResponse,
  PaginationMeta,
  WalletHistoryPage,
  CreateWalletTopUpRequest,
  WalletTopUpDto,
  CreateWithdrawalRequestDto,
  WithdrawalRequestDto,
} from '@/types';

export type {
  WalletBalanceResponse,
  WalletTransactionResponse,
  PaginationMeta,
  WalletHistoryPage,
  CreateWalletTopUpRequest,
  WalletTopUpDto,
  CreateWithdrawalRequestDto,
  WithdrawalRequestDto,
};

export const walletService = {
  getBalance: async (): Promise<ApiResult<WalletBalanceResponse>> => {
    const { data } = await api.get<ApiResult<WalletBalanceResponse>>('/wallet');
    return data;
  },
  getHistory: async (page = 1, pageSize = 10): Promise<ApiResult<WalletHistoryPage>> => {
    const { data } = await api.get<ApiResult<WalletHistoryPage>>('/wallet/transactions', {
      params: { page, pageSize },
    });
    return data;
  },
  createTopUp: async (payload: CreateWalletTopUpRequest): Promise<ApiResult<WalletTopUpDto>> => {
    const { data } = await api.post<ApiResult<WalletTopUpDto>>('/wallet/topups', payload);
    return data;
  },
  getMyTopUps: async (page = 1, pageSize = 10): Promise<ApiResult<PagedResponse<WalletTopUpDto>>> => {
    const { data } = await api.get<ApiResult<PagedResponse<WalletTopUpDto>>>('/wallet/topups', {
      params: { page, pageSize },
    });
    return data;
  },
  createWithdrawal: async (payload: CreateWithdrawalRequestDto): Promise<ApiResult<WithdrawalRequestDto>> => {
    const { data } = await api.post<ApiResult<WithdrawalRequestDto>>('/wallet/withdrawals', payload);
    return data;
  },
  getMyWithdrawals: async (page = 1, pageSize = 10): Promise<ApiResult<PagedResponse<WithdrawalRequestDto>>> => {
    const { data } = await api.get<ApiResult<PagedResponse<WithdrawalRequestDto>>>('/wallet/withdrawals', {
      params: { page, pageSize },
    });
    return data;
  },
};
