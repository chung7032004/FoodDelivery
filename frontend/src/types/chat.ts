export type OrderChatChannel = 1 | 2;

export const ORDER_CHAT_CHANNEL = {
  CUSTOMER_RESTAURANT: 1 as OrderChatChannel,
  CUSTOMER_SHIPPER: 2 as OrderChatChannel,
};

export type OrderChatSenderContext = 'Customer' | 'Restaurant' | 'Shipper';

export interface OrderChatMessage {
  id: string;
  orderId: string;
  channel: OrderChatChannel;
  senderUserId: string;
  senderDisplayName: string;
  senderRole: number;
  content: string;
  isSystemMessage: boolean;
  sentAt: string;
}

export interface OrderChatChannelSummary {
  channel: OrderChatChannel;
  title: string;
  counterpartName: string;
  counterpartPhone?: string | null;
  isAvailable: boolean;
  isLocked: boolean;
  canSend: boolean;
  statusMessage?: string | null;
  messageCount: number;
  lastMessagePreview?: string | null;
  lastMessageAt?: string | null;
}

export interface OrderChatRoom {
  orderId: string;
  orderCode: string;
  channel: OrderChatChannel;
  orderStatus: number;
  isLocked: boolean;
  lockReason?: string | null;
  canSend: boolean;
  cannotSendReason?: string | null;
  counterpartName: string;
  counterpartPhone?: string | null;
  counterpartRoleLabel: string;
  isCounterpartAssigned: boolean;
  shipperVehicleInfo?: string | null;
  messages: OrderChatMessage[];
}

export interface OrderChatStateChangedEvent {
  orderId: string;
  orderCode: string;
  orderStatus: number;
  isLocked: boolean;
  lockReason?: string | null;
  hasShipper: boolean;
  shipperName?: string | null;
}

export interface OrderChatIncomingAlertEvent {
  orderId: string;
  orderCode: string;
  channel: OrderChatChannel;
  messageId: string;
  senderDisplayName: string;
  senderRole: number;
  preview: string;
  sentAt: string;
}
