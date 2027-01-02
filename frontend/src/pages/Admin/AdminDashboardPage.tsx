import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  Boxes,
  MessageSquare,
  MessageSquareWarning,
  RefreshCw,
  ShoppingBag,
  Store,
  Truck,
  Users,
} from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import { adminService } from '@/services/admin.service';
import { categoryService } from '@/services/category.service';
import { productService } from '@/services/product.service';
import { restaurantService } from '@/services/restaurant.service';
import { useRealtimeRefresh } from '@/services/realtimeSync';
import {
  LoadingState,
  PageHeader,
  Panel,
  PanelLink,
  ProgressBar,
  StatCard,
} from '@/components/admin/AdminUI';
import { appToast, getApiErrorMessage } from '@/utils/toast';

interface ExtendedDashboardStats {
  users: number;
  activeUsers: number;
  orders: number;
  completedOrders: number;
  categories: number;
  products: number;
  pendingShippers: number;
  pendingRestaurants: number;
  pendingAppeals: number;
  reviews: number;
}

export default function AdminDashboardPage() {
  const [stats, setStats] = useState<ExtendedDashboardStats>({
    users: 0,
    activeUsers: 0,
    orders: 0,
    completedOrders: 0,
    categories: 0,
    products: 0,
    pendingShippers: 0,
    pendingRestaurants: 0,
    pendingAppeals: 0,
    reviews: 0,
  });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  const fetchDashboardData = useCallback(async (showToastOnError = false, silent = false) => {
    if (!silent) setLoading(true);
    if (!silent) setError('');
    try {
      const [
        users,
        activeUsers,
        orders,
        completedOrders,
        categories,
        products,
        shippers,
        pendingRestaurants,
        appeals,
        reviews,
      ] = await Promise.all([
        adminService.getUsers({ page: 1, pageSize: 1 }),
        adminService.getUsers({ isActive: true, page: 1, pageSize: 1 }),
        adminService.getOrders({ page: 1, pageSize: 1 }),
        adminService.getOrders({ status: 'Completed', page: 1, pageSize: 1 }),
        categoryService.getAll({ page: 1, pageSize: 1 }),
        productService.getAll({ page: 1, pageSize: 1 }),
        adminService.getPendingShippers(1, 1),
        restaurantService.getAdminRestaurants(1, 1, 0),
        adminService.getRoleAppeals(),
        adminService.getReviews({ page: 1, pageSize: 1 }),
      ]);

      setStats({
        users: users?.meta?.totalCount || 0,
        activeUsers: activeUsers?.meta?.totalCount || 0,
        orders: orders?.meta?.totalCount || 0,
        completedOrders: completedOrders?.meta?.totalCount || 0,
        categories: categories?.data?.meta?.totalCount || 0,
        products: products?.data?.meta?.totalCount || 0,
        pendingShippers: shippers?.meta?.totalCount || 0,
        pendingRestaurants: pendingRestaurants?.meta?.totalCount || 0,
        pendingAppeals: Array.isArray(appeals) ? appeals.length : 0,
        reviews: reviews?.meta?.totalCount || 0,
      });
      setError('');
    } catch (err) {
      if (!silent) {
        const message = getApiErrorMessage(err, 'Không thể tải dữ liệu tổng quan. Vui lòng thử lại sau.');
        setError(message);
        if (showToastOnError) appToast.error(message);
      }
    } finally {
      if (!silent) setLoading(false);
    }
  }, []);

  useEffect(() => {
    void fetchDashboardData(false, false);
  }, [fetchDashboardData]);

  useRealtimeRefresh(['all'], () => {
    void fetchDashboardData(false, true);
  });

  const activeUserRate = stats.users > 0 ? Math.round((stats.activeUsers / stats.users) * 100) : 0;
  const completedOrderRate = stats.orders > 0 ? Math.round((stats.completedOrders / stats.orders) * 100) : 0;
  const totalPendingTasks = stats.pendingShippers + stats.pendingRestaurants + stats.pendingAppeals;

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Tổng quan hệ thống"
        title="Bảng điều hành EatRush"
        description="Theo dõi chỉ số nền tảng, hồ sơ đối tác chờ duyệt và các tác vụ cần xử lý ngay."
        action={
          <button
            type="button"
            onClick={() => void fetchDashboardData(true)}
            disabled={loading}
            className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-orange-300 hover:text-orange-700 disabled:opacity-50"
          >
            <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
            Làm mới
          </button>
        }
      />

      {error && (
        <div
          role="alert"
          className="mb-6 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
        >
          <span>{error}</span>
          <button
            type="button"
            onClick={() => void fetchDashboardData(true)}
            className="font-bold underline"
          >
            Thử lại
          </button>
        </div>
      )}

      {loading ? (
        <Panel>
          <LoadingState message="Đang tổng hợp dữ liệu hệ thống..." />
        </Panel>
      ) : (
        <>
          {/* Stat Cards */}
          <div className="mb-6 grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard
              label="Tài khoản"
              value={stats.users}
              detail={`${stats.activeUsers} tài khoản đang hoạt động`}
              icon={Users}
              tone="blue"
              href="/admin/users"
            />
            <StatCard
              label="Đơn hàng"
              value={stats.orders}
              detail={`${stats.completedOrders} đơn đã giao hoàn tất`}
              icon={ShoppingBag}
              tone="orange"
              href="/admin/orders"
            />
            <StatCard
              label="Sản phẩm"
              value={stats.products}
              detail={`Thuộc ${stats.categories} danh mục hệ thống`}
              icon={Boxes}
              tone="green"
              href="/admin/products"
            />
            <StatCard
              label="Cần duyệt ngay"
              value={totalPendingTasks}
              detail={`${stats.pendingRestaurants} nhà hàng · ${stats.pendingShippers} shipper · ${stats.pendingAppeals} khiếu nại`}
              icon={Store}
              tone={totalPendingTasks > 0 ? 'amber' : 'purple'}
              href={
                stats.pendingRestaurants > 0
                  ? '/admin/restaurants'
                  : stats.pendingShippers > 0
                    ? '/admin/shippers'
                    : '/admin/role-appeals'
              }
            />
          </div>

          {/* Middle Row */}
          <div className="grid gap-6 xl:grid-cols-[1.35fr_0.95fr]">
            <Panel
              title="Hàng đợi cần xử lý"
              subtitle="Ưu tiên duyệt hồ sơ đối tác và phản hồi khiếu nại"
            >
              <div className="divide-y divide-slate-100">
                <QueueRow
                  icon={Store}
                  label="Hồ sơ nhà hàng chờ duyệt"
                  count={stats.pendingRestaurants}
                  highlight={stats.pendingRestaurants > 0}
                  to="/admin/restaurants"
                />
                <QueueRow
                  icon={Truck}
                  label="Hồ sơ shipper chờ duyệt"
                  count={stats.pendingShippers}
                  highlight={stats.pendingShippers > 0}
                  to="/admin/shippers"
                />
                <QueueRow
                  icon={MessageSquareWarning}
                  label="Khiếu nại thu hồi quyền"
                  count={stats.pendingAppeals}
                  highlight={stats.pendingAppeals > 0}
                  to="/admin/role-appeals"
                />
                <QueueRow
                  icon={MessageSquare}
                  label="Đánh giá món ăn toàn hệ thống"
                  count={stats.reviews}
                  highlight={false}
                  to="/admin/reviews"
                />
              </div>
            </Panel>

            <Panel
              title="Chỉ số vận hành thực tế"
              subtitle="Tính trực tiếp từ dữ liệu hệ thống"
            >
              <div className="space-y-5 p-5">
                <ProgressBar
                  label={`Tài khoản đang hoạt động (${stats.activeUsers}/${stats.users})`}
                  value={activeUserRate}
                  color="bg-sky-500"
                />
                <ProgressBar
                  label={`Tỷ lệ đơn hoàn tất (${stats.completedOrders}/${stats.orders})`}
                  value={completedOrderRate}
                  color="bg-emerald-500"
                />
                <div className="rounded-xl border border-slate-100 bg-slate-50/80 p-4 text-xs leading-relaxed text-slate-600">
                  {totalPendingTasks > 0 ? (
                    <>
                      Hiện có <strong className="text-orange-600">{totalPendingTasks}</strong> yêu cầu
                      đang chờ quản trị viên xét duyệt. Hãy kiểm tra các hàng đợi bên cạnh để xử lý kịp thời.
                    </>
                  ) : (
                    <>
                      Tất cả hồ sơ nhà hàng, shipper và khiếu nại quyền hiện đã được xử lý xong.
                    </>
                  )}
                </div>
              </div>
            </Panel>
          </div>

          {/* Quick Workspaces */}
          <div className="mt-6">
            <Panel
              title="Khu vực quản lý nhanh"
              subtitle="Truy cập nhanh các phân hệ quản trị thường dùng"
              action={<PanelLink to="/admin/orders">Xem đơn hàng</PanelLink>}
            >
              <div className="grid gap-3 p-5 sm:grid-cols-2 lg:grid-cols-4">
                <WorkItem
                  icon={Users}
                  title="Tài khoản & Quyền"
                  value={`${stats.users} tài khoản`}
                  to="/admin/users"
                  color="bg-sky-50 text-sky-600"
                />
                <WorkItem
                  icon={Boxes}
                  title="Danh mục món ăn"
                  value={`${stats.categories} danh mục`}
                  to="/admin/categories"
                  color="bg-violet-50 text-violet-600"
                />
                <WorkItem
                  icon={ShoppingBag}
                  title="Sản phẩm & Thực đơn"
                  value={`${stats.products} món ăn`}
                  to="/admin/products"
                  color="bg-emerald-50 text-emerald-600"
                />
                <WorkItem
                  icon={Store}
                  title="Đối tác nhà hàng"
                  value={`${stats.pendingRestaurants} chờ duyệt`}
                  to="/admin/restaurants"
                  color="bg-orange-50 text-orange-600"
                />
              </div>
            </Panel>
          </div>
        </>
      )}
    </AdminLayout>
  );
}

