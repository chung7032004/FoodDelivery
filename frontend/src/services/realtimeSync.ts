import { useEffect, useRef } from 'react';
import { queryClient } from '@/services/queryClient';
import type { NotificationMessage } from '@/types';

export type RealtimeSyncTopic =
  | 'orders'
  | 'wallet'
  | 'restaurant'
  | 'shipper'
  | 'roles'
  | 'catalog'
  | 'reviews'
  | 'admin'
  | 'all';

type ConcreteTopic = Exclude<RealtimeSyncTopic, 'all'>;

const ALL_TOPICS: ConcreteTopic[] = [
  'orders',
  'wallet',
  'restaurant',
  'shipper',
  'roles',
  'catalog',
  'reviews',
  'admin',
];

const TOPIC_QUERY_KEYS: Record<ConcreteTopic, readonly (readonly string[])[]> = {
  orders: [
    ['my-order-history'],
    ['my-order-detail'],
    ['restaurant-revenue-dashboard'],
    ['restaurant-order-stats'],
  ],
  wallet: [
    ['wallet-balance'],
    ['wallet-history'],
  ],
  restaurant: [
    ['my-restaurant-application'],
    ['admin-restaurants'],
    ['public-restaurant'],
    ['restaurant-products'],
    ['restaurant-revenue-dashboard'],
    ['restaurant-order-stats'],
  ],
  shipper: [
    ['my-shipper-application'],
  ],
  roles: [
    ['my-account'],
    ['my-role-restrictions'],
    ['my-restaurant-application'],
    ['my-shipper-application'],
  ],
  catalog: [
    ['home-categories'],
    ['home-products'],
    ['categories'],
    ['products'],
    ['product-detail'],
    ['related-products'],
    ['public-restaurant'],
    ['restaurant-products'],
    ['public-promotions'],
    ['available-vouchers'],
    ['hero-product-suggestions'],
    ['product-suggestions'],
  ],
  reviews: [
    ['my-reviews'],
    ['product-reviews'],
    ['product-detail'],
    ['public-restaurant'],
  ],
  admin: [
    ['admin-restaurants'],
  ],
};

interface ListenerEntry {
  topics: Set<RealtimeSyncTopic>;
  callback: () => void;
  timer?: ReturnType<typeof setTimeout>;
}

const listeners = new Set<ListenerEntry>();

function expandTopics(topics: RealtimeSyncTopic[]): ConcreteTopic[] {
  if (topics.includes('all')) return [...ALL_TOPICS];
  return Array.from(new Set(topics.filter((t): t is ConcreteTopic => t !== 'all')));
}

/**
 * Invalidate matching TanStack Query caches without firing mounted listener callbacks.
 * Use this after a page has already refreshed its own local state following a mutation.
 */
export function invalidateTopics(topics: RealtimeSyncTopic[]): void {
  const concrete = expandTopics(topics);
  if (concrete.length === 0) return;

  const uniqueKeys = new Map<string, readonly string[]>();
  for (const topic of concrete) {
    for (const queryKey of TOPIC_QUERY_KEYS[topic]) {
      uniqueKeys.set(queryKey[0], queryKey);
    }
  }

  uniqueKeys.forEach((queryKey) => {
    void queryClient.invalidateQueries({ queryKey });
  });
}

/**
 * Invalidate matching TanStack Query caches and trigger registered manual-state page refreshers.
 * Calls to the same listener are coalesced within 200ms to prevent redundant API bursts.
 */
export function emitRealtimeRefresh(topics: RealtimeSyncTopic[]): void {
  const concrete = expandTopics(topics);
  if (concrete.length === 0) return;

  invalidateTopics(concrete);

  const topicSet = new Set<RealtimeSyncTopic>(concrete);
  listeners.forEach((entry) => {
    const matches =
      entry.topics.has('all') ||
      Array.from(entry.topics).some((topic) => topicSet.has(topic));

    if (!matches) return;

    if (entry.timer) clearTimeout(entry.timer);
    entry.timer = setTimeout(() => {
      entry.timer = undefined;
      entry.callback();
    }, 200);
  });
}

export interface UseRealtimeRefreshOptions {
  /** Also silently refresh when user returns to the browser tab (default: true) */
  refetchOnFocus?: boolean;
  /** Minimum interval in ms between focus-triggered refreshes (default: 4000) */
  focusCooldownMs?: number;
  /** Enable or pause subscription (default: true) */
  enabled?: boolean;
}

