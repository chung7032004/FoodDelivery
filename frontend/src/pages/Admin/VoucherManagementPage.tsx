import { FormEvent, useCallback, useEffect, useState } from 'react';
import {
  CheckCircle2,
  Clock3,
  PauseCircle,
  Pencil,
  Percent,
  PlayCircle,
  Plus,
  RefreshCw,
  Search,
  Sparkles,
  Store,
  Ticket,
  Trash2,
  Truck,
  Wand2,
} from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import { RestaurantLayout } from '@/pages/Restaurant/RestaurantLayout';
import { AdminModal } from '@/components/admin/AdminModal';
import { ConfirmationModal } from '@/components/modals/ConfirmationModal';
import {
  EmptyState,
  LoadingState,
  PageHeader,
  PaginationBar,
  Panel,
  StatCard,
} from '@/components/admin/AdminUI';
import Input from '@/components/ui/Input';
import {
  voucherService,
  type VoucherDiscountType,
  type VoucherItem,
  type VoucherScope,
} from '@/services/voucher.service';
import type { PagedResponse } from '@/types';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { appToast, getApiErrorMessage } from '@/utils/toast';
import { useAuth } from '@/contexts/AuthContext';

function formatVnd(value: number) {
  return `${value.toLocaleString('vi-VN')}đ`;
}

function toLocalDateTimeInput(iso?: string) {
  const date = iso ? new Date(iso) : new Date();
  const offset = date.getTimezoneOffset();
  const local = new Date(date.getTime() - offset * 60_000);
  return local.toISOString().slice(0, 16);
}

function defaultEndDateTimeInput() {
  const date = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000);
  return toLocalDateTimeInput(date.toISOString());
}

function generateRandomCode(prefix: string) {
  const chars = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  let suffix = '';
  for (let i = 0; i < 6; i++) {
    suffix += chars[Math.floor(Math.random() * chars.length)];
  }
  return `${prefix}${suffix}`;
}

interface VoucherFormState {
  code: string;
  title: string;
  description: string;
  discountType: VoucherDiscountType;
  discountValue: string;
  maxDiscountAmount: string;
  minOrderAmount: string;
  firstOrderOnly: boolean;
  startAt: string;
  endAt: string;
  usageLimit: string;
  usageLimitPerUser: string;
  isActive: boolean;
}

function createEmptyForm(): VoucherFormState {
  return {
    code: '',
    title: '',
    description: '',
    discountType: 1,
    discountValue: '20000',
    maxDiscountAmount: '',
    minOrderAmount: '50000',
    firstOrderOnly: false,
    startAt: toLocalDateTimeInput(),
    endAt: defaultEndDateTimeInput(),
    usageLimit: '100',
    usageLimitPerUser: '1',
    isActive: true,
  };
}

