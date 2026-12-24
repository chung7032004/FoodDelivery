import { ReactNode, useEffect, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import {
  ChevronRight,
  ClipboardList,
  Home,
  LayoutDashboard,
  LogOut,
  Menu,
  PackageOpen,
  SlidersHorizontal,
  Store,
  Ticket,
  X,
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { useAuth } from '@/contexts/AuthContext';
import { NotificationBell } from '@/components/notifications/NotificationBell';

interface NavGroup {
  title: string;
  items: { label: string; to: string; icon: LucideIcon }[];
}

const navGroups: NavGroup[] = [
  {
    title: 'Vận hành hàng ngày',
    items: [
      { label: 'Tổng quan & Doanh thu', to: '/restaurant', icon: LayoutDashboard },
      { label: 'Quản lý đơn hàng', to: '/restaurant/orders', icon: ClipboardList },
    ],
  },
  {
    title: 'Cửa hàng & Thực đơn',
    items: [
      { label: 'Thực đơn món ăn', to: '/restaurant/menu', icon: PackageOpen },
      { label: 'Tùy chọn & Topping', to: '/restaurant/modifiers', icon: SlidersHorizontal },
      { label: 'Khuyến mãi quán', to: '/restaurant/vouchers', icon: Ticket },
      { label: 'Thông tin nhà hàng', to: '/restaurant/settings', icon: Store },
    ],
  },
];

const allNavItems = navGroups.flatMap((group) => group.items);

export function RestaurantLayout({ children }: { children: ReactNode }) {
  const location = useLocation();
  const { user, logout } = useAuth();
  const [open, setOpen] = useState(false);

  const activeNav = allNavItems.find((item) => item.to === location.pathname);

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

  return (
    <div className="flex h-screen overflow-hidden bg-slate-50 text-slate-900">
      {/* Sidebar Desktop */}
      <aside className="hidden h-screen w-[272px] shrink-0 flex-col border-r border-slate-200/80 bg-white lg:flex">
        <Brand />
        <div className="min-h-0 flex-1 overflow-y-auto">
          <NavigationMenu currentPath={location.pathname} />
        </div>
        <UserFooter user={user} onLogout={() => void logout()} />
      </aside>

      {/* Overlay Mobile */}
      {open && (
        <div
          className="fixed inset-0 z-40 bg-slate-950/45 backdrop-blur-xs lg:hidden"
          onClick={() => setOpen(false)}
          aria-hidden="true"
        />
      )}

      {/* Sidebar Mobile Drawer */}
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
        <div className="min-h-0 flex-1 overflow-y-auto">
          <NavigationMenu currentPath={location.pathname} />
        </div>
        <UserFooter user={user} onLogout={() => void logout()} />
      </aside>

      {/* Main Content */}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 flex h-16 shrink-0 items-center justify-between border-b border-slate-200/80 bg-white/90 px-4 backdrop-blur-md sm:px-6">
          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={() => setOpen(true)}
              aria-label="Mở menu nhà hàng"
              className="rounded-xl p-2 text-sky-700 transition hover:bg-sky-50 lg:hidden"
            >
              <Menu size={20} />
            </button>
            <div>
              <p className="hidden text-[10.5px] font-bold uppercase tracking-[0.16em] text-sky-600 sm:block">
                Restaurant Workspace
              </p>
              <h2 className="font-display text-base font-bold text-slate-900 sm:text-lg">
                {activeNav?.label || 'Không gian nhà hàng'}
              </h2>
            </div>
          </div>

          <div className="flex items-center gap-2.5 sm:gap-3">
            <Link
              to="/"
              className="hidden items-center gap-2 rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-semibold text-slate-600 transition hover:border-sky-300 hover:bg-sky-50/40 hover:text-sky-700 sm:flex"
            >
              <Home size={15} />
              Trang người dùng
            </Link>
            <NotificationBell appearance="light" />
            <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-sky-100 text-xs font-bold text-sky-700 ring-1 ring-sky-200/70">
              {user?.name?.slice(0, 2).toUpperCase() || 'QU'}
            </span>
          </div>
        </header>

        <main className="min-h-0 flex-1 overflow-y-auto">
          <div className="mx-auto max-w-[1480px] p-4 sm:p-6 lg:p-7">{children}</div>
        </main>
      </div>
    </div>
  );
}

function Brand() {
  return (
    <Link
      to="/restaurant"
      className="flex h-16 shrink-0 items-center gap-3 border-b border-slate-200/80 px-5"
    >
      <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-gradient-to-br from-sky-600 to-blue-500 text-lg font-extrabold text-white shadow-md shadow-sky-600/20">
        E
      </span>
      <span className="font-display text-xl font-extrabold tracking-tight">
        <span className="text-[#E8441A]">Eat</span>
        <span className="text-slate-700">Rush</span>
      </span>
      <span className="rounded-md bg-sky-50 px-2 py-0.5 text-[10px] font-bold uppercase tracking-wider text-sky-700 ring-1 ring-sky-200/70">
        Quán
      </span>
    </Link>
  );
}

function NavigationMenu({ currentPath }: { currentPath: string }) {
  return (
    <nav className="space-y-5 px-3.5 py-4">
      {navGroups.map((group) => (
        <div key={group.title}>
          <p className="mb-1.5 px-3 text-[10.5px] font-bold uppercase tracking-[0.14em] text-slate-400">
            {group.title}
          </p>
          <div className="space-y-1">
            {group.items.map(({ label, to, icon: Icon }) => {
              const active = currentPath === to;
              return (
                <Link
                  key={to}
                  to={to}
                  className={`flex items-center justify-between rounded-xl px-3 py-2.5 text-sm font-semibold transition-all duration-150 ${
                    active
                      ? 'bg-gradient-to-r from-sky-600 to-blue-500 text-white shadow-md shadow-sky-600/20'
                      : 'text-slate-600 hover:bg-sky-50 hover:text-sky-700'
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
}

function UserFooter({
  user,
  onLogout,
}: {
  user: { name?: string; email?: string } | null;
  onLogout: () => void;
}) {
  const avatarText = user?.name ? user.name.slice(0, 2).toUpperCase() : 'QU';

  return (
    <div className="shrink-0 border-t border-slate-200/80 bg-slate-50/70 p-3.5">
      <div className="mb-2.5 flex items-center gap-3 rounded-xl bg-white px-3 py-2.5 ring-1 ring-slate-200/70">
        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-sky-100 text-xs font-bold text-sky-700">
          {avatarText}
        </span>
        <div className="min-w-0">
          <p className="truncate text-sm font-semibold text-slate-900">
            {user?.name || 'Quản lý quán'}
          </p>
          <p className="truncate text-xs text-slate-500">{user?.email || ''}</p>
        </div>
      </div>
      <button
        type="button"
        onClick={onLogout}
        className="flex w-full items-center justify-center gap-2 rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-semibold text-slate-600 transition hover:border-red-200 hover:bg-red-50 hover:text-red-600"
      >
        <LogOut size={15} />
        Đăng xuất
      </button>
    </div>
  );
}
