import { useCallback, useEffect, useRef, useState } from 'react';
import {
  AlertTriangle,
  Bike,
  Check,
  Clock3,
  LocateFixed,
  MapPin,
  MessageCircle,
  Navigation,
  PackageCheck,
  Power,
  Radio,
  RefreshCw,
  UserRound,
  Wallet,
} from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';
import { ShipperLayout } from './ShipperLayout';
import { EmptyState, LoadingState, PageHeader, Panel, StatCard } from '@/components/admin/AdminUI';
import { ShipperOrder, ShipperProfile, ShipperStats, shipperService } from '@/services/shipper.service';
import { trackingService } from '@/services/tracking.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { CancelOrderModal } from '@/components/modals/CancelOrderModal';
import { OrderChatModal } from '@/components/modals/OrderChatModal';
import { ORDER_CHAT_CHANNEL, type ShipperCodWalletStatusDto } from '@/types';
import { appToast, getApiErrorMessage } from '@/utils/toast';

const money = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

const statusName: Record<string, string> = {
  Confirmed: 'Đã xác nhận',
  Preparing: 'Đang chuẩn bị',
  ReadyForPickup: 'Món đã sẵn sàng',
  Shipping: 'Đang giao',
  Completed: 'Hoàn tất',
  Cancelled: 'Đã hủy',
};

const statusColor: Record<string, string> = {
  Confirmed: 'bg-indigo-50 text-indigo-700 ring-1 ring-indigo-200/70',
  Preparing: 'bg-sky-50 text-sky-700 ring-1 ring-sky-200/70',
  ReadyForPickup: 'bg-amber-50 text-amber-800 ring-1 ring-amber-200/70',
  Shipping: 'bg-blue-50 text-blue-700 ring-1 ring-blue-200/70',
  Completed: 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200/70',
  Cancelled: 'bg-red-50 text-red-700 ring-1 ring-red-200/70',
};

const DELIVERY_FAILURE_REASONS = [
  'Không liên hệ được với khách hàng',
  'Khách hàng từ chối nhận hàng',
  'Địa chỉ giao hàng không chính xác',
  'Sự cố trong quá trình giao hàng',
];

const RELEASE_ORDER_REASONS = [
  'Quán chờ món quá lâu',
  'Gặp sự cố xe / cá nhân',
  'Khoảng cách giao quá xa',
  'Không thể tiếp tục giao đơn này',
];

type View = 'available' | 'assigned' | 'completed';