/**
 * Subscribe a manual `useState + useEffect` component to realtime refresh topics
 * and automatic tab-focus revalidation.
 */
export function useRealtimeRefresh(
  topics: RealtimeSyncTopic[],
  onRefresh: () => void,
  options?: UseRealtimeRefreshOptions
): void {
  const { refetchOnFocus = true, focusCooldownMs = 4000, enabled = true } = options ?? {};
  const callbackRef = useRef(onRefresh);
  callbackRef.current = onRefresh;

  const topicsKey = topics.slice().sort().join('|');

  useEffect(() => {
    if (!enabled) return;

    const entry: ListenerEntry = {
      topics: new Set(topics),
      callback: () => callbackRef.current(),
    };
    listeners.add(entry);

    let lastFocusRefreshAt = 0;

    const triggerFocusRefresh = () => {
      if (!refetchOnFocus) return;
      if (typeof document !== 'undefined' && document.visibilityState === 'hidden') return;
      const now = Date.now();
      if (now - lastFocusRefreshAt < focusCooldownMs) return;
      lastFocusRefreshAt = now;
      callbackRef.current();
    };

    const handleVisibilityChange = () => {
      if (document.visibilityState === 'visible') {
        triggerFocusRefresh();
      }
    };

    if (refetchOnFocus && typeof window !== 'undefined') {
      window.addEventListener('focus', triggerFocusRefresh);
      document.addEventListener('visibilitychange', handleVisibilityChange);
    }

    return () => {
      if (entry.timer) clearTimeout(entry.timer);
      listeners.delete(entry);
      if (refetchOnFocus && typeof window !== 'undefined') {
        window.removeEventListener('focus', triggerFocusRefresh);
        document.removeEventListener('visibilitychange', handleVisibilityChange);
      }
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [topicsKey, enabled, refetchOnFocus, focusCooldownMs]);
}

/**
 * Infer which data domains need refreshing from an incoming SignalR NotificationMessage.
 */
export function inferNotificationSyncTopics(notification: NotificationMessage): RealtimeSyncTopic[] {
  const topics = new Set<RealtimeSyncTopic>();
  const rawType = String(notification.type ?? '').trim().toLowerCase();
  const link = (notification.link ?? '').toLowerCase();
  const text = `${notification.title ?? ''} ${notification.message ?? ''}`.toLowerCase();

  // Order & delivery updates
  if (
    rawType === 'order' ||
    rawType === '1' ||
    rawType === 'delivery' ||
    rawType === '2' ||
    link.includes('tab=orders') ||
    link.includes('/orders') ||
    link.includes('/shipper') ||
    /đơn hàng|đơn #|hết món|xác nhận đơn|đang chuẩn bị|sẵn sàng|giao hàng|lấy hàng|hủy đơn|tài xế/.test(text)
  ) {
    topics.add('orders');
    topics.add('restaurant');
    topics.add('shipper');
    topics.add('admin');
  }

  // Payment, wallet, top-up, withdrawal, refund, COD settlement
  if (
    rawType === 'payment' ||
    rawType === '3' ||
    link.includes('tab=wallet') ||
    link.includes('/finance') ||
    /ví|thanh toán|vnpay|nạp tiền|rút tiền|hoàn tiền|công nợ|cod|đối soát|chuyển khoản/.test(text)
  ) {
    topics.add('wallet');
    topics.add('orders');
    topics.add('admin');
  }

  // Roles, appeals, applications, approvals, suspensions
  if (
    link.includes('tab=appeals') ||
    link.includes('/apply') ||
    link.includes('/admin/restaurants') ||
    link.includes('/admin/shippers') ||
    link.includes('/admin/appeals') ||
    link.includes('/admin/users') ||
    /quyền|thu hồi|khôi phục|khiếu nại|hồ sơ|phê duyệt|đã duyệt|từ chối|tạm khóa|mở khóa|nhà hàng|shipper/.test(text)
  ) {
    topics.add('roles');
    topics.add('restaurant');
    topics.add('shipper');
    topics.add('admin');
  }

  // Reviews
  if (
    rawType === 'review' ||
    rawType === '4' ||
    link.includes('tab=reviews') ||
    link.includes('/reviews') ||
    /đánh giá|review|sao/.test(text)
  ) {
    topics.add('reviews');
    topics.add('admin');
  }

  // Safe fallback for uncategorized System notifications
  if (topics.size === 0) {
    topics.add('orders');
    topics.add('wallet');
    topics.add('roles');
    topics.add('admin');
  }

  return Array.from(topics);
}
