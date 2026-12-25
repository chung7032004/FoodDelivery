import { ReactNode, useEffect, useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import {
  Boxes,
  ChevronRight,
  Home,
  Landmark,
  LayoutDashboard,
  LogOut,
  Menu,
  MessageSquare,
  MessageSquareWarning,
  PackageOpen,
  ShoppingBag,
  Sparkles,
  Store,
  Ticket,
  Truck,
  Users,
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
    title: 'Tổng quan',
    items: [
      { label: 'Bảng điều hành', to: '/admin', icon: LayoutDashboard },
      { label: 'Tài chính & Quỹ sàn', to: '/admin/finance', icon: Landmark },
      { label: 'Phân tích AI', to: '/admin/ai-analytics', icon: Sparkles },
    ],
  },
  {
    title: 'Vận hành & Duyệt',
    items: [
      { label: 'Đơn hàng', to: '/admin/orders', icon: ShoppingBag },
      { label: 'Nhà hàng', to: '/admin/restaurants', icon: Store },
      { label: 'Hồ sơ Shipper', to: '/admin/shippers', icon: Truck },
      { label: 'Đánh giá', to: '/admin/reviews', icon: MessageSquare },
    ],
  },
  {
    title: 'Thực đơn & Ưu đãi',
    items: [
      { label: 'Danh mục', to: '/admin/categories', icon: Boxes },
      { label: 'Sản phẩm', to: '/admin/products', icon: PackageOpen },
      { label: 'Khuyến mãi', to: '/admin/vouchers', icon: Ticket },
    ],
  },
  {
    title: 'Người dùng & Quyền',
    items: [
      { label: 'Tài khoản', to: '/admin/users', icon: Users },
      { label: 'Khiếu nại quyền', to: '/admin/role-appeals', icon: MessageSquareWarning },
    ],
  },
];

const allNavItems = navGroups.flatMap((group) => group.items);