const STATUS_BADGE: Record<string, { label: string; className: string }> = {
  Active: { label: 'Đang chạy', className: 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200/70' },
  Upcoming: { label: 'Sắp diễn ra', className: 'bg-sky-50 text-sky-700 ring-1 ring-sky-200/70' },
  Paused: { label: 'Tạm dừng', className: 'bg-slate-100 text-slate-600 ring-1 ring-slate-200/80' },
  Depleted: { label: 'Hết lượt', className: 'bg-amber-50 text-amber-800 ring-1 ring-amber-200/70' },
  Expired: { label: 'Hết hạn', className: 'bg-red-50 text-red-700 ring-1 ring-red-200/70' },
};

export default function VoucherManagementPage({
  workspace = 'admin',
}: {
  workspace?: 'admin' | 'restaurant';
}) {
  const isRestaurant = workspace === 'restaurant';
  const { user } = useAuth();
  const canManage = !isRestaurant || Boolean(user?.roles?.includes('RestaurantOwner'));

  const [result, setResult] = useState<PagedResponse<VoucherItem> | null>(null);
  const [search, setSearch] = useState('');
  const [scopeFilter, setScopeFilter] = useState<VoucherScope | ''>('');
  const [typeFilter, setTypeFilter] = useState<VoucherDiscountType | ''>('');
  const [activeFilter, setActiveFilter] = useState<'all' | 'active' | 'paused'>('all');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<VoucherItem | null>(null);
  const [deleting, setDeleting] = useState<VoucherItem | null>(null);
  const [form, setForm] = useState<VoucherFormState>(createEmptyForm);

  const loadVouchers = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const isActive =
        activeFilter === 'all' ? undefined : activeFilter === 'active';
      const discountType = typeFilter === '' ? undefined : typeFilter;

      const response = isRestaurant
        ? await voucherService.getRestaurantVouchers({
            search: search.trim() || undefined,
            discountType,
            isActive,
            page,
            pageSize: 10,
          })
        : await voucherService.getAdminVouchers({
            search: search.trim() || undefined,
            scope: scopeFilter === '' ? undefined : scopeFilter,
            discountType,
            isActive,
            page,
            pageSize: 10,
          });

      if (!response.isSuccess || !response.data) {
        throw new Error(response.message ?? 'Không thể tải danh sách khuyến mãi.');
      }
      setResult(response.data);
    } catch (err) {
      setError(getApiErrorMessage(err, 'Không thể tải danh sách khuyến mãi.'));
    } finally {
      setLoading(false);
    }
  }, [activeFilter, isRestaurant, page, scopeFilter, search, typeFilter]);

  useEffect(() => {
    void loadVouchers();
  }, [loadVouchers]);

  useRealtimeRefresh(['catalog', 'admin'], () => {
    void loadVouchers();
  });

  const items = result?.data ?? [];
  const activeCount = items.filter((v) => v.status === 'Active').length;
  const totalUses = items.reduce((sum, v) => sum + v.usedCount, 0);
  const inactiveOrExpired = items.filter((v) =>
    ['Paused', 'Expired', 'Depleted'].includes(v.status)
  ).length;

  function openCreateModal() {
    setEditing(null);
    setForm(createEmptyForm());
    setModalOpen(true);
  }

  function openEditModal(voucher: VoucherItem) {
    setEditing(voucher);
    setForm({
      code: voucher.code,
      title: voucher.title,
      description: voucher.description ?? '',
      discountType: voucher.discountType,
      discountValue: String(voucher.discountValue),
      maxDiscountAmount: voucher.maxDiscountAmount != null ? String(voucher.maxDiscountAmount) : '',
      minOrderAmount: String(voucher.minOrderAmount),
      firstOrderOnly: voucher.firstOrderOnly,
      startAt: toLocalDateTimeInput(voucher.startAt),
      endAt: toLocalDateTimeInput(voucher.endAt),
      usageLimit: voucher.usageLimit != null ? String(voucher.usageLimit) : '',
      usageLimitPerUser: String(voucher.usageLimitPerUser),
      isActive: voucher.isActive,
    });
    setModalOpen(true);
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const discountValue = Number(form.discountValue);
    const minOrderAmount = Number(form.minOrderAmount || 0);
    const maxDiscountAmount = form.maxDiscountAmount.trim() ? Number(form.maxDiscountAmount) : null;
    const usageLimit = form.usageLimit.trim() ? Number(form.usageLimit) : null;
    const usageLimitPerUser = Math.max(1, Number(form.usageLimitPerUser || 1));

    if (!editing && form.code.trim().length < 3) {
      appToast.warning('Mã khuyến mãi cần ít nhất 3 ký tự.');
      return;
    }
    if (form.title.trim().length < 3) {
      appToast.warning('Tiêu đề khuyến mãi cần ít nhất 3 ký tự.');
      return;
    }
    if (!Number.isFinite(discountValue) || (form.discountType !== 2 && discountValue <= 0)) {
      appToast.warning('Giá trị giảm không hợp lệ.');
      return;
    }
    if (new Date(form.endAt) <= new Date(form.startAt)) {
      appToast.warning('Thời gian kết thúc phải sau thời gian bắt đầu.');
      return;
    }

    setSubmitting(true);
    try {
      const basePayload = {
        title: form.title.trim(),
        description: form.description.trim() || undefined,
        discountType: form.discountType,
        discountValue,
        maxDiscountAmount,
        minOrderAmount,
        firstOrderOnly: !isRestaurant && form.firstOrderOnly,
        startAt: new Date(form.startAt).toISOString(),
        endAt: new Date(form.endAt).toISOString(),
        usageLimit,
        usageLimitPerUser,
        isActive: form.isActive,
      };

      const res = editing
        ? isRestaurant
          ? await voucherService.updateRestaurantVoucher(editing.id, basePayload)
          : await voucherService.updateAdminVoucher(editing.id, basePayload)
        : isRestaurant
          ? await voucherService.createRestaurantVoucher({
              ...basePayload,
              code: form.code.trim().toUpperCase(),
            })
          : await voucherService.createAdminVoucher({
              ...basePayload,
              code: form.code.trim().toUpperCase(),
            });

      if (!res.isSuccess) {
        throw new Error(res.message ?? 'Không thể lưu mã khuyến mãi.');
      }

      appToast.success(
        editing
          ? `Đã cập nhật mã ${editing.code}.`
          : `Đã tạo mã khuyến mãi ${form.code.trim().toUpperCase()}.`
      );
      setModalOpen(false);
      invalidateTopics(['catalog', 'admin']);
      await loadVouchers();
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể lưu mã khuyến mãi.'));
    } finally {
      setSubmitting(false);
    }
  }

  async function handleToggle(voucher: VoucherItem) {
    try {
      const res = isRestaurant
        ? await voucherService.toggleRestaurantVoucher(voucher.id)
        : await voucherService.toggleAdminVoucher(voucher.id);
      if (!res.isSuccess) throw new Error(res.message ?? 'Không thể đổi trạng thái.');
      appToast.info(
        voucher.isActive
          ? `Đã tạm dừng mã ${voucher.code}.`
          : `Đã kích hoạt lại mã ${voucher.code}.`
      );
      invalidateTopics(['catalog', 'admin']);
      await loadVouchers();
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể cập nhật trạng thái mã.'));
    }
  }

  async function handleDelete(voucher: VoucherItem) {
    setSubmitting(true);
    try {
      const res = isRestaurant
        ? await voucherService.deleteRestaurantVoucher(voucher.id)
        : await voucherService.deleteAdminVoucher(voucher.id);
      if (!res.isSuccess) throw new Error(res.message ?? 'Không thể xóa mã.');
      setDeleting(null);
      appToast.success(`Đã xóa mã khuyến mãi ${voucher.code}.`);
      invalidateTopics(['catalog', 'admin']);
      await loadVouchers();
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể xóa mã khuyến mãi.'));
    } finally {
      setSubmitting(false);
    }
  }

  const Layout = isRestaurant ? RestaurantLayout : AdminLayout;

  return (
    <Layout>
      <PageHeader
        eyebrow={isRestaurant ? 'Khuyến mãi nhà hàng' : 'Chiến dịch & Ưu đãi'}
        accent={isRestaurant ? 'sky' : 'orange'}
        title={isRestaurant ? 'Mã khuyến mãi của quán' : 'Quản lý Khuyến mãi'}
        description={
          isRestaurant
            ? 'Tạo mã giảm giá theo % hoặc VNĐ dành riêng cho khách đặt món tại nhà hàng của bạn.'
            : 'Phát hành mã ưu đãi toàn sàn (giảm giá, freeship, đơn đầu tiên) và giám sát mã từ các nhà hàng.'
        }
        action={
          <>
            <button
              type="button"
              onClick={() => void loadVouchers()}
              disabled={loading}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:bg-slate-50 disabled:opacity-50"
            >
              <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
              Tải lại
            </button>
            {canManage && (
              <button
                type="button"
                onClick={openCreateModal}
                className={`inline-flex items-center gap-2 rounded-xl px-4 py-2.5 text-xs font-bold text-white shadow-sm transition ${
                  isRestaurant
                    ? 'bg-sky-600 shadow-sky-600/20 hover:bg-sky-700'
                    : 'bg-orange-500 shadow-orange-500/20 hover:bg-orange-600'
                }`}
              >
                <Plus size={16} />
                Tạo mã khuyến mãi
              </button>
            )}
          </>
        }
      />

      {/* KPI Row */}
      <div className="mb-6 grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Tổng mã khuyến mãi"
          value={result?.meta.totalCount ?? 0}
          detail="Tất cả chiến dịch đã tạo"
          icon={Ticket}
          tone={isRestaurant ? 'blue' : 'orange'}
        />
        <StatCard
          label="Đang chạy (trang này)"
          value={activeCount}
          detail="Đang mở cho khách áp dụng"
          icon={CheckCircle2}
          tone="green"
        />
        <StatCard
          label="Lượt đã sử dụng"
          value={totalUses}
          detail="Tổng lượt áp mã trên trang"
          icon={Sparkles}
          tone="purple"
        />
        <StatCard
          label="Tạm dừng / Hết hạn"
          value={inactiveOrExpired}
          detail="Cần gia hạn hoặc tắt bớt"
          icon={Clock3}
          tone="amber"
        />
      </div>

      {error && (
        <div role="alert" className="mb-4 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </div>
      )}

      <Panel>
        {/* Filter bar */}
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 bg-slate-50/50 p-4">
          <div className="flex flex-wrap items-center gap-2.5">
            <Input
              value={search}
              onChange={(e) => {
                setSearch(e.target.value);
                setPage(1);
              }}
              placeholder="Tìm mã code, tiêu đề..."
              leftIcon={<Search size={15} />}
              size="sm"
              containerClassName="w-full sm:w-64"
              fullWidth
            />

            {!isRestaurant && (
              <select
                value={scopeFilter}
                onChange={(e) => {
                  setScopeFilter(e.target.value === '' ? '' : (Number(e.target.value) as VoucherScope));
                  setPage(1);
                }}
                className="rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-semibold text-slate-700 outline-none focus:border-orange-500"
              >
                <option value="">Mọi phạm vi</option>
                <option value={0}>Toàn sàn (Admin)</option>
                <option value={1}>Nhà hàng</option>
              </select>
            )}

            <select
              value={typeFilter}
              onChange={(e) => {
                setTypeFilter(
                  e.target.value === '' ? '' : (Number(e.target.value) as VoucherDiscountType)
                );
                setPage(1);
              }}
              className="rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs font-semibold text-slate-700 outline-none focus:border-orange-500"
            >
              <option value="">Mọi loại giảm</option>
              <option value={1}>Giảm tiền cố định</option>
              <option value={0}>Giảm theo %</option>
              {!isRestaurant && <option value={2}>Miễn phí ship</option>}
            </select>

            <div className="flex gap-1">
              {([
                { key: 'all', label: 'Tất cả' },
                { key: 'active', label: 'Đang bật' },
                { key: 'paused', label: 'Đã tắt' },
              ] as const).map((tab) => (
                <button
                  key={tab.key}
                  type="button"
                  onClick={() => {
                    setActiveFilter(tab.key);
                    setPage(1);
                  }}
                  className={`rounded-full border px-3 py-1.5 text-xs font-semibold transition ${
                    activeFilter === tab.key
                      ? isRestaurant
                        ? 'border-sky-600 bg-sky-600 text-white'
                        : 'border-orange-500 bg-orange-500 text-white'
                      : 'border-slate-200 bg-white text-slate-600 hover:bg-slate-50'
                  }`}
                >
                  {tab.label}
                </button>
              ))}
            </div>
          </div>
        </div>

        {/* Table */}
        {loading ? (
          <LoadingState message="Đang tải danh sách mã khuyến mãi..." />
        ) : items.length === 0 ? (
          <EmptyState
            icon={Ticket}
            title="Chưa có mã khuyến mãi nào"
            description="Tạo mã giảm giá đầu tiên để thu hút khách hàng đặt món ngay hôm nay."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[980px] text-left text-sm">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/60 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                  <th className="px-5 py-3.5">Mã & Chương trình</th>
                  <th className="px-5 py-3.5">Mức ưu đãi</th>
                  <th className="px-5 py-3.5">Điều kiện</th>
                  <th className="px-5 py-3.5">Lượt dùng</th>
                  <th className="px-5 py-3.5">Thời gian</th>
                  <th className="px-5 py-3.5">Trạng thái</th>
                  {canManage && <th className="px-5 py-3.5 text-right">Thao tác</th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {items.map((voucher) => {
                  const badge = STATUS_BADGE[voucher.status] ?? STATUS_BADGE.Paused;
                  const usagePct =
                    voucher.usageLimit && voucher.usageLimit > 0
                      ? Math.min(100, Math.round((voucher.usedCount / voucher.usageLimit) * 100))
                      : null;

                  return (
                    <tr key={voucher.id} className="transition-colors hover:bg-slate-50/70">
                      <td className="px-5 py-4">
                        <div className="flex items-center gap-2">
                          <span className="rounded-lg bg-slate-900 px-2.5 py-1 font-mono text-xs font-bold text-white">
                            {voucher.code}
                          </span>
                          <span
                            className={`rounded-full px-2 py-0.5 text-[10px] font-bold uppercase ${
                              voucher.scope === 0
                                ? 'bg-orange-50 text-orange-700'
                                : 'bg-sky-50 text-sky-700'
                            }`}
                          >
                            {voucher.scope === 0 ? 'Toàn sàn' : 'Quán'}
                          </span>
                        </div>
                        <p className="mt-1.5 font-semibold text-slate-900">{voucher.title}</p>
                        {voucher.restaurantName && !isRestaurant && (
                          <p className="mt-0.5 flex items-center gap-1 text-xs text-slate-500">
                            <Store size={11} />
                            {voucher.restaurantName}
                          </p>
                        )}
                      </td>

                      <td className="px-5 py-4">
                        <span className="inline-flex items-center gap-1 font-bold text-slate-900">
                          {voucher.discountType === 2 ? (
                            <Truck size={14} className="text-emerald-600" />
                          ) : voucher.discountType === 0 ? (
                            <Percent size={14} className="text-orange-600" />
                          ) : (
                            <Ticket size={14} className="text-orange-600" />
                          )}
                          {voucher.discountType === 0
                            ? `Giảm ${voucher.discountValue}%`
                            : voucher.discountType === 2
                              ? voucher.discountValue > 0
                                ? `Freeship ${formatVnd(voucher.discountValue)}`
                                : 'Freeship 100%'
                              : `Giảm ${formatVnd(voucher.discountValue)}`}
                        </span>
                        {voucher.maxDiscountAmount != null && (
                          <p className="mt-0.5 text-xs text-slate-500">
                            Tối đa {formatVnd(voucher.maxDiscountAmount)}
                          </p>
                        )}
                      </td>

                      <td className="px-5 py-4 text-xs text-slate-600">
                        <p>
                          Đơn tối thiểu:{' '}
                          <strong className="text-slate-800">
                            {voucher.minOrderAmount > 0 ? formatVnd(voucher.minOrderAmount) : '0đ'}
                          </strong>
                        </p>
                        <p className="mt-0.5 text-slate-500">
                          {voucher.usageLimitPerUser} lượt / khách
                          {voucher.firstOrderOnly ? ' · Đơn đầu tiên' : ''}
                        </p>
                      </td>

                      <td className="px-5 py-4">
                        <p className="text-xs font-bold tabular-nums text-slate-800">
                          {voucher.usedCount} / {voucher.usageLimit ?? '∞'}
                        </p>
                        {usagePct !== null && (
                          <div className="mt-1.5 h-1.5 w-24 overflow-hidden rounded-full bg-slate-100">
                            <div
                              className={`h-full rounded-full ${
                                usagePct >= 90 ? 'bg-amber-500' : 'bg-emerald-500'
                              }`}
                              style={{ width: `${usagePct}%` }}
                            />
                          </div>
                        )}
                      </td>

                      <td className="px-5 py-4 text-xs text-slate-500">
                        <p>{new Date(voucher.startAt).toLocaleDateString('vi-VN')}</p>
                        <p className="mt-0.5">→ {new Date(voucher.endAt).toLocaleDateString('vi-VN')}</p>
                      </td>

                      <td className="px-5 py-4">
                        <span
                          className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold ${badge.className}`}
                        >
                          {badge.label}
                        </span>
                      </td>

                      {canManage && (
                        <td className="px-5 py-4 text-right">
                          <div className="inline-flex items-center gap-1.5">
                            <button
                              type="button"
                              onClick={() => void handleToggle(voucher)}
                              title={voucher.isActive ? 'Tạm dừng mã' : 'Kích hoạt mã'}
                              className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-amber-300 hover:bg-amber-50 hover:text-amber-700"
                            >
                              {voucher.isActive ? <PauseCircle size={15} /> : <PlayCircle size={15} />}
                            </button>
                            <button
                              type="button"
                              onClick={() => openEditModal(voucher)}
                              title="Chỉnh sửa"
                              className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-orange-300 hover:bg-orange-50 hover:text-orange-600"
                            >
                              <Pencil size={15} />
                            </button>
                            <button
                              type="button"
                              disabled={voucher.usedCount > 0}
                              onClick={() => setDeleting(voucher)}
                              title={
                                voucher.usedCount > 0
                                  ? 'Không thể xóa mã đã có lượt dùng'
                                  : 'Xóa mã'
                              }
                              className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-red-200 hover:bg-red-50 hover:text-red-600 disabled:cursor-not-allowed disabled:opacity-35"
                            >
                              <Trash2 size={15} />
                            </button>
                          </div>
                        </td>
                      )}
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        <PaginationBar
          page={page}
          totalPages={result?.meta.totalPages ?? 1}
          totalCount={result?.meta.totalCount}
          itemLabel="mã khuyến mãi"
          onPageChange={setPage}
        />
      </Panel>

      {/* Modal Tạo / Sửa */}
      <AdminModal
        open={modalOpen}
        onClose={() => !submitting && setModalOpen(false)}
        title={editing ? `Chỉnh sửa mã ${editing.code}` : 'Tạo mã khuyến mãi mới'}
        description={
          isRestaurant
            ? 'Mã chỉ áp dụng cho khách đặt món tại nhà hàng của bạn.'
            : 'Mã toàn sàn áp dụng trên tất cả nhà hàng đã duyệt.'
        }
        size="lg"
      >
        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                Mã code <span className="text-red-500">*</span>
              </label>
              <div className="flex gap-2">
                <input
                  required
                  disabled={Boolean(editing)}
                  value={form.code}
                  onChange={(e) =>
                    setForm((prev) => ({
                      ...prev,
                      code: e.target.value.toUpperCase().replace(/[^A-Z0-9_-]/g, ''),
                    }))
                  }
                  placeholder="VD: WELCOME30"
                  maxLength={50}
                  className="h-10 flex-1 rounded-xl border border-slate-200 bg-white px-3 font-mono text-sm uppercase outline-none focus:border-orange-500 disabled:bg-slate-100 disabled:text-slate-500"
                />
                {!editing && (
                  <button
                    type="button"
                    onClick={() =>
                      setForm((prev) => ({
                        ...prev,
                        code: generateRandomCode(isRestaurant ? 'QUAN' : 'EAT'),
                      }))
                    }
                    title="Tạo mã ngẫu nhiên"
                    className="inline-flex h-10 items-center gap-1 rounded-xl border border-slate-200 px-3 text-xs font-semibold text-slate-700 hover:bg-slate-50"
                  >
                    <Wand2 size={14} />
                    Tự tạo
                  </button>
                )}
              </div>
            </div>

            <Input
              label="Tiêu đề hiển thị"
              required
              value={form.title}
              onChange={(e) => setForm((prev) => ({ ...prev, title: e.target.value }))}
              placeholder="VD: Giảm 20k cho đơn từ 100k"
              fullWidth
            />
          </div>

          <div>
            <label className="mb-1.5 block text-xs font-semibold text-slate-700">
              Mô tả ngắn (không bắt buộc)
            </label>
            <textarea
              rows={2}
              maxLength={500}
              value={form.description}
              onChange={(e) => setForm((prev) => ({ ...prev, description: e.target.value }))}
              placeholder="Điều kiện chi tiết hoặc thông điệp ưu đãi..."
              className="w-full rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm outline-none focus:border-orange-500"
            />
          </div>

          {/* Discount Type & Value */}
          <div className="grid gap-4 sm:grid-cols-3">
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                Loại khuyến mãi
              </label>
              <select
                value={form.discountType}
                onChange={(e) =>
                  setForm((prev) => ({
                    ...prev,
                    discountType: Number(e.target.value) as VoucherDiscountType,
                  }))
                }
                className="h-10 w-full rounded-xl border border-slate-200 bg-white px-3 text-sm outline-none focus:border-orange-500"
              >
                <option value={1}>Giảm tiền cố định (VNĐ)</option>
                <option value={0}>Giảm theo phần trăm (%)</option>
                {!isRestaurant && <option value={2}>Miễn phí vận chuyển</option>}
              </select>
            </div>

            <Input
              label={
                form.discountType === 0
                  ? 'Phần trăm giảm (%)'
                  : form.discountType === 2
                    ? 'Hỗ trợ phí ship (0 = 100%)'
                    : 'Số tiền giảm (VNĐ)'
              }
              type="number"
              required
              min={form.discountType === 2 ? 0 : 1}
              max={form.discountType === 0 ? 100 : undefined}
              value={form.discountValue}
              onChange={(e) => setForm((prev) => ({ ...prev, discountValue: e.target.value }))}
              fullWidth
            />

            <Input
              label="Giảm tối đa (VNĐ, tùy chọn)"
              type="number"
              min={1000}
              value={form.maxDiscountAmount}
              onChange={(e) => setForm((prev) => ({ ...prev, maxDiscountAmount: e.target.value }))}
              placeholder={form.discountType === 1 ? 'Không cần' : 'VD: 30000'}
              fullWidth
            />
          </div>

          {/* Min order & Limits */}
          <div className="grid gap-4 sm:grid-cols-3">
            <Input
              label="Đơn tối thiểu (VNĐ)"
              type="number"
              min={0}
              required
              value={form.minOrderAmount}
              onChange={(e) => setForm((prev) => ({ ...prev, minOrderAmount: e.target.value }))}
              fullWidth
            />
            <Input
              label="Tổng lượt dùng (trống = ∞)"
              type="number"
              min={1}
              value={form.usageLimit}
              onChange={(e) => setForm((prev) => ({ ...prev, usageLimit: e.target.value }))}
              placeholder="Không giới hạn"
              fullWidth
            />
            <Input
              label="Lượt tối đa / khách"
              type="number"
              min={1}
              required
              value={form.usageLimitPerUser}
              onChange={(e) => setForm((prev) => ({ ...prev, usageLimitPerUser: e.target.value }))}
              fullWidth
            />
          </div>

          {/* Date range */}
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                Bắt đầu áp dụng <span className="text-red-500">*</span>
              </label>
              <input
                type="datetime-local"
                required
                value={form.startAt}
                onChange={(e) => setForm((prev) => ({ ...prev, startAt: e.target.value }))}
                className="h-10 w-full rounded-xl border border-slate-200 bg-white px-3 text-sm outline-none focus:border-orange-500"
              />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                Kết thúc áp dụng <span className="text-red-500">*</span>
              </label>
              <input
                type="datetime-local"
                required
                value={form.endAt}
                onChange={(e) => setForm((prev) => ({ ...prev, endAt: e.target.value }))}
                className="h-10 w-full rounded-xl border border-slate-200 bg-white px-3 text-sm outline-none focus:border-orange-500"
              />
            </div>
          </div>

          {/* Switches */}
          <div className="flex flex-wrap gap-6 rounded-xl bg-slate-50 px-4 py-3 text-sm">
            <label className="flex cursor-pointer items-center gap-2 font-medium text-slate-700">
              <input
                type="checkbox"
                checked={form.isActive}
                onChange={(e) => setForm((prev) => ({ ...prev, isActive: e.target.checked }))}
                className="h-4 w-4 accent-orange-500"
              />
              Kích hoạt ngay
            </label>

            {!isRestaurant && (
              <label className="flex cursor-pointer items-center gap-2 font-medium text-slate-700">
                <input
                  type="checkbox"
                  checked={form.firstOrderOnly}
                  onChange={(e) =>
                    setForm((prev) => ({ ...prev, firstOrderOnly: e.target.checked }))
                  }
                  className="h-4 w-4 accent-orange-500"
                />
                Chỉ áp dụng cho đơn đầu tiên
              </label>
            )}
          </div>

          <div className="flex justify-end gap-2 pt-2">
            <button
              type="button"
              onClick={() => setModalOpen(false)}
              disabled={submitting}
              className="rounded-xl border border-slate-200 px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-slate-50"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submitting}
              className={`rounded-xl px-5 py-2 text-sm font-bold text-white shadow-sm disabled:opacity-50 ${
                isRestaurant
                  ? 'bg-sky-600 hover:bg-sky-700'
                  : 'bg-orange-500 hover:bg-orange-600'
              }`}
            >
              {submitting ? 'Đang lưu...' : editing ? 'Lưu thay đổi' : 'Tạo mã khuyến mãi'}
            </button>
          </div>
        </form>
      </AdminModal>

      <ConfirmationModal
        open={Boolean(deleting)}
        title="Xóa mã khuyến mãi?"
        description={
          deleting
            ? `Bạn có chắc muốn xóa vĩnh viễn mã ${deleting.code} ("${deleting.title}") không?`
            : ''
        }
        confirmLabel="Xóa mã"
        tone="danger"
        isLoading={submitting}
        onCancel={() => setDeleting(null)}
        onConfirm={() => {
          if (deleting) return handleDelete(deleting);
        }}
      />
    </Layout>
  );
}
