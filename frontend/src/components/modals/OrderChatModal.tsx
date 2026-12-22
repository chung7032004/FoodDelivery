import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import {
  AlertTriangle,
  Bike,
  Lock,
  MessageCircle,
  Phone,
  Radio,
  RefreshCw,
  Send,
  Store,
  UserRound,
  X,
} from 'lucide-react';
import { useAuth } from '@/contexts/AuthContext';
import { tokenStore } from '@/services/api';
import {
  chatService,
  registerActiveChatRoom,
  unregisterActiveChatRoom,
} from '@/services/chat.service';
import {
  ORDER_CHAT_CHANNEL,
  type OrderChatChannel,
  type OrderChatChannelSummary,
  type OrderChatMessage,
  type OrderChatRoom,
  type OrderChatSenderContext,
  type OrderChatStateChangedEvent,
} from '@/types';
import { getApiErrorMessage } from '@/utils/toast';

interface OrderChatModalProps {
  isOpen: boolean;
  orderId: string;
  orderCode: string;
  senderContext: OrderChatSenderContext;
  initialChannel?: OrderChatChannel;
  allowChannelSwitch?: boolean;
  onClose: () => void;
}

const ORDER_STATUS_LABELS: Record<number, string> = {
  1: 'Chờ xác nhận',
  2: 'Chờ khách phản hồi',
  3: 'Đã xác nhận',
  4: 'Đang chuẩn bị món',
  5: 'Sẵn sàng lấy hàng',
  6: 'Đang giao hàng',
  7: 'Đã hoàn tất',
  8: 'Đã hủy',
};

function getHubUrl() {
  const apiUrl = new URL((import.meta.env.VITE_API_URL || '/api').trim(), window.location.origin);
  const apiPath = apiUrl.pathname.replace(/\/api\/?$/, '');
  apiUrl.pathname = `${apiPath}/notificationHub`;
  apiUrl.search = '';
  apiUrl.hash = '';
  return apiUrl.toString();
}

function formatMessageTime(value: string) {
  return new Date(value).toLocaleTimeString('vi-VN', {
    hour: '2-digit',
    minute: '2-digit',
  });
}

function getQuickReplies(
  senderContext: OrderChatSenderContext,
  channel: OrderChatChannel,
  orderStatus: number
): string[] {
  if (channel === ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT) {
    if (senderContext === 'Customer') {
      if (orderStatus === 2) {
        return [
          'Quán đổi giúp mình sang món khác nhé',
          'Bỏ món hết, giao các món còn lại giúp mình nhé',
          'Mình muốn hủy đơn này ạ',
        ];
      }
      return [
        'Cho mình hỏi đơn sắp xong chưa ạ?',
        'Quán làm ít cay giúp mình nhé',
        'Cho mình thêm đũa/muỗng giúp nhé',
      ];
    }
    if (orderStatus === 2) {
      return [
        'Quán xin lỗi, món này vừa hết. Bạn muốn bỏ món này hay hủy đơn ạ?',
        'Các món còn lại quán vẫn đang có sẵn và chuẩn bị ngay ạ.',
      ];
    }
    return [
      'Quán đã nhận đơn và đang làm ngay cho bạn nhé!',
      'Món của bạn sắp xong rồi, chờ tài xế đến lấy ạ.',
    ];
  }

  if (senderContext === 'Shipper') {
    return [
      'Mình đã nhận đơn và đang tới quán lấy món nhé!',
      'Mình sắp tới nơi rồi, bạn chuẩn bị ra nhận giúp mình nhé',
      'Mình đang đứng ở cổng, bạn ra nhận hàng giúp mình ạ',
      'Bạn chỉ giúp mình hướng vào địa chỉ giao với ạ',
    ];
  }

  return [
    'Bạn tới đâu rồi ạ?',
    'Tới nơi gọi giúp mình nhé',
    'Mình đang ra cổng nhận hàng ngay',
    'Nhờ bạn gửi ở lễ tân / bảo vệ giúp mình nhé',
  ];
}

