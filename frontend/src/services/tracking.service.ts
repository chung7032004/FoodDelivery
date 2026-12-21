import { api } from './api';
import type {
  ApiResult,
  OrderLiveLocationEvent,
  OrderTrackingSnapshot,
  ShipperOrderOffer,
} from '@/types';

export type { OrderLiveLocationEvent, OrderTrackingSnapshot, ShipperOrderOffer };

export const trackingService = {
  getOrderTracking: async (orderId: string): Promise<ApiResult<OrderTrackingSnapshot>> => {
    const { data } = await api.get<ApiResult<OrderTrackingSnapshot>>(`/orders/${orderId}/tracking`);
    return data;
  },

  updateShipperLocation: async (
    latitude: number,
    longitude: number
  ): Promise<ApiResult<OrderLiveLocationEvent | null>> => {
    const { data } = await api.put<ApiResult<OrderLiveLocationEvent | null>>('/shipper/location', {
      latitude,
      longitude,
    });
    return data;
  },

  retryDispatch: async (orderId: string): Promise<ApiResult<null>> => {
    const { data } = await api.post<ApiResult<null>>(`/orders/${orderId}/retry-dispatch`);
    return data;
  },

  getCurrentOffer: async (): Promise<ApiResult<ShipperOrderOffer | null>> => {
    const { data } = await api.get<ApiResult<ShipperOrderOffer | null>>('/shipper/offers/current');
    return data;
  },

  acceptOffer: async (orderId: string): Promise<ApiResult<null>> => {
    const { data } = await api.post<ApiResult<null>>(`/shipper/orders/${orderId}/offer/accept`);
    return data;
  },

  rejectOffer: async (orderId: string, reason?: string): Promise<ApiResult<null>> => {
    const { data } = await api.post<ApiResult<null>>(`/shipper/orders/${orderId}/offer/reject`, {
      reason,
    });
    return data;
  },
};
