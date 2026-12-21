import { useEffect } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/contexts/AuthContext';
import { tokenStore } from '@/services/api';
import { notificationQueryKey } from '@/services/notification.service';
import type { NotificationMessage } from '@/types';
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
  const { user, isAuthenticated } = useAuth();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  useEffect(() => {
    if (!isAuthenticated || !user?.id) return;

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
      const link = notification.link;
      appToast.notification(notification.title, notification.message, {
        duration: 7500,
        actionLabel: link ? 'Xem thông báo' : undefined,
        onAction: link ? () => navigate(link) : undefined,
      });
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
  }, [isAuthenticated, navigate, queryClient, user?.id]);

  return null;
}