function WorkItem({
  icon: Icon,
  title,
  value,
  to,
  color,
}: {
  icon: LucideIcon;
  title: string;
  value: string;
  to: string;
  color: string;
}) {
  return (
    <Link
      to={to}
      className="flex items-center gap-3.5 rounded-xl border border-slate-200/80 bg-white p-4 transition-all duration-200 hover:-translate-y-0.5 hover:border-orange-300 hover:shadow-sm"
    >
      <span className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-xl ${color}`}>
        <Icon size={19} />
      </span>
      <span className="min-w-0">
        <span className="block truncate text-sm font-bold text-slate-900">{title}</span>
        <span className="mt-0.5 block text-xs text-slate-500">{value}</span>
      </span>
    </Link>
  );
}

function QueueRow({
  icon: Icon,
  label,
  count,
  highlight,
  to,
}: {
  icon: LucideIcon;
  label: string;
  count: number;
  highlight: boolean;
  to: string;
}) {
  return (
    <Link
      to={to}
      className="flex items-center justify-between gap-4 px-5 py-4 transition-colors hover:bg-slate-50"
    >
      <span className="flex items-center gap-3 text-sm font-semibold text-slate-800">
        <span
          className={`flex h-9 w-9 items-center justify-center rounded-xl ${
            highlight ? 'bg-amber-50 text-amber-600' : 'bg-slate-100 text-slate-500'
          }`}
        >
          <Icon size={17} />
        </span>
        {label}
      </span>
      <span
        className={`rounded-full px-3 py-1 text-xs font-bold tabular-nums ${
          highlight ? 'bg-amber-100 text-amber-800' : 'bg-slate-100 text-slate-600'
        }`}
      >
        {count}
      </span>
    </Link>
  );
}
