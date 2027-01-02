import { useEffect, useState } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { OrderChatModal } from '@/components/modals/OrderChatModal';
import { useAuth } from '@/contexts/AuthContext';
import { tokenStore } from '@/services/api';
import {
  isChatRoomActive,
  requestOpenOrderChat,
  resolveNotificationNavigation,
  subscribeOpenOrderChat,
  type OrderChatOpenRequest,
} from '@/services/chat.service';
import { notificationQueryKey } from '@/services/notification.service';
import { emitRealtimeRefresh, inferNotificationSyncTopics } from '@/services/realtimeSync';
import {
  ORDER_CHAT_CHANNEL,
  type NotificationMessage,
  type OrderChatIncomingAlertEvent,
  type OrderChatSenderContext,
} from '@/types';
import { appToast } from '@/utils/toast';

function getNotificationHubUrl() {
  const apiUrl = new URL((import.meta.env.VITE_API_URL || '/api').trim(), window.location.origin);
  const apiPath = apiUrl.pathname.replace(/\/api\/?$/, '');
  apiUrl.pathname = `${apiPath}/notificationHub`;
  apiUrl.search = '';
  apiUrl.hash = '';
  return apiUrl.toString();
}

export function NotificationRealtime() {
  const { user, isAuthenticated, refreshSession } = useAuth();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [globalChat, setGlobalChat] = useState<OrderChatOpenRequest | null>(null);

  useEffect(() => {
    return subscribeOpenOrderChat((req) => {
      setGlobalChat(req);
    });
  }, []);

  useEffect(() => {
    if (!isAuthenticated || !user?.id) {
      setGlobalChat(null);
      return;
    }

    let disposed = false;
    let retryTimer: ReturnType<typeof setTimeout> | undefined;
    let retryDelayMs = 1000;
    let startInProgress = false;
    const connection = new HubConnectionBuilder()
      .withUrl(getNotificationHubUrl(), {
        accessTokenFactory: () => tokenStore.get() ?? '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Error)
      .build();

    connection.on('ReceiveNotification', (notification: NotificationMessage) => {
      void queryClient.invalidateQueries({ queryKey: notificationQueryKey(user.id) });
      const syncTopics = inferNotificationSyncTopics(notification);
      emitRealtimeRefresh(syncTopics);
      if (syncTopics.includes('roles')) {
        const runRefresh = () => {
          void refreshSession().then((refreshed) => {
            if (refreshed) {
              emitRealtimeRefresh(['roles', 'restaurant', 'shipper']);
            }
          });
        };
        if (typeof document !== 'undefined' && document.visibilityState === 'hidden') {
          window.setTimeout(runRefresh, 800);
        } else {
          runRefresh();
        }
      }

      const target = resolveNotificationNavigation(notification);
      const hasAction = Boolean(target.path || target.chat);
      appToast.notification(notification.title, notification.message, {
        duration: 7500,
        actionLabel: target.chat ? 'Mở khung chat' : hasAction ? 'Xem thông báo' : undefined,
        onAction: hasAction
          ? () => {
              if (target.path) navigate(target.path);
              if (target.chat) requestOpenOrderChat(target.chat);
            }
          : undefined,
      });
    });

    connection.on('OrderChatIncomingAlert', (alert: OrderChatIncomingAlertEvent) => {
      void queryClient.invalidateQueries({ queryKey: notificationQueryKey(user.id) });
      if (isChatRoomActive(alert.orderId, alert.channel)) return;

      const senderContext: OrderChatSenderContext =
        alert.senderRole === 1
          ? alert.channel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
            ? 'Shipper'
            : 'Restaurant'
          : 'Customer';

      const targetRoute =
        senderContext === 'Shipper'
          ? '/shipper/assigned'
          : senderContext === 'Restaurant'
            ? '/restaurant/orders'
            : '/account?tab=orders';

      appToast.notification(
        `Tin nhắn mới · #${alert.orderCode}`,
        `${alert.senderDisplayName}: ${alert.preview}`,
        {
          duration: 7500,
          actionLabel: 'Mở khung chat',
          onAction: () => {
            navigate(targetRoute);
            requestOpenOrderChat({
              orderId: alert.orderId,
              orderCode: alert.orderCode,
              channel: alert.channel,
              senderContext,
              allowChannelSwitch: senderContext === 'Customer',
            });
          },
        }
      );
    });

    const scheduleRetry = () => {
      if (disposed || retryTimer) return;
      retryTimer = setTimeout(() => {
        retryTimer = undefined;
        void startConnection();
      }, retryDelayMs);
      retryDelayMs = Math.min(retryDelayMs * 2, 30_000);
    };

    const startConnection = async () => {
      if (disposed || startInProgress || connection.state !== 'Disconnected') return;
      startInProgress = true;
      try {
        await connection.start();
        retryDelayMs = 1000;
      } catch (error) {
        console.error('Could not connect to the notification service:', error);
        scheduleRetry();
      } finally {
        startInProgress = false;
      }
    };

    connection.onreconnected(() => {
      void queryClient.invalidateQueries({ queryKey: notificationQueryKey(user.id) });
      emitRealtimeRefresh(['orders', 'wallet', 'roles', 'restaurant', 'shipper', 'admin']);
    });

    connection.onclose((error) => {
      if (error) console.error('Notification connection closed:', error);
      scheduleRetry();
    });

    void startConnection();

    return () => {
      disposed = true;
      if (retryTimer) clearTimeout(retryTimer);
      connection.stop().catch((error: unknown) => {
        console.error('Could not stop the notification connection:', error);
      });
    };
  }, [isAuthenticated, navigate, queryClient, refreshSession, user?.id]);

  if (!globalChat) return null;

  return (
    <OrderChatModal
      isOpen
      orderId={globalChat.orderId}
      orderCode={globalChat.orderCode}
      senderContext={globalChat.senderContext}
      initialChannel={globalChat.channel}
      allowChannelSwitch={globalChat.allowChannelSwitch}
      onClose={() => setGlobalChat(null)}
    />
  );
}