export default function ShipperDashboardPage({ view = 'available' }: { view?: View }) {
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedTab = searchParams.get('tab');
  const resolveView = (fallback: View, tabParam: string | null): View =>
    tabParam === 'available' || tabParam === 'assigned' || tabParam === 'completed'
      ? tabParam
      : fallback;

  const [profile, setProfile] = useState<ShipperProfile | null>(null);
  const [stats, setStats] = useState<ShipperStats | null>(null);
  const [codStatus, setCodStatus] = useState<ShipperCodWalletStatusDto | null>(null);
  const [orders, setOrders] = useState<ShipperOrder[]>([]);
  const [assignedCount, setAssignedCount] = useState(0);
  const [hasActiveOrder, setHasActiveOrder] = useState(false);
  const [activeView, setActiveView] = useState<View>(() => resolveView(view, requestedTab));
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState('');
  const [failingOrder, setFailingOrder] = useState<ShipperOrder | null>(null);
  const [releasingOrder, setReleasingOrder] = useState<ShipperOrder | null>(null);
  const [chatOrder, setChatOrder] = useState<{ id: string; code: string } | null>(null);
  const [lastUpdated, setLastUpdated] = useState<Date | null>(null);
  const [gpsEnabled, setGpsEnabled] = useState(false);
  const [gpsStatus, setGpsStatus] = useState('');
  const lastGpsPushRef = useRef<number>(0);

  const isApproved = profile?.status === 'Approved' || profile?.status === 1;
  const canGoOnline = Boolean(profile?.isActive && isApproved);

  const pushCurrentLocation = useCallback(async (lat: number, lng: number, notify = false) => {
    try {
      await trackingService.updateShipperLocation(lat, lng);
      setGpsStatus(`Đã phát GPS (${lat.toFixed(5)}, ${lng.toFixed(5)}) lúc ${new Date().toLocaleTimeString('vi-VN')}`);
      if (notify) appToast.success('Đã cập nhật vị trí GPS trực tiếp cho khách hàng.');
    } catch (err) {
      if (notify) appToast.error(getApiErrorMessage(err, 'Không thể gửi tọa độ GPS.'));
    }
  }, []);

  // Automatically stream browser GPS coordinates every 5s when gpsEnabled is ON
  useEffect(() => {
    if (!gpsEnabled || !canGoOnline) return;
    if (!('geolocation' in navigator)) {
      setGpsStatus('Trình duyệt không hỗ trợ định vị GPS.');
      setGpsEnabled(false);
      return;
    }

    const watchId = navigator.geolocation.watchPosition(
      (position) => {
        const now = Date.now();
        if (now - lastGpsPushRef.current < 5000) return;
        lastGpsPushRef.current = now;
        void pushCurrentLocation(position.coords.latitude, position.coords.longitude, false);
      },
      () => {
        setGpsStatus('Không lấy được quyền truy cập GPS từ trình duyệt.');
      },
      { enableHighAccuracy: true, maximumAge: 5000, timeout: 10000 }
    );

    return () => navigator.geolocation.clearWatch(watchId);
  }, [canGoOnline, gpsEnabled, pushCurrentLocation]);

  function handleManualGpsPing() {
    if (!('geolocation' in navigator)) {
      appToast.warning('Trình duyệt không hỗ trợ định vị GPS.');
      return;
    }
    navigator.geolocation.getCurrentPosition(
      (pos) => void pushCurrentLocation(pos.coords.latitude, pos.coords.longitude, true),
      () => appToast.warning('Hãy cho phép quyền truy cập vị trí trên trình duyệt để chia sẻ GPS.')
    );
  }

  useEffect(() => {
    setActiveView(resolveView(view, requestedTab));
  }, [view, requestedTab]);

  const selectView = (nextView: View) => {
    setActiveView(nextView);
    if (searchParams.has('tab')) {
      const nextParams = new URLSearchParams(searchParams);
      nextParams.delete('tab');
      setSearchParams(nextParams, { replace: true });
    }
  };

  const load = useCallback(
    async (showLoading = true) => {
      if (showLoading) setLoading(true);
      setError('');
      try {
        const [profileData, statsData, assignedOrders, codData] = await Promise.all([
          shipperService.getProfile(),
          shipperService.getStats(),
          shipperService.getAssignedOrders(),
          shipperService.getCodStatus().catch(() => null),
        ]);
        setProfile(profileData);
        setStats(statsData);
        setCodStatus(codData);
        setAssignedCount(assignedOrders.length);
        setHasActiveOrder(assignedOrders.length > 0);
        const list =
          activeView === 'available'
            ? await shipperService.getAvailableOrders()
            : activeView === 'assigned'
              ? assignedOrders
              : await shipperService.getCompletedOrders();
        setOrders(list);
        setLastUpdated(new Date());
      } catch (err) {
        setError(getApiErrorMessage(err, 'Không thể tải dữ liệu giao hàng. Vui lòng thử tải lại.'));
      } finally {
        if (showLoading) setLoading(false);
      }
    },
    [activeView]
  );

  useEffect(() => {
    void load();
    const refreshInterval = window.setInterval(() => void load(false), 15000);
    const onOrdersUpdated = () => void load(false);
    window.addEventListener('shipper-orders-updated', onOrdersUpdated);
    return () => {
      window.clearInterval(refreshInterval);
      window.removeEventListener('shipper-orders-updated', onOrdersUpdated);
    };
  }, [load]);

  useRealtimeRefresh(['orders', 'shipper', 'wallet'], () => {
    void load(false);
  });

  async function availability() {
    if (!profile) return;
    setBusy('availability');
    const nextStatus = !profile.isAvailable;
    try {
      await shipperService.updateAvailability(nextStatus);
      if (nextStatus) {
        appToast.success('Bạn đã bật trạng thái sẵn sàng nhận đơn.');
      } else {
        appToast.info('Bạn đã tắt nhận đơn mới.');
      }
      await load();
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể cập nhật trạng thái sẵn sàng.');
      setError(message);
      appToast.error(message);
    } finally {
      setBusy('');
    }
  }

  async function orderAction(
    order: ShipperOrder,
    action: 'accept' | 'pickup' | 'complete' | 'fail' | 'release',
    reason?: string
  ) {
    setBusy(order.id);
    setError('');
    try {
      if (action === 'accept') {
        await shipperService.acceptOrder(order.id);
        appToast.success(`Đã nhận giao đơn #${order.orderCode}.`);
      }
      if (action === 'pickup') {
        await shipperService.confirmPickup(order.id);
        appToast.info(`Đã lấy hàng cho đơn #${order.orderCode}. Bắt đầu giao tới khách!`);
      }
      if (action === 'complete') {
        await shipperService.complete(order.id);
        appToast.success(`Giao thành công đơn #${order.orderCode}!`);
      }
      if (action === 'fail') {
        if (!reason?.trim()) throw new Error('Vui lòng nhập lý do giao thất bại.');
        await shipperService.fail(order.id, reason.trim());
        setFailingOrder(null);
        appToast.warning(`Đã ghi nhận giao thất bại cho đơn #${order.orderCode}.`);
      }
      if (action === 'release') {
        await shipperService.releaseOrder(
          order.id,
          reason?.trim() || 'Shipper không thể tiếp tục nhận đơn trước khi lấy hàng'
        );
        setReleasingOrder(null);
        appToast.info(`Đã trả lại đơn #${order.orderCode} để hệ thống điều phối tài xế khác.`);
      }
      invalidateTopics(['orders', 'shipper', 'wallet', 'admin']);
      await load(false);
    } catch (actionError) {
      const message = getApiErrorMessage(actionError, 'Không thể cập nhật đơn hàng.');
      setError(message);
      appToast.error(message);
    } finally {
      setBusy('');
    }
  }

  return (
    <ShipperLayout>
      <PageHeader
        eyebrow="Bảng điều hành tài xế"
        accent="emerald"
        title="Điều phối giao hàng"
        description="Bật nhận đơn, theo dõi thu nhập và cập nhật trạng thái từng chặng giao hàng."
        action={
          <>
            <Link
              to="/shipper/profile"
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:bg-slate-50"
            >
              <UserRound size={14} />
              Hồ sơ
            </Link>
            <button
              type="button"
              onClick={() => void load()}
              disabled={loading}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:bg-slate-50 disabled:opacity-50"
            >
              <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
              Tải lại
            </button>
            <button
              type="button"
              onClick={() => void availability()}
              disabled={!canGoOnline || busy === 'availability'}
              aria-pressed={profile?.isAvailable ?? false}
              className={`inline-flex items-center gap-2 rounded-xl px-4 py-2.5 text-xs font-bold text-white shadow-sm transition disabled:opacity-50 ${
                profile?.isAvailable
                  ? 'bg-emerald-600 shadow-emerald-600/20 hover:bg-emerald-700'
                  : 'bg-slate-700 hover:bg-slate-800'
              }`}
            >
              <span
                className={`h-2 w-2 rounded-full ${
                  profile?.isAvailable ? 'animate-pulse bg-emerald-200' : 'bg-slate-400'
                }`}
              />
              <Power size={15} />
              {profile?.isAvailable ? 'Đang nhận đơn (Online)' : 'Bật nhận đơn'}
            </button>
          </>
        }
      />

      {error && (
        <div
          role="alert"
          className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
        >
          <span>{error}</span>
          <button type="button" onClick={() => void load()} className="font-bold underline">
            Thử lại
          </button>
        </div>
      )}

      {!loading && profile && !canGoOnline && (
        <p
          role="status"
          className="mb-4 rounded-2xl border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900"
        >
          {!isApproved
            ? 'Hồ sơ shipper chưa được duyệt nên chưa thể nhận đơn.'
            : 'Tài khoản shipper đang tạm dừng. Vui lòng liên hệ quản trị viên để mở lại.'}
        </p>
      )}

      <div className="mb-6 grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard
          label="Đơn đã nhận"
          value={stats?.totalAssignedOrders ?? '-'}
          detail="Tổng số đơn được phân công"
          icon={PackageCheck}
          tone="blue"
        />
        <StatCard
          label="Đã giao"
          value={stats?.totalCompletedOrders ?? '-'}
          detail="Đơn giao thành công"
          icon={Check}
          tone="green"
        />
        <StatCard
          label="Thu nhập"
          value={stats ? money.format(stats.totalEarnings) : '-'}
          detail="Tiền công từ đơn hoàn tất"
          icon={Wallet}
          tone="orange"
        />
        <StatCard
          label="Đánh giá"
          value={stats?.averageRating ? `${stats.averageRating} ★` : '-'}
          detail="Điểm đánh giá trung bình"
          icon={Bike}
          tone="purple"
        />
      </div>

      {codStatus && (
        <div
          className={`mb-6 flex flex-wrap items-center justify-between gap-4 rounded-2xl border px-5 py-4 shadow-sm ${
            codStatus.isCodLocked
              ? 'border-rose-200 bg-rose-50/90 text-rose-900'
              : codStatus.currentCodDebt > 0
                ? 'border-amber-200 bg-amber-50/80 text-amber-950'
                : 'border-emerald-200/80 bg-white text-slate-900'
          }`}
        >
          <div className="flex items-start gap-3">
            <span
              className={`mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${
                codStatus.isCodLocked
                  ? 'bg-rose-100 text-rose-700'
                  : codStatus.currentCodDebt > 0
                    ? 'bg-amber-100 text-amber-700'
                    : 'bg-emerald-100 text-emerald-700'
              }`}
            >
              {codStatus.isCodLocked ? <AlertTriangle size={18} /> : <Wallet size={18} />}
            </span>
            <div>
              <p className="text-sm font-bold">
                Ví ký quỹ COD: {money.format(codStatus.walletBalance)}{' '}
                <span className="ml-1 text-xs font-semibold opacity-80">
                  (Hạn mức nhận COD còn lại: {money.format(codStatus.availableCodCapacity)})
                </span>
              </p>
              <p className="mt-0.5 text-xs opacity-85">{codStatus.statusMessage}</p>
            </div>
          </div>
          <Link
            to="/account?tab=wallet"
            className="shrink-0 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-800 shadow-xs transition hover:border-orange-300 hover:text-orange-700"
          >
            Xem sổ ví
          </Link>
        </div>
      )}

      {canGoOnline && (
        <div className="mb-6 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-emerald-200/80 bg-white px-5 py-3.5 shadow-sm">
          <div className="flex items-center gap-3">
            <span
              className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${
                gpsEnabled ? 'bg-emerald-100 text-emerald-700' : 'bg-slate-100 text-slate-500'
              }`}
            >
              <Radio size={18} className={gpsEnabled ? 'animate-pulse' : ''} />
            </span>
            <div>
              <p className="text-sm font-bold text-slate-900">
                Chia sẻ vị trí GPS trực tiếp {gpsEnabled ? '(Đang phát)' : '(Đang tắt)'}
              </p>
              <p className="text-xs text-slate-500">
                {gpsStatus || 'Bật để khách hàng theo dõi hành trình giao hàng của bạn theo thời gian thực.'}
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={handleManualGpsPing}
              className="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-bold text-slate-700 transition hover:bg-slate-50"
            >
              <LocateFixed size={14} />
              Gửi vị trí ngay
            </button>
            <button
              type="button"
              onClick={() => {
                const next = !gpsEnabled;
                setGpsEnabled(next);
                if (next) appToast.success('Đã bật chia sẻ GPS trực tiếp.');
                else appToast.info('Đã tắt chia sẻ GPS trực tiếp.');
              }}
              className={`rounded-xl px-3.5 py-2 text-xs font-bold text-white transition ${
                gpsEnabled
                  ? 'bg-slate-800 hover:bg-slate-900'
                  : 'bg-emerald-600 hover:bg-emerald-700'
              }`}
            >
              {gpsEnabled ? 'Tắt GPS' : 'Bật phát GPS'}
            </button>
          </div>
        </div>
      )}

      <Panel
        title={
          activeView === 'available'
            ? 'Đơn đang chờ shipper'
            : activeView === 'assigned'
              ? 'Đơn đang thực hiện'
              : 'Lịch sử giao hàng'
        }
        subtitle={
          lastUpdated
            ? `Tự đồng bộ mỗi 15 giây · Cập nhật lúc ${lastUpdated.toLocaleTimeString('vi-VN')}`
            : 'Đang đồng bộ đơn hàng...'
        }
      >
        <div className="flex gap-1 overflow-x-auto border-b border-slate-100 bg-slate-50/50 px-4 pt-2">
          <Tab active={activeView === 'available'} onClick={() => selectView('available')}>
            Đơn chờ nhận
          </Tab>
          <Tab active={activeView === 'assigned'} onClick={() => selectView('assigned')}>
            {assignedCount > 0 ? `Đơn của tôi (${assignedCount})` : 'Đơn của tôi'}
          </Tab>
          <Tab active={activeView === 'completed'} onClick={() => selectView('completed')}>
            Lịch sử hoàn tất
          </Tab>
        </div>

        {canGoOnline && !profile?.isAvailable && activeView === 'available' && (
          <div className="mx-4 mt-4 rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
            Bạn đang tắt nhận đơn. Có thể xem đơn đang chờ, nhưng hãy bật{' '}
            <strong>Bật nhận đơn</strong> để nhận giao.
          </div>
        )}

        {hasActiveOrder && activeView === 'available' && (
          <div
            role="status"
            className="mx-4 mt-4 flex flex-wrap items-center justify-between gap-2 rounded-xl border border-sky-200 bg-sky-50 px-4 py-3 text-sm text-sky-900"
          >
            <span>
              Bạn đang có đơn cần xử lý. Hoàn tất hoặc trả đơn hiện tại trước khi nhận đơn mới.
            </span>
            <button
              type="button"
              onClick={() => setActiveView('assigned')}
              className="rounded-lg bg-sky-600 px-3 py-1.5 text-xs font-bold text-white hover:bg-sky-700"
            >
              Xem đơn của tôi
            </button>
          </div>
        )}

        {loading ? (
          <LoadingState message="Đang tải danh sách đơn hàng..." />
        ) : orders.length === 0 ? (
          <EmptyState
            icon={PackageCheck}
            title={
              activeView === 'available'
                ? hasActiveOrder
                  ? 'Bạn đã có đơn đang xử lý'
                  : 'Chưa có đơn chờ shipper nhận'
                : activeView === 'assigned'
                  ? 'Bạn chưa có đơn nào đang giao'
                  : 'Chưa có đơn hoàn tất'
            }
            description={
              activeView === 'available'
                ? hasActiveOrder
                  ? 'Danh sách nhận đơn sẽ mở lại sau khi bạn hoàn tất hoặc trả đơn hiện tại.'
                  : 'Đơn sẽ xuất hiện ngay khi nhà hàng xác nhận, kể cả khi món còn đang chuẩn bị.'
                : 'Danh sách sẽ tự động cập nhật khi có thay đổi.'
            }
          />
        ) : (
          <div className="grid gap-4 p-4 lg:grid-cols-2">
            {orders.map((order) => (
              <OrderCard
                key={order.id}
                order={order}
                busy={busy === order.id}
                view={activeView}
                canAccept={Boolean(profile?.isAvailable && !hasActiveOrder)}
                onAction={orderAction}
                onFail={() => {
                  setError('');
                  setFailingOrder(order);
                }}
                onRelease={() => {
                  setError('');
                  setReleasingOrder(order);
                }}
                onOpenChat={() => setChatOrder({ id: order.id, code: order.orderCode })}
              />
            ))}
          </div>
        )}
      </Panel>

      <CancelOrderModal
        isOpen={Boolean(failingOrder)}
        title={failingOrder ? `Báo giao thất bại #${failingOrder.orderCode}` : 'Báo giao thất bại'}
        subtitle="Đơn sẽ được hủy và thông báo cho khách hàng. Vui lòng ghi lý do chính xác."
        suggestedReasons={DELIVERY_FAILURE_REASONS}
        isSubmitting={Boolean(failingOrder && busy === failingOrder.id)}
        error={error}
        confirmText="Xác nhận giao thất bại"
        onConfirm={(reason) => {
          if (failingOrder) void orderAction(failingOrder, 'fail', reason);
        }}
        onClose={() => {
          if (failingOrder && busy === failingOrder.id) return;
          setFailingOrder(null);
          setError('');
        }}
      />
      <CancelOrderModal
        isOpen={Boolean(releasingOrder)}
        title={releasingOrder ? `Trả đơn #${releasingOrder.orderCode}` : 'Trả đơn hàng'}
        subtitle="Đơn sẽ được chuyển sang tài xế tiếp theo và không mời lại bạn cho đơn này."
        suggestedReasons={RELEASE_ORDER_REASONS}
        isSubmitting={Boolean(releasingOrder && busy === releasingOrder.id)}
        error={error}
        confirmText="Xác nhận trả đơn"
        onConfirm={(reason) => {
          if (releasingOrder) void orderAction(releasingOrder, 'release', reason);
        }}
        onClose={() => {
          if (releasingOrder && busy === releasingOrder.id) return;
          setReleasingOrder(null);
          setError('');
        }}
      />
      {chatOrder && (
        <OrderChatModal
          isOpen
          orderId={chatOrder.id}
          orderCode={chatOrder.code}
          senderContext="Shipper"
          initialChannel={ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER}
          onClose={() => setChatOrder(null)}
        />
      )}
    </ShipperLayout>
  );
}

function Tab({
  active,
  onClick,
  children,
}: {
  active: boolean;
  onClick: () => void;
  children: string;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`whitespace-nowrap border-b-2 px-3.5 py-3 text-sm font-bold transition ${
        active
          ? 'border-emerald-600 text-emerald-700'
          : 'border-transparent text-slate-500 hover:text-slate-800'
      }`}
    >
      {children}
    </button>
  );
}

function OrderCard({
  order,
  busy,
  view,
  canAccept,
  onAction,
  onFail,
  onRelease,
  onOpenChat,
}: {
  order: ShipperOrder;
  busy: boolean;
  view: View;
  canAccept: boolean;
  onAction: (
    order: ShipperOrder,
    action: 'accept' | 'pickup' | 'complete' | 'fail' | 'release',
    reason?: string
  ) => void;
  onFail: () => void;
  onRelease: () => void;
  onOpenChat: () => void;
}) {
  const next =
    view === 'available'
      ? (['accept', 'Nhận giao đơn này'] as const)
      : order.status === 'ReadyForPickup'
        ? (['pickup', 'Xác nhận đã lấy hàng'] as const)
        : order.status === 'Shipping'
          ? (['complete', 'Xác nhận giao thành công'] as const)
          : null;

  const mapUrl = `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(
    order.shippingAddress || ''
  )}`;

  return (
    <article className="flex flex-col justify-between rounded-2xl border border-slate-200/90 bg-white p-5 shadow-sm transition hover:border-emerald-300/80 hover:shadow-md">
      <div>
        <div className="flex items-start justify-between gap-3">
          <div>
            <p className="font-mono text-xs font-bold text-emerald-700">#{order.orderCode}</p>
            <h3 className="mt-1 font-display text-lg font-bold text-slate-900">
              {order.customerName}
            </h3>
            <p className="mt-1 flex items-center gap-1 text-xs text-slate-500">
              <Clock3 size={13} />
              {new Date(order.createdAt).toLocaleString('vi-VN')}
            </p>
          </div>
          <span
            className={`rounded-full px-2.5 py-1 text-[11px] font-bold ${
              statusColor[order.status] || 'bg-slate-100 text-slate-600'
            }`}
          >
            {statusName[order.status] || order.status}
          </span>
        </div>

        <div className="my-4 grid grid-cols-2 gap-3 rounded-xl bg-slate-50 p-3.5">
          <div>
            <p className="text-[11px] font-semibold uppercase tracking-wider text-slate-400">
              Giá trị đơn
            </p>
            <strong className="mt-0.5 block font-display text-base tabular-nums text-slate-900">
              {money.format(order.totalAmount)}
            </strong>
          </div>
          <div className="border-l border-slate-200 pl-3">
            <p className="text-[11px] font-semibold uppercase tracking-wider text-emerald-600">
              {view === 'completed' ? 'Tiền công nhận' : 'Tiền công dự kiến'}
            </p>
            <strong className="mt-0.5 block font-display text-base tabular-nums text-emerald-700">
              {money.format(order.shippingFee)}
            </strong>
          </div>
        </div>

        <p className="mb-3 flex items-start gap-2 text-xs leading-relaxed text-slate-600">
          <MapPin size={15} className="mt-0.5 shrink-0 text-sky-600" />
          <span>{order.shippingAddress || 'Chưa có địa chỉ giao hàng'}</span>
        </p>

        {order.prepMinutes != null && (
          <p className="mb-3 inline-flex items-center gap-1.5 rounded-lg bg-amber-50 px-2.5 py-1 text-xs font-semibold text-amber-800">
            <Clock3 size={13} />
            Dự kiến bếp nấu: {order.prepMinutes} phút
          </p>
        )}
      </div>

      <div>
        <div className="mt-2 flex gap-2">
          {next && (
            <button
              type="button"
              disabled={busy || (next[0] === 'accept' && !canAccept)}
              onClick={() => onAction(order, next[0])}
              className="flex flex-1 items-center justify-center gap-2 rounded-xl bg-emerald-600 px-3.5 py-2.5 text-xs font-bold text-white shadow-sm shadow-emerald-600/20 transition hover:bg-emerald-700 disabled:cursor-not-allowed disabled:opacity-50"
            >
              {next[0] === 'accept' ? <Check size={15} /> : <PackageCheck size={15} />}
              {busy ? 'Đang xử lý...' : next[1]}
            </button>
          )}
          {view === 'assigned' && order.status === 'Shipping' && (
            <button
              type="button"
              disabled={busy}
              onClick={onFail}
              className="inline-flex items-center gap-1 rounded-xl border border-red-200 bg-white px-3 py-2.5 text-xs font-bold text-red-600 transition hover:bg-red-50 disabled:opacity-50"
            >
              <AlertTriangle size={14} />
              Báo lỗi
            </button>
          )}
          {view === 'assigned' &&
            ['Confirmed', 'Preparing', 'ReadyForPickup'].includes(order.status) && (
              <button
                type="button"
                disabled={busy}
                onClick={onRelease}
                className="rounded-xl border border-red-200 bg-white px-3 py-2.5 text-xs font-bold text-red-600 transition hover:bg-red-50 disabled:opacity-50"
              >
                Trả đơn
              </button>
            )}
          {(view === 'assigned' || view === 'completed') && (
            <button
              type="button"
              onClick={onOpenChat}
              title={view === 'assigned' ? 'Nhắn tin với khách hàng' : 'Xem lịch sử trò chuyện'}
              className={`inline-flex items-center justify-center gap-1.5 rounded-xl px-3 py-2.5 text-xs font-bold transition ${
                view === 'assigned'
                  ? 'border border-emerald-200 bg-emerald-50 text-emerald-700 hover:bg-emerald-100'
                  : 'border border-slate-200 bg-white text-slate-600 hover:bg-slate-50'
              }`}
            >
              <MessageCircle size={15} />
              <span>{view === 'assigned' ? 'Nhắn khách' : 'Chat'}</span>
            </button>
          )}
          <a
            href={mapUrl}
            target="_blank"
            rel="noreferrer"
            title="Chỉ đường trên Google Maps"
            className="inline-flex items-center justify-center rounded-xl border border-slate-200 bg-white px-3 text-sky-700 transition hover:border-sky-300 hover:bg-sky-50"
          >
            <Navigation size={16} />
          </a>
        </div>

        {order.status === 'Shipping' && (
          <p className="mt-2.5 text-xs font-semibold text-sky-700">
            Đang trên đường giao tới khách hàng.
          </p>
        )}
        {view === 'assigned' && ['Confirmed', 'Preparing'].includes(order.status) && (
          <p className="mt-2.5 text-xs font-semibold text-amber-700">
            Nhà hàng đang chuẩn bị món — bạn có thể tới quán chờ lấy hàng.
          </p>
        )}
      </div>
    </article>
  );
}
