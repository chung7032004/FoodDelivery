import { api } from './api';
import {
  ORDER_CHAT_CHANNEL,
  type ApiResult,
  type OrderChatChannel,
  type OrderChatChannelSummary,
  type OrderChatMessage,
  type OrderChatRoom,
  type OrderChatSenderContext,
} from '@/types';

export interface OrderChatOpenRequest {
  orderId: string;
  orderCode: string;
  channel: OrderChatChannel;
  senderContext: OrderChatSenderContext;
  allowChannelSwitch?: boolean;
}

const activeChatRooms = new Set<string>();
const openChatListeners = new Set<(req: OrderChatOpenRequest) => void>();

function roomKey(orderId: string, channel: OrderChatChannel) {
  return `${orderId}:${channel}`;
}

export function registerActiveChatRoom(orderId: string, channel: OrderChatChannel) {
  activeChatRooms.add(roomKey(orderId, channel));
}

export function unregisterActiveChatRoom(orderId: string, channel: OrderChatChannel) {
  activeChatRooms.delete(roomKey(orderId, channel));
}

export function isChatRoomActive(orderId: string, channel: OrderChatChannel) {
  return activeChatRooms.has(roomKey(orderId, channel));
}

export function subscribeOpenOrderChat(listener: (req: OrderChatOpenRequest) => void) {
  openChatListeners.add(listener);
  return () => {
    openChatListeners.delete(listener);
  };
}

export function requestOpenOrderChat(req: OrderChatOpenRequest) {
  openChatListeners.forEach((listener) => listener(req));
}

export function parseOrderChatLink(
  link?: string | null
): { path: string; chat: OrderChatOpenRequest } | null {
  if (!link) return null;
  try {
    const parsed = new URL(link, window.location.origin);
    const orderId = parsed.searchParams.get('chatOrderId');
    const channelRaw = Number(parsed.searchParams.get('chatChannel'));
    if (!orderId || (channelRaw !== 1 && channelRaw !== 2)) return null;

    const orderCode = parsed.searchParams.get('chatCode') || orderId.slice(0, 8);
    const contextRaw = parsed.searchParams.get('chatContext');
    const senderContext: OrderChatSenderContext =
      contextRaw === 'Restaurant' || contextRaw === 'Shipper' || contextRaw === 'Customer'
        ? contextRaw
        : parsed.pathname.startsWith('/shipper')
          ? 'Shipper'
          : parsed.pathname.startsWith('/restaurant')
            ? 'Restaurant'
            : 'Customer';

    parsed.searchParams.delete('chatOrderId');
    parsed.searchParams.delete('chatCode');
    parsed.searchParams.delete('chatChannel');
    parsed.searchParams.delete('chatContext');

    const cleanSearch = parsed.searchParams.toString();
    const path = `${parsed.pathname}${cleanSearch ? `?${cleanSearch}` : ''}`;

    return {
      path,
      chat: {
        orderId,
        orderCode,
        channel:
          channelRaw === 2
            ? ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
            : ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT,
        senderContext,
        allowChannelSwitch: senderContext === 'Customer',
      },
    };
  } catch {
    return null;
  }
}

export function resolveNotificationNavigation(notification: {
  link?: string | null;
  title?: string;
  message?: string;
  type?: string;
}): { path?: string; chat?: OrderChatOpenRequest } {
  const parsedChat = parseOrderChatLink(notification.link);
  if (parsedChat) {
    return parsedChat;
  }

  const rawLink = notification.link?.trim();
  if (!rawLink) return {};

  const haystack = `${notification.title ?? ''} ${notification.message ?? ''}`.toLowerCase();
  const type = (notification.type ?? '').toUpperCase();

  // Fix legacy or assigned-order shipper notifications pointing to /shipper/orders
  if (rawLink === '/shipper/orders') {
    const isNewOffer =
      haystack.includes('lời mời') || haystack.includes('chờ bạn phản hồi');
    if (!isNewOffer) {
      if (haystack.includes('hoàn tất') || haystack.includes('đã được giao')) {
        return { path: '/shipper/assigned?tab=completed' };
      }
      if (
        haystack.includes('được phân công') ||
        haystack.includes('sẵn sàng') ||
        haystack.includes('đã bị hủy') ||
        haystack.includes('đã hủy') ||
        haystack.includes('đang giao') ||
        haystack.includes('giao thất bại')
      ) {
        return { path: '/shipper/assigned' };
      }
    }
    return { path: '/shipper/orders' };
  }

  // Fix legacy customer order/delivery/payment/appeal notifications pointing to bare /account
  if (rawLink === '/account') {
    if (haystack.includes('khiếu nại') || haystack.includes('thu hồi')) {
      return { path: '/account?tab=appeals' };
    }
    if (type === 'ORDER' || type === 'DELIVERY' || type === 'PAYMENT') {
      return { path: '/account?tab=orders' };
    }
  }

  return { path: rawLink };
}

export const chatService = {
  getChannels: async (orderId: string): Promise<ApiResult<OrderChatChannelSummary[]>> => {
    const { data } = await api.get<ApiResult<OrderChatChannelSummary[]>>(
      `/orders/${orderId}/chat/channels`
    );
    return data;
  },

  getRoom: async (
    orderId: string,
    channel: OrderChatChannel
  ): Promise<ApiResult<OrderChatRoom>> => {
    const { data } = await api.get<ApiResult<OrderChatRoom>>(
      `/orders/${orderId}/chat/${channel}`
    );
    return data;
  },

  sendMessage: async (
    orderId: string,
    channel: OrderChatChannel,
    content: string,
    senderContext?: OrderChatSenderContext
  ): Promise<ApiResult<OrderChatMessage>> => {
    const { data } = await api.post<ApiResult<OrderChatMessage>>(
      `/orders/${orderId}/chat/${channel}/messages`,
      { content, senderContext }
    );
    return data;
  },
};