export function AdminLayout({ children }: { children: ReactNode }) {
  const location = useLocation();
  const { user, logout } = useAuth();
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

  const activeNav = allNavItems.find((item) => item.to === location.pathname);

  useEffect(() => {
    setMobileMenuOpen(false);
  }, [location.pathname]);

  useEffect(() => {
    document.body.style.overflow = mobileMenuOpen ? 'hidden' : '';
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setMobileMenuOpen(false);
    };
    window.addEventListener('keydown', handleKeyDown);
    return () => {
      document.body.style.overflow = '';
      window.removeEventListener('keydown', handleKeyDown);
    };
  }, [mobileMenuOpen]);

  const renderNavigation = (isMobile = false) => (
    <nav className={`${isMobile ? 'space-y-5' : 'min-h-0 flex-1 space-y-5 overflow-y-auto'} px-3.5 py-4`}>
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
                  className={`group flex items-center justify-between rounded-xl px-3 py-2.5 text-sm font-semibold transition-all duration-150 ${
                    active
                      ? 'bg-gradient-to-r from-[#E8441A] to-[#FF6B35] text-white shadow-md shadow-orange-500/20'
                      : 'text-slate-600 hover:bg-orange-50 hover:text-orange-700'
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

  return (
    <div className="flex h-screen overflow-hidden bg-slate-50 text-slate-900">
      {/* Sidebar Desktop */}
      <aside className="hidden h-screen w-[272px] shrink-0 flex-col border-r border-slate-200/80 bg-white lg:flex">
        <Brand />
        {renderNavigation()}
        <AccountFooter userName={user?.name} email={user?.email} logout={logout} />
      </aside>

      {/* Overlay Mobile */}
      {mobileMenuOpen && (
        <div
          className="fixed inset-0 z-40 bg-slate-950/45 backdrop-blur-xs transition-opacity lg:hidden"
          onClick={() => setMobileMenuOpen(false)}
          aria-hidden="true"
        />
      )}

      {/* Sidebar Mobile */}
      <aside
        className={`fixed inset-y-0 left-0 z-50 flex w-[min(86vw,19.5rem)] flex-col bg-white shadow-2xl transition-transform duration-300 ease-in-out lg:hidden ${
          mobileMenuOpen ? 'translate-x-0' : '-translate-x-full'
        }`}
      >
        <div className="flex items-center justify-between border-b border-slate-200">
          <Brand />
          <button
            type="button"
            onClick={() => setMobileMenuOpen(false)}
            aria-label="Đóng menu"
            className="mr-3 rounded-xl p-2 text-slate-500 transition hover:bg-slate-100"
          >
            <X size={19} />
          </button>
        </div>
        <div className="min-h-0 flex-1 overflow-y-auto">{renderNavigation(true)}</div>
        <AccountFooter userName={user?.name} email={user?.email} logout={logout} />
      </aside>

      {/* Main Content Area */}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 flex h-16 shrink-0 items-center justify-between border-b border-slate-200/80 bg-white/90 px-4 backdrop-blur-md sm:px-6">
          <div className="flex items-center gap-3">
            <button
              type="button"
              onClick={() => setMobileMenuOpen(true)}
              aria-label="Mở menu quản trị"
              className="rounded-xl p-2 text-orange-600 transition hover:bg-orange-50 lg:hidden"
            >
              <Menu size={20} />
            </button>
            <div>
              <p className="hidden text-[10.5px] font-bold uppercase tracking-[0.16em] text-orange-600 sm:block">
                EatRush Control Center
              </p>
              <h2 className="font-display text-base font-bold text-slate-900 sm:text-lg">
                {activeNav?.label || 'Quản trị hệ thống'}
              </h2>
            </div>
          </div>

          <div className="flex items-center gap-2.5 sm:gap-3">
            <Link
              to="/"
              title="Sang trang người dùng"
              className="hidden items-center gap-2 rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-semibold text-slate-600 transition hover:border-orange-300 hover:bg-orange-50/40 hover:text-orange-700 sm:flex"
            >
              <Home size={15} />
              Trang người dùng
            </Link>
            <NotificationBell appearance="light" />
            <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-orange-100 text-xs font-bold text-orange-700 ring-1 ring-orange-200/70">
              {user?.name?.slice(0, 2).toUpperCase() || 'AD'}
            </span>
          </div>
        </header>

        <main className="min-h-0 flex-1 overflow-y-auto">
          <div className="mx-auto max-w-[1520px] p-4 sm:p-6 lg:p-7">{children}</div>
        </main>
      </div>
    </div>
  );
}

function Brand() {
  return (
    <Link to="/admin" className="flex h-16 shrink-0 items-center gap-3 border-b border-slate-200/80 px-5">
      <span className="flex h-9 w-9 items-center justify-center rounded-xl bg-gradient-to-br from-[#E8441A] to-[#FF6B35] text-lg font-extrabold text-white shadow-md shadow-orange-500/20">
        E
      </span>
      <span className="font-display text-xl font-extrabold tracking-tight">
        <span className="text-[#E8441A]">Eat</span>
        <span className="text-slate-700">Rush</span>
      </span>
      <span className="rounded-md bg-orange-50 px-2 py-0.5 text-[10px] font-bold uppercase tracking-wider text-orange-700 ring-1 ring-orange-200/70">
        Admin
      </span>
    </Link>
  );
}

function AccountFooter({
  userName,
  email,
  logout,
}: {
  userName?: string;
  email?: string;
  logout: () => Promise<void>;
}) {
  return (
    <div className="shrink-0 border-t border-slate-200/80 bg-slate-50/70 p-3.5">
      <div className="mb-2.5 flex items-center gap-3 rounded-xl bg-white px-3 py-2.5 ring-1 ring-slate-200/70">
        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-orange-100 text-xs font-bold text-orange-700">
          {userName?.slice(0, 2).toUpperCase() || 'AD'}
        </span>
        <div className="min-w-0">
          <p className="truncate text-sm font-semibold text-slate-900">{userName || 'Admin'}</p>
          <p className="truncate text-xs text-slate-500">{email || ''}</p>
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
}
