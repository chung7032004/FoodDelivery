import { ReactNode, useCallback, useEffect, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import {
  Bike,
  ChevronRight,
  ClipboardList,
  Home,
  LogOut,
  Menu,
  PackageCheck,
  UserRound,
  X,
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { useAuth } from '@/contexts/AuthContext';
import { tokenStore } from '@/services/api';
import { NotificationBell } from '@/components/notifications/NotificationBell';
import { ShipperOfferModal } from '@/components/modals/ShipperOfferModal';
import { trackingService, type ShipperOrderOffer } from '@/services/tracking.service';
import { appToast, getApiErrorMessage } from '@/utils/toast';

function getHubUrl() {
  const apiUrl = new URL((import.meta.env.VITE_API_URL || '/api').trim(), window.location.origin);
  const apiPath = apiUrl.pathname.replace(/\/api\/?$/, '');
  apiUrl.pathname = `${apiPath}/notificationHub`;
  apiUrl.search = '';
  apiUrl.hash = '';
  return apiUrl.toString();
}

interface NavGroup {
  title: string;
  items: { label: string; to: string; icon: LucideIcon }[];
}

const navGroups: NavGroup[] = [
  {
    title: 'Điều phối giao hàng',
    items: [
      { label: 'Tổng quan', to: '/shipper', icon: Bike },
      { label: 'Đơn chờ nhận', to: '/shipper/orders', icon: ClipboardList },
      { label: 'Đơn đang giao', to: '/shipper/assigned', icon: PackageCheck },
    ],
  },
  {
    title: 'Cá nhân',
    items: [{ label: 'Hồ sơ tài xế', to: '/shipper/profile', icon: UserRound }],
  },
];

const allNavItems = navGroups.flatMap((group) => group.items);

export function ShipperLayout({ children }: { children: ReactNode }) {
  const location = useLocation();
  const navigate = useNavigate();
  const { user, logout } = useAuth();
  const [open, setOpen] = useState(false);
  const [activeOffer, setActiveOffer] = useState<ShipperOrderOffer | null>(null);
  const [offerSubmitting, setOfferSubmitting] = useState(false);

  const activeNav = allNavItems.find((item) => item.to === location.pathname);

  const fetchCurrentOffer = useCallback(async () => {
    try {
      const res = await trackingService.getCurrentOffer();
      if (res.isSuccess && res.data && res.data.remainingSeconds > 0) {
        setActiveOffer(res.data);
      }
    } catch {
      // Ignore silent polling errors
    }
  }, []);

  useEffect(() => {
    if (!user?.id) return;
    void fetchCurrentOffer();

    let disposed = false;
    const connection = new HubConnectionBuilder()
      .withUrl(getHubUrl(), {
        accessTokenFactory: () => tokenStore.get() ?? '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(LogLevel.Error)
      .build();

    connection.on('OrderOfferReceived', (offer: ShipperOrderOffer) => {
      if (disposed) return;
      setActiveOffer(offer);
    });

    connection.on('OrderOfferExpired', (payload: { orderId?: string; reason?: string }) => {
      if (disposed) return;
      setActiveOffer((current) => {
        if (!current) return null;
        if (payload?.orderId && current.orderId !== payload.orderId) return current;
        appToast.warning(payload?.reason ?? 'Lời mời nhận đơn đã hết thời gian 30 giây.');
        return null;
      });
    });

    connection.start().catch(() => undefined);

    return () => {
      disposed = true;
      connection.stop().catch(() => undefined);
    };
  }, [fetchCurrentOffer, user?.id]);

  const handleAcceptOffer = useCallback(async (orderId: string) => {
    setOfferSubmitting(true);
    try {
      const res = await trackingService.acceptOffer(orderId);
      if (!res.isSuccess) throw new Error(res.message ?? 'Không thể nhận đơn hàng.');
      setActiveOffer(null);
      appToast.success('Đã chấp nhận đơn hàng! Chuyển sang mục Đơn đang giao.');
      window.dispatchEvent(new CustomEvent('shipper-orders-updated'));
      if (location.pathname !== '/shipper/assigned') {
        navigate('/shipper/assigned');
      }
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Lời mời nhận đơn đã hết hạn hoặc không còn khả dụng.'));
      setActiveOffer(null);
    } finally {
      setOfferSubmitting(false);
    }
  }, [location.pathname, navigate]);

  const handleRejectOffer = useCallback(async (orderId: string, reason?: string) => {
    setOfferSubmitting(true);
    try {
      const res = await trackingService.rejectOffer(orderId, reason);
      if (!res.isSuccess) throw new Error(res.message ?? 'Không thể từ chối đơn.');
      setActiveOffer(null);
      appToast.info('Đã từ chối lời mời. Hệ thống đang chuyển đơn sang tài xế tiếp theo.');
      window.dispatchEvent(new CustomEvent('shipper-orders-updated'));
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể từ chối lời mời.'));
      setActiveOffer(null);
    } finally {
      setOfferSubmitting(false);
    }
  }, []);

  const handleOfferExpired = useCallback(() => {
    setActiveOffer(null);
    appToast.warning('Lời mời nhận đơn đã hết thời gian 30 giây.');
  }, []);

  useEffect(() => {
    setOpen(false);
  }, [location.pathname]);

  useEffect(() => {
    document.body.style.overflow = open ? 'hidden' : '';
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false);
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => {
      document.body.style.overflow = '';
      window.removeEventListener('keydown', handleKeyDown);
    };
  }, [open]);

  const menu = (
    <nav className="space-y-5 px-3.5 py-4">
      {navGroups.map((group) => (
        <div key={group.title}>
          <p className="mb-1.5 px-3 text-[10.5px] font-bold uppercase tracking-[0.14em] text-slate-400">
            {group.title}
          </p>
          <div className="space-y-1">
            {group.items.map(({ label, to, icon: Icon }) => {
              const active = location.pathname === to;
              return (
                <Link
                  key={to}
                  to={to}
                  className={`flex items-center justify-between rounded-xl px-3 py-2.5 text-sm font-semibold transition-all duration-150 ${
                    active
                      ? 'bg-gradient-to-r from-emerald-600 to-teal-500 text-white shadow-md shadow-emerald-600/20'
                      : 'text-slate-600 hover:bg-emerald-50 hover:text-emerald-700'
                  }`}
                >
                  <span className="flex items-center gap-3">
                    <Icon size={17} strokeWidth={active ? 2.3 : 1.9} />
                    {label}
                  </span>
                  {active && <ChevronRight size={15} className="opacity-90" />}
                </Link>
              );
            })}
          </div>
        </div>
      ))}

      <div className="border-t border-slate-100 pt-4">
        <p className="mb-1.5 px-3 text-[10.5px] font-bold uppercase tracking-[0.14em] text-slate-400">
          Chuyển không gian
        </p>
        <Link
          to="/"
          className="flex items-center gap-3 rounded-xl px-3 py-2.5 text-sm font-semibold text-slate-600 transition hover:bg-slate-100 hover:text-slate-900"
        >
          <Home size={17} />
          Trang người dùng
        </Link>
      </div>
    </nav>
  );

  const footer = (
    <div className="shrink-0 border-t border-slate-200/80 bg-slate-50/70 p-3.5">
      <div className="mb-2.5 flex items-center gap-3 rounded-xl bg-white px-3 py-2.5 ring-1 ring-slate-200/70">
        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-emerald-100 text-xs font-bold text-emerald-700">
          {user?.name?.slice(0, 2).toUpperCase() || 'TX'}
        </span>
        <div className="min-w-0">
          <p className="truncate text-sm font-semibold text-slate-900">{user?.name || 'Tài xế'}</p>
          <p className="truncate text-xs text-slate-500">{user?.email || ''}</p>
        </div>
      </div>
      <button
        type="button"
        onClick={() => void logout()}
        className="flex w-full items-center justify-center gap-2 rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-semibold text-slate-600 transition hover:border-red-200 hover:bg-red-50 hover:text-red-600"
      >
        <LogOut size={15} />
        Đăng xuất
      </button>
    </div>
  );

  return (
    <div className="flex h-screen overflow-hidden bg-slate-50 text-slate-900">
      <aside className="hidden h-screen w-[272px] shrink-0 flex-col border-r border-slate-200/80 bg-white lg:flex">
        <Brand />
        <div className="min-h-0 flex-1 overflow-y-auto">{menu}</div>
        {footer}
      </aside>

      {open && (
        <div
          className="fixed inset-0 z-40 bg-slate-950/45 backdrop-blur-xs lg:hidden"
          onClick={() => setOpen(false)}
          aria-hidden="true"
        />
      )}

      <aside
        className={`fixed inset-y-0 left-0 z-50 flex w-[min(86vw,19.5rem)] flex-col bg-white shadow-2xl transition-transform duration-300 ease-in-out lg:hidden ${
          open ? 'translate-x-0' : '-translate-x-full'
        }`}
      >
        <div className="flex items-center justify-between border-b border-slate-200">
          <Brand />
          <button
            type="button"
            onClick={() => setOpen(false)}
            aria-label="Đóng menu"
            className="mr-3 rounded-xl p-2 text-slate-500 transition hover:bg-slate-100"
          >
            <X size={19} />
          </button>
        </div>
        <div className="min-h-0 flex-1 overflow-y-auto">{menu}</div>
        {footer}
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 flex h-16 shrink-0 items-center justify-between border-b border-slate-200/80 bg-white/90 px-4 backdrop-blur-md sm:px-6">
          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={() => setOpen(true)}
              aria-label="Mở menu shipper"
              className="rounded-xl p-2 text-emerald-700 transition hover:bg-emerald-50 lg:hidden"
            >
              <Menu size={20} />
            </button>
            <div>
              <p className="hidden text-[10.5px] font-bold uppercase tracking-[0.16em] text-emerald-600 sm:block">
                Delivery Workspace
              </p>
              <h2 className="font-display text-base font-bold text-slate-900 sm:text-lg">
                {activeNav?.label || 'Không gian tài xế'}
              </h2>
            </div>
          </div>

          <div className="flex items-center gap-2.5 sm:gap-3">
            <Link
              to="/"
              className="hidden items-center gap-2 rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-semibold text-slate-600 transition hover:border-emerald-300 hover:bg-emerald-50/40 hover:text-emerald-700 sm:flex"
            >
              <Home size={15} />
              Trang người dùng
            </Link>
            <NotificationBell appearance="light" />
            <Link
              to="/shipper/profile"
              title="Hồ sơ tài xế"
              className="flex h-9 w-9 items-center justify-center rounded-xl bg-emerald-100 text-xs font-bold text-emerald-700 ring-1 ring-emerald-200/70 transition hover:bg-emerald-200/70"
            >
              {user?.name?.slice(0, 2).toUpperCase() || 'TX'}
            </Link>
          </div>
        </header>

        <main className="min-h-0 flex-1 overflow-y-auto">
          <div className="mx-auto max-w-[1380px] p-4 sm:p-6 lg:p-7">{children}</div>
        </main>
      </div>

      <ShipperOfferModal
        offer={activeOffer}
        isSubmitting={offerSubmitting}
        onAccept={(orderId) => void handleAcceptOffer(orderId)}
        onReject={(orderId, reason) => void handleRejectOffer(orderId, reason)}
        onExpired={handleOfferExpired}
      />
    </div>
  );
}

function Brand() {
  return (
    <Link
      to="/shipper"
      className="flex h-16 shrink-0 items-center gap-3 border-b border-slate-200/80 px-5"
    >
      <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-gradient-to-br from-emerald-600 to-teal-500 text-lg font-extrabold text-white shadow-md shadow-emerald-600/20">
        E
      </span>
      <span className="font-display text-xl font-extrabold tracking-tight">
        <span className="text-[#E8441A]">Eat</span>
        <span className="text-slate-700">Rush</span>
      </span>
      <span className="rounded-md bg-emerald-50 px-2 py-0.5 text-[10px] font-bold uppercase tracking-wider text-emerald-700 ring-1 ring-emerald-200/70">
        Shipper
      </span>
    </Link>
  );
}