export function OrderChatModal({
  isOpen,
  orderId,
  orderCode,
  senderContext,
  initialChannel,
  allowChannelSwitch = false,
  onClose,
}: OrderChatModalProps) {
  const { user } = useAuth();
  const defaultChannel: OrderChatChannel =
    initialChannel ??
    (senderContext === 'Shipper'
      ? ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
      : ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT);

  const [activeChannel, setActiveChannel] = useState<OrderChatChannel>(defaultChannel);
  const [channels, setChannels] = useState<OrderChatChannelSummary[]>([]);
  const [room, setRoom] = useState<OrderChatRoom | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [draft, setDraft] = useState('');
  const [sending, setSending] = useState(false);
  const [sendError, setSendError] = useState('');
  const [liveConnected, setLiveConnected] = useState(false);

  const messagesEndRef = useRef<HTMLDivElement | null>(null);
  const inputRef = useRef<HTMLTextAreaElement | null>(null);

  useEffect(() => {
    if (isOpen) {
      setActiveChannel(defaultChannel);
      setSendError('');
    }
  }, [isOpen, defaultChannel]);

  const loadChannels = useCallback(async () => {
    if (!allowChannelSwitch) return;
    try {
      const res = await chatService.getChannels(orderId);
      if (res.isSuccess && res.data) {
        setChannels(res.data);
      }
    } catch {
      // Non-critical for room rendering
    }
  }, [allowChannelSwitch, orderId]);

  const loadRoom = useCallback(
    async (showLoader = true) => {
      if (showLoader) setLoading(true);
      setError('');
      try {
        const res = await chatService.getRoom(orderId, activeChannel);
        if (!res.isSuccess || !res.data) {
          throw new Error(res.message ?? 'Không thể tải phòng trò chuyện.');
        }
        setRoom(res.data);
      } catch (err) {
        setError(getApiErrorMessage(err, 'Không thể tải phòng trò chuyện.'));
      } finally {
        if (showLoader) setLoading(false);
      }
    },
    [activeChannel, orderId]
  );

  useEffect(() => {
    if (!isOpen) return;
    void loadRoom(true);
    void loadChannels();
  }, [isOpen, loadRoom, loadChannels]);

  // Track active open room so NotificationRealtime skips redundant toast alerts
  useEffect(() => {
    if (!isOpen || !orderId) return;
    registerActiveChatRoom(orderId, activeChannel);
    return () => {
      unregisterActiveChatRoom(orderId, activeChannel);
    };
  }, [isOpen, orderId, activeChannel]);

  // Auto-scroll to latest message
  useEffect(() => {
    if (!isOpen) return;
    messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [isOpen, room?.messages.length]);

  // SignalR realtime subscription for the active order chat room
  useEffect(() => {
    if (!isOpen || !orderId) return;

    let disposed = false;
    const connection = new HubConnectionBuilder()
      .withUrl(getHubUrl(), {
        accessTokenFactory: () => tokenStore.get() ?? '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(LogLevel.Error)
      .build();

    connection.on('ReceiveOrderChatMessage', (incoming: OrderChatMessage) => {
      if (disposed || incoming.orderId !== orderId || incoming.channel !== activeChannel) return;
      setRoom((prev) => {
        if (!prev) return prev;
        if (prev.messages.some((m) => m.id === incoming.id)) return prev;
        return {
          ...prev,
          messages: [...prev.messages, incoming],
        };
      });
      void loadChannels();
    });

    connection.on('OrderChatStateChanged', (state: OrderChatStateChangedEvent) => {
      if (disposed || state.orderId !== orderId) return;
      let shouldReloadRoom = false;
      setRoom((prev) => {
        if (!prev) return prev;
        const shipperChanged =
          prev.channel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER &&
          prev.isCounterpartAssigned !== state.hasShipper;
        if (shipperChanged) shouldReloadRoom = true;

        const nextCanSend =
          !state.isLocked &&
          (prev.channel === ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT || state.hasShipper);

        const nextCannotSendReason = state.isLocked
          ? state.lockReason
          : prev.channel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER && !state.hasShipper
            ? 'Chưa có tài xế nhận đơn. Phòng chat với tài xế sẽ mở ngay khi có tài xế nhận giao.'
            : null;

        return {
          ...prev,
          orderStatus: state.orderStatus,
          isLocked: state.isLocked,
          lockReason: state.lockReason,
          isCounterpartAssigned:
            prev.channel === ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT ? true : state.hasShipper,
          counterpartName:
            prev.channel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER && state.shipperName
              ? state.shipperName
              : prev.counterpartName,
          canSend: nextCanSend,
          cannotSendReason: nextCannotSendReason,
        };
      });
      if (shouldReloadRoom) {
        void loadRoom(false);
      }
      void loadChannels();
    });

    connection.onreconnected(async () => {
      if (disposed) return;
      try {
        const joined = await connection.invoke<boolean>('JoinOrderChat', orderId, activeChannel);
        if (!disposed) setLiveConnected(Boolean(joined));
        await loadRoom(false);
      } catch {
        if (!disposed) setLiveConnected(false);
      }
    });

    connection.onclose(() => {
      if (!disposed) setLiveConnected(false);
    });

    connection
      .start()
      .then(async () => {
        if (disposed) return;
        const joined = await connection.invoke<boolean>('JoinOrderChat', orderId, activeChannel);
        if (!disposed) setLiveConnected(Boolean(joined));
      })
      .catch(() => {
        if (!disposed) setLiveConnected(false);
      });

    return () => {
      disposed = true;
      setLiveConnected(false);
      if (connection.state === 'Connected') {
        connection.invoke('LeaveOrderChat', orderId, activeChannel).catch(() => undefined);
      }
      connection.stop().catch(() => undefined);
    };
  }, [isOpen, orderId, activeChannel, loadChannels, loadRoom]);

  // Escape to close & lock body scroll
  useEffect(() => {
    if (!isOpen) return;
    const prevOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    const handleKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', handleKey);
    return () => {
      document.body.style.overflow = prevOverflow;
      window.removeEventListener('keydown', handleKey);
    };
  }, [isOpen, onClose]);

  const quickReplies = useMemo(() => {
    if (!room || !room.canSend) return [];
    return getQuickReplies(senderContext, activeChannel, room.orderStatus);
  }, [activeChannel, room, senderContext]);

  const handleSend = async (rawText?: string) => {
    const text = (rawText ?? draft).trim();
    if (!text || sending || !room?.canSend) return;

    setSending(true);
    setSendError('');
    try {
      const res = await chatService.sendMessage(orderId, activeChannel, text, senderContext);
      if (!res.isSuccess || !res.data) {
        throw new Error(res.message ?? 'Không thể gửi tin nhắn.');
      }
      const created = res.data;
      setRoom((prev) => {
        if (!prev) return prev;
        if (prev.messages.some((m) => m.id === created.id)) return prev;
        return {
          ...prev,
          messages: [...prev.messages, created],
        };
      });
      if (!rawText) setDraft('');
      void loadChannels();
      inputRef.current?.focus();
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể gửi tin nhắn.');
      setSendError(message);
      // Reload room if chat was locked concurrently
      void loadRoom(false);
    } finally {
      setSending(false);
    }
  };

  if (!isOpen) return null;

  const isOwnMessage = (msg: OrderChatMessage) => {
    if (msg.isSystemMessage) return false;
    if (msg.senderUserId === user?.id) {
      // Handle single-account testing where user might act as different role
      if (senderContext === 'Customer') return msg.senderRole === 1;
      if (senderContext === 'Shipper') return msg.senderRole === 3;
      if (senderContext === 'Restaurant') return msg.senderRole === 4 || msg.senderRole === 5;
      return true;
    }
    return false;
  };

  const accentBubbleClass =
    senderContext === 'Shipper'
      ? 'bg-emerald-600 text-white'
      : senderContext === 'Restaurant'
        ? 'bg-sky-600 text-white'
        : 'bg-orange-600 text-white';

  const accentButtonClass =
    senderContext === 'Shipper'
      ? 'bg-emerald-600 hover:bg-emerald-700'
      : senderContext === 'Restaurant'
        ? 'bg-sky-600 hover:bg-sky-700'
        : 'bg-orange-600 hover:bg-orange-700';

  const restaurantSummary = channels.find(
    (c) => c.channel === ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT
  );
  const shipperSummary = channels.find(
    (c) => c.channel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
  );

  return (
    <div
      className="fixed inset-0 z-[140] flex items-center justify-center p-3 sm:p-4"
      role="presentation"
    >
      <button
        type="button"
        aria-label="Đóng phòng trò chuyện"
        className="absolute inset-0 bg-slate-950/60 backdrop-blur-sm"
        onClick={onClose}
      />

      <section
        role="dialog"
        aria-modal="true"
        aria-labelledby="order-chat-title"
        className="relative z-10 flex h-[86vh] max-h-[720px] w-full max-w-xl flex-col overflow-hidden rounded-2xl bg-white shadow-2xl"
      >
        {/* Header */}
        <header className="border-b border-slate-100 bg-white px-5 py-4">
          <div className="flex items-start justify-between gap-3">
            <div className="min-w-0">
              <div className="flex flex-wrap items-center gap-2">
                <span className="inline-flex h-8 w-8 shrink-0 items-center justify-center rounded-xl bg-orange-50 text-orange-600">
                  {activeChannel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER ? (
                    <Bike size={17} />
                  ) : senderContext === 'Restaurant' ? (
                    <UserRound size={17} />
                  ) : (
                    <Store size={17} />
                  )}
                </span>
                <div className="min-w-0">
                  <h2
                    id="order-chat-title"
                    className="truncate font-display text-base font-bold text-slate-900"
                  >
                    {room?.counterpartName || 'Trò chuyện đơn hàng'}
                  </h2>
                  <p className="text-xs text-slate-500">
                    Đơn <strong className="font-mono text-slate-700">#{orderCode}</strong>
                    {room && (
                      <>
                        {' '}
                        · {ORDER_STATUS_LABELS[room.orderStatus] ?? `Trạng thái ${room.orderStatus}`}
                      </>
                    )}
                    {room?.shipperVehicleInfo &&
                      activeChannel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER && (
                        <> · {room.shipperVehicleInfo}</>
                      )}
                  </p>
                </div>
              </div>
            </div>

            <div className="flex shrink-0 items-center gap-1.5">
              {room?.isLocked ? (
                <span className="inline-flex items-center gap-1 rounded-full bg-slate-100 px-2.5 py-1 text-[11px] font-bold text-slate-600">
                  <Lock size={11} />
                  Đã khóa
                </span>
              ) : (
                <span
                  className={`inline-flex items-center gap-1 rounded-full px-2.5 py-1 text-[11px] font-bold ${
                    liveConnected
                      ? 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200'
                      : 'bg-slate-100 text-slate-500'
                  }`}
                >
                  <Radio size={11} className={liveConnected ? 'animate-pulse' : ''} />
                  {liveConnected ? 'Trực tuyến' : 'Kết nối...'}
                </span>
              )}

              {room?.counterpartPhone && !room.isLocked && (
                <a
                  href={`tel:${room.counterpartPhone}`}
                  title={`Gọi ${room.counterpartName}`}
                  className="rounded-lg border border-slate-200 p-2 text-slate-600 transition hover:bg-slate-50 hover:text-emerald-600"
                >
                  <Phone size={15} />
                </a>
              )}

              <button
                type="button"
                onClick={() => void loadRoom(true)}
                disabled={loading}
                title="Tải lại tin nhắn"
                className="rounded-lg p-2 text-slate-500 transition hover:bg-slate-100 disabled:opacity-40"
              >
                <RefreshCw size={15} className={loading ? 'animate-spin' : ''} />
              </button>

              <button
                type="button"
                aria-label="Đóng"
                onClick={onClose}
                className="rounded-lg p-2 text-slate-500 transition hover:bg-slate-100"
              >
                <X size={18} />
              </button>
            </div>
          </div>

          {/* Channel switcher for Customer */}
          {allowChannelSwitch && (
            <div className="mt-3 grid grid-cols-2 gap-2 rounded-xl bg-slate-100 p-1">
              <button
                type="button"
                onClick={() => setActiveChannel(ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT)}
                className={`flex items-center justify-center gap-1.5 rounded-lg px-3 py-2 text-xs font-bold transition ${
                  activeChannel === ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT
                    ? 'bg-white text-orange-700 shadow-xs'
                    : 'text-slate-600 hover:text-slate-900'
                }`}
              >
                <Store size={14} />
                <span>Nhà hàng</span>
                {(restaurantSummary?.messageCount ?? 0) > 0 && (
                  <span className="rounded-full bg-orange-100 px-1.5 py-0.5 text-[10px] font-bold text-orange-700">
                    {restaurantSummary!.messageCount}
                  </span>
                )}
              </button>
              <button
                type="button"
                onClick={() => setActiveChannel(ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER)}
                className={`flex items-center justify-center gap-1.5 rounded-lg px-3 py-2 text-xs font-bold transition ${
                  activeChannel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
                    ? 'bg-white text-emerald-700 shadow-xs'
                    : 'text-slate-600 hover:text-slate-900'
                }`}
              >
                <Bike size={14} />
                <span>Tài xế giao hàng</span>
                {(shipperSummary?.messageCount ?? 0) > 0 && (
                  <span className="rounded-full bg-emerald-100 px-1.5 py-0.5 text-[10px] font-bold text-emerald-700">
                    {shipperSummary!.messageCount}
                  </span>
                )}
              </button>
            </div>
          )}
        </header>

        {/* Contextual banners */}
        {room &&
          !room.isLocked &&
          room.orderStatus === 2 &&
          activeChannel === ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT && (
            <div className="flex items-start gap-2.5 border-b border-amber-200 bg-amber-50 px-4 py-2.5 text-xs text-amber-900">
              <AlertTriangle size={15} className="mt-0.5 shrink-0 text-amber-600" />
              <p>
                Đơn hàng đang chờ xác nhận do <strong>hết món</strong>. Hãy trao đổi trực tiếp tại đây để thống nhất phương án trước khi xác nhận hoặc hủy đơn.
              </p>
            </div>
          )}

        {room?.isLocked && (
          <div className="flex items-start gap-2.5 border-b border-slate-200 bg-slate-100 px-4 py-2.5 text-xs text-slate-700">
            <Lock size={14} className="mt-0.5 shrink-0 text-slate-500" />
            <p>{room.lockReason || 'Cuộc trò chuyện đã tự động khóa do đơn hàng đã kết thúc.'}</p>
          </div>
        )}

        {room && !room.isLocked && !room.canSend && room.cannotSendReason && (
          <div className="flex items-start gap-2.5 border-b border-sky-200 bg-sky-50 px-4 py-2.5 text-xs text-sky-900">
            <Bike size={15} className="mt-0.5 shrink-0 text-sky-600" />
            <p>{room.cannotSendReason}</p>
          </div>
        )}

        {/* Messages area */}
        <div className="flex-1 overflow-y-auto bg-slate-50/80 px-4 py-4">
          {loading && !room ? (
            <div className="flex h-full items-center justify-center text-sm text-slate-500">
              Đang tải cuộc trò chuyện...
            </div>
          ) : error && !room ? (
            <div className="rounded-xl border border-red-200 bg-red-50 p-4 text-sm text-red-700">
              <p>{error}</p>
              <button
                type="button"
                onClick={() => void loadRoom(true)}
                className="mt-2 font-semibold underline"
              >
                Thử tải lại
              </button>
            </div>
          ) : room && room.messages.length === 0 ? (
            <div className="flex h-full flex-col items-center justify-center px-6 text-center">
              <span className="flex h-12 w-12 items-center justify-center rounded-2xl bg-white text-slate-400 shadow-xs ring-1 ring-slate-200/80">
                <MessageCircle size={22} />
              </span>
              <p className="mt-3 text-sm font-semibold text-slate-700">
                {room.isLocked
                  ? 'Không có tin nhắn nào trong đơn hàng này'
                  : 'Bắt đầu cuộc trò chuyện'}
              </p>
              <p className="mt-1 max-w-xs text-xs leading-5 text-slate-500">
                {room.isLocked
                  ? 'Phòng chat tạm thời đã đóng sau khi đơn hàng kết thúc.'
                  : activeChannel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
                    ? 'Trao đổi nhanh với tài xế về đường đi, điểm hẹn nhận hàng hoặc ghi chú giao hàng.'
                    : 'Trao đổi trực tiếp với nhà hàng về món ăn, tình trạng hết món hoặc yêu cầu đặc biệt.'}
              </p>
            </div>
          ) : (
            <div className="space-y-3">
              {room?.messages.map((msg) => {
                if (msg.isSystemMessage) {
                  return (
                    <div key={msg.id} className="flex justify-center">
                      <div className="max-w-[90%] rounded-xl border border-amber-200/80 bg-amber-50/90 px-3.5 py-2 text-center text-xs leading-5 text-amber-900">
                        <span>{msg.content}</span>
                        <span className="ml-2 text-[10px] text-amber-700/80">
                          {formatMessageTime(msg.sentAt)}
                        </span>
                      </div>
                    </div>
                  );
                }

                const own = isOwnMessage(msg);
                return (
                  <div
                    key={msg.id}
                    className={`flex flex-col ${own ? 'items-end' : 'items-start'}`}
                  >
                    {!own && (
                      <span className="mb-1 px-1 text-[11px] font-semibold text-slate-500">
                        {msg.senderDisplayName}
                      </span>
                    )}
                    <div
                      className={`max-w-[82%] rounded-2xl px-3.5 py-2.5 text-sm leading-relaxed shadow-xs ${
                        own
                          ? `${accentBubbleClass} rounded-br-md`
                          : 'rounded-bl-md border border-slate-200/80 bg-white text-slate-800'
                      }`}
                    >
                      <p className="whitespace-pre-wrap break-words">{msg.content}</p>
                      <p
                        className={`mt-1 text-right text-[10px] ${
                          own ? 'text-white/80' : 'text-slate-400'
                        }`}
                      >
                        {formatMessageTime(msg.sentAt)}
                      </p>
                    </div>
                  </div>
                );
              })}
              <div ref={messagesEndRef} />
            </div>
          )}
        </div>

        {/* Quick reply chips */}
        {quickReplies.length > 0 && (
          <div className="flex gap-1.5 overflow-x-auto border-t border-slate-100 bg-white px-4 py-2">
            {quickReplies.map((suggestion) => (
              <button
                key={suggestion}
                type="button"
                disabled={sending}
                onClick={() => void handleSend(suggestion)}
                className="shrink-0 rounded-full border border-slate-200 bg-slate-50 px-3 py-1 text-xs font-medium text-slate-700 transition hover:border-orange-300 hover:bg-orange-50 hover:text-orange-700 disabled:opacity-50"
              >
                {suggestion}
              </button>
            ))}
          </div>
        )}

        {/* Composer footer */}
        <footer className="border-t border-slate-200/80 bg-white p-3.5">
          {sendError && (
            <p role="alert" className="mb-2 rounded-lg bg-red-50 px-3 py-1.5 text-xs text-red-700">
              {sendError}
            </p>
          )}

          {room?.canSend ? (
            <form
              onSubmit={(e) => {
                e.preventDefault();
                void handleSend();
              }}
              className="flex items-end gap-2"
            >
              <textarea
                ref={inputRef}
                value={draft}
                onChange={(e) => setDraft(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && !e.shiftKey) {
                    e.preventDefault();
                    void handleSend();
                  }
                }}
                rows={1}
                maxLength={1000}
                placeholder={
                  activeChannel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
                    ? 'Nhắn tin hỏi đường, hẹn vị trí nhận hàng...'
                    : 'Nhập tin nhắn trao đổi về đơn hàng...'
                }
                className="max-h-28 min-h-[42px] flex-1 resize-none rounded-xl border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-sm text-slate-900 outline-none transition focus:border-orange-400 focus:bg-white"
              />
              <button
                type="submit"
                disabled={sending || !draft.trim()}
                aria-label="Gửi tin nhắn"
                className={`inline-flex h-[42px] items-center justify-center gap-1.5 rounded-xl px-4 text-xs font-bold text-white shadow-xs transition disabled:cursor-not-allowed disabled:opacity-50 ${accentButtonClass}`}
              >
                <Send size={15} />
                <span className="hidden sm:inline">{sending ? 'Đang gửi...' : 'Gửi'}</span>
              </button>
            </form>
          ) : (
            <div className="flex items-center justify-center gap-2 rounded-xl bg-slate-100 px-3 py-2.5 text-xs font-medium text-slate-500">
              <Lock size={14} />
              <span>
                {room?.isLocked
                  ? 'Phòng chat đã tự động khóa sau khi đơn kết thúc.'
                  : room?.cannotSendReason || 'Hiện không thể gửi tin nhắn trong phòng chat này.'}
              </span>
            </div>
          )}
        </footer>
      </section>
    </div>
  );
}
