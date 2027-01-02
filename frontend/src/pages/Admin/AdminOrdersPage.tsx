import { useCallback, useEffect, useState } from 'react';
import { RefreshCw, Search, ShoppingBag } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import {
  EmptyState,
  LoadingState,
  PageHeader,
  PaginationBar,
  Panel,
} from '@/components/admin/AdminUI';
import Input from '@/components/ui/Input';
import { AdminOrder, adminService, PagedResult } from '@/services/admin.service';
import { useRealtimeRefresh } from '@/services/realtimeSync';
import { appToast, getApiErrorMessage } from '@/utils/toast';

const money = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

const STATUS_FILTERS = [
  { value: '', label: 'Tất cả' },
  { value: 'Pending', label: 'Chờ xác nhận' },
  { value: 'WaitingCustomerDecision', label: 'Chờ khách' },
  { value: 'Confirmed', label: 'Đã xác nhận' },
  { value: 'Preparing', label: 'Đang chuẩn bị' },
  { value: 'ReadyForPickup', label: 'Chờ lấy hàng' },
  { value: 'Shipping', label: 'Đang giao' },
  { value: 'Completed', label: 'Hoàn tất' },
  { value: 'Cancelled', label: 'Đã hủy' },
];

export default function AdminOrdersPage() {
  const [result, setResult] = useState<PagedResult<AdminOrder> | null>(null);
  const [code, setCode] = useState('');
  const [status, setStatus] = useState('');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  const fetchOrders = useCallback(
    async (notifyOnError = false, silent = false) => {
      if (!silent) setLoading(true);
      if (!silent) setError('');
      try {
        const data = await adminService.getOrders({
          searchCode: code.trim() || undefined,
          status: status || undefined,
          page,
          pageSize: 10,
        });
        setResult(data);
        setError('');
      } catch (err) {
        if (!silent) {
          const message = getApiErrorMessage(err, 'Không thể tải danh sách đơn hàng.');
          setError(message);
          if (notifyOnError) appToast.error(message);
        }
      } finally {
        if (!silent) setLoading(false);
      }
    },
    [code, status, page]
  );

  useEffect(() => {
    void fetchOrders(false, false);
  }, [fetchOrders]);

  useRealtimeRefresh(['orders', 'admin'], () => {
    void fetchOrders(false, true);
  });

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Quản lý vận hành"
        title="Đơn hàng toàn hệ thống"
        description="Tìm kiếm theo mã đơn và theo dõi tiến độ xử lý của tất cả đơn hàng."
        action={
          <button
            type="button"
            onClick={() => void fetchOrders(true)}
            disabled={loading}
            className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-orange-300 hover:text-orange-700 disabled:opacity-50"
          >
            <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
            Tải lại
          </button>
        }
      />

      {error && (
        <div role="alert" className="mb-4 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </div>
      )}

      <Panel>
        {/* Filter Toolbar */}
        <div className="space-y-3 border-b border-slate-100 bg-slate-50/50 p-4">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <Input
              value={code}
              onChange={(e) => {
                setCode(e.target.value);
                setPage(1);
              }}
              placeholder="Tìm theo mã đơn hàng..."
              leftIcon={<Search size={16} />}
              size="sm"
              containerClassName="w-full sm:w-72"
              fullWidth
            />
            <span className="text-xs font-semibold text-slate-500">
              {result?.meta?.totalCount ?? 0} đơn hàng
            </span>
          </div>

          <div className="flex flex-wrap gap-1.5">
            {STATUS_FILTERS.map((item) => {
              const active = status === item.value;
              return (
                <button
                  key={item.value || 'all'}
                  type="button"
                  onClick={() => {
                    setStatus(item.value);
                    setPage(1);
                  }}
                  className={`rounded-full border px-3 py-1 text-xs font-semibold transition ${
                    active
                      ? 'border-orange-500 bg-orange-500 text-white shadow-xs'
                      : 'border-slate-200 bg-white text-slate-600 hover:border-orange-300 hover:text-orange-700'
                  }`}
                >
                  {item.label}
                </button>
              );
            })}
          </div>
        </div>

        {/* Table */}
        {loading ? (
          <LoadingState message="Đang tải danh sách đơn hàng..." />
        ) : !result?.data?.length ? (
          <EmptyState
            icon={ShoppingBag}
            title="Không tìm thấy đơn hàng nào"
            description="Thử thay đổi bộ lọc trạng thái hoặc từ khóa mã đơn hàng."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[720px] text-left text-sm">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/60 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                  <th className="px-5 py-3.5">Mã đơn</th>
                  <th className="px-5 py-3.5">Khách hàng</th>
                  <th className="px-5 py-3.5">Tổng tiền</th>
                  <th className="px-5 py-3.5">Trạng thái</th>
                  <th className="px-5 py-3.5">Thời gian đặt</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {result.data.map((order) => (
                  <tr key={order.id} className="transition-colors hover:bg-orange-50/30">
                    <td className="px-5 py-3.5 font-mono text-xs font-bold text-orange-600">
                      #{order.orderCode}
                    </td>
                    <td className="px-5 py-3.5 font-semibold text-slate-900">{order.customerName}</td>
                    <td className="px-5 py-3.5 font-bold tabular-nums text-slate-800">
                      {money.format(order.totalAmount)}
                    </td>
                    <td className="px-5 py-3.5">
                      <OrderStatusBadge status={String(order.status)} />
                    </td>
                    <td className="px-5 py-3.5 text-xs text-slate-500">
                      {new Date(order.createdAt).toLocaleString('vi-VN')}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <PaginationBar
          page={page}
          totalPages={result?.meta?.totalPages || 1}
          totalCount={result?.meta?.totalCount}
          itemLabel="đơn hàng"
          onPageChange={setPage}
        />
      </Panel>
    </AdminLayout>
  );
}

function OrderStatusBadge({ status }: { status: string }) {
  const configs: Record<string, { label: string; className: string }> = {
    '1': { label: 'Chờ xác nhận', className: 'bg-amber-50 text-amber-700 ring-1 ring-amber-200/70' },
    Pending: { label: 'Chờ xác nhận', className: 'bg-amber-50 text-amber-700 ring-1 ring-amber-200/70' },
    '2': { label: 'Chờ khách phản hồi', className: 'bg-violet-50 text-violet-700 ring-1 ring-violet-200/70' },
    WaitingCustomerDecision: { label: 'Chờ khách phản hồi', className: 'bg-violet-50 text-violet-700 ring-1 ring-violet-200/70' },
    '3': { label: 'Đã xác nhận', className: 'bg-sky-50 text-sky-700 ring-1 ring-sky-200/70' },
    Confirmed: { label: 'Đã xác nhận', className: 'bg-sky-50 text-sky-700 ring-1 ring-sky-200/70' },
    '4': { label: 'Đang chuẩn bị', className: 'bg-blue-50 text-blue-700 ring-1 ring-blue-200/70' },
    Preparing: { label: 'Đang chuẩn bị', className: 'bg-blue-50 text-blue-700 ring-1 ring-blue-200/70' },
    '5': { label: 'Chờ lấy hàng', className: 'bg-indigo-50 text-indigo-700 ring-1 ring-indigo-200/70' },
    ReadyForPickup: { label: 'Chờ lấy hàng', className: 'bg-indigo-50 text-indigo-700 ring-1 ring-indigo-200/70' },
    '6': { label: 'Đang giao', className: 'bg-orange-50 text-orange-700 ring-1 ring-orange-200/70' },
    Shipping: { label: 'Đang giao', className: 'bg-orange-50 text-orange-700 ring-1 ring-orange-200/70' },
    Delivering: { label: 'Đang giao', className: 'bg-orange-50 text-orange-700 ring-1 ring-orange-200/70' },
    '7': { label: 'Hoàn tất', className: 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200/70' },
    Completed: { label: 'Hoàn tất', className: 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200/70' },
    '8': { label: 'Đã hủy', className: 'bg-red-50 text-red-700 ring-1 ring-red-200/70' },
    Cancelled: { label: 'Đã hủy', className: 'bg-red-50 text-red-700 ring-1 ring-red-200/70' },
  };

  const config = configs[status] || {
    label: status,
    className: 'bg-slate-100 text-slate-700',
  };

  return (
    <span className={`inline-flex items-center rounded-full px-2.5 py-1 text-xs font-semibold ${config.className}`}>
      {config.label}
    </span>
  );
}
