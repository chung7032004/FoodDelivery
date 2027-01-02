import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Check, Clock3, Eye, MapPin, Phone, RefreshCw, Store } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import { AdminModal } from '@/components/admin/AdminModal';
import {
  EmptyState,
  LoadingState,
  PageHeader,
  PaginationBar,
  Panel,
} from '@/components/admin/AdminUI';
import Button from '@/components/ui/Button';
import Input from '@/components/ui/Input';
import {
  restaurantService,
  type RestaurantApplication,
  type RestaurantApplicationStatus,
} from '@/services/restaurant.service';
import { emitRealtimeRefresh } from '@/services/realtimeSync';
import { appToast, getApiErrorMessage } from '@/utils/toast';

type StatusFilter = 'all' | RestaurantApplicationStatus;

const statusOptions: { value: StatusFilter; label: string }[] = [
  { value: 'all', label: 'Tất cả' },
  { value: 0, label: 'Chờ duyệt' },
  { value: 1, label: 'Đã duyệt' },
  { value: 2, label: 'Từ chối' },
];

function statusDetails(status: RestaurantApplicationStatus) {
  if (status === 1) return { label: 'Đã duyệt', style: 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200/70' };
  if (status === 2) return { label: 'Từ chối', style: 'bg-red-50 text-red-700 ring-1 ring-red-200/70' };
  return { label: 'Chờ duyệt', style: 'bg-amber-50 text-amber-700 ring-1 ring-amber-200/70' };
}

function formatDate(value: string) {
  return new Intl.DateTimeFormat('vi-VN', { dateStyle: 'medium' }).format(new Date(value));
}

function formatTime(value: string) {
  return value.slice(0, 5);
}

export default function AdminRestaurantsPage() {
  const queryClient = useQueryClient();
  const [statusFilter, setStatusFilter] = useState<StatusFilter>('all');
  const [page, setPage] = useState(1);
  const [selectedApplication, setSelectedApplication] = useState<RestaurantApplication | null>(null);
  const [rejectReason, setRejectReason] = useState('');
  const [isReviewing, setIsReviewing] = useState(false);
  const [error, setError] = useState('');

  const query = useQuery({
    queryKey: ['admin-restaurants', statusFilter, page],
    queryFn: () =>
      restaurantService.getAdminRestaurants(page, 10, statusFilter === 'all' ? undefined : statusFilter),
  });

  const result = query.data;
  const restaurants = result?.data ?? [];
  const pendingCount = restaurants.filter((restaurant) => restaurant.applicationStatus === 0).length;

  async function handleReview(application: RestaurantApplication, isApproved: boolean, reason?: string) {
    setIsReviewing(true);
    setError('');
    try {
      await restaurantService.reviewApplication(application.restaurantId, isApproved, reason);
      setSelectedApplication(null);
      setRejectReason('');
      await queryClient.invalidateQueries({ queryKey: ['admin-restaurants'] });
      emitRealtimeRefresh(['restaurant', 'roles', 'catalog', 'admin']);
      if (isApproved) {
        appToast.success(`Đã duyệt nhà hàng "${application.name}".`);
      } else {
        appToast.info(`Đã từ chối hồ sơ nhà hàng "${application.name}".`);
      }
    } catch (requestError) {
      const message = getApiErrorMessage(requestError, 'Không thể cập nhật hồ sơ nhà hàng.');
      setError(message);
      appToast.error(message);
    } finally {
      setIsReviewing(false);
    }
  }

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Xét duyệt đối tác"
        title="Quản lý Nhà hàng"
        description="Duyệt hồ sơ mở quán mới và theo dõi trạng thái hoạt động của các đối tác nhà hàng."
        action={
          <>
            <span className="inline-flex items-center gap-1.5 rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs font-bold text-amber-800">
              <Clock3 size={14} />
              {query.isLoading ? '...' : `${pendingCount} chờ duyệt trên trang`}
            </span>
            <button
              type="button"
              onClick={() => void query.refetch()}
              disabled={query.isFetching}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-orange-300 hover:text-orange-700 disabled:opacity-50"
            >
              <RefreshCw size={14} className={query.isFetching ? 'animate-spin' : ''} />
              Tải lại
            </button>
          </>
        }
      />

      {error && (
        <div role="alert" className="mb-4 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </div>
      )}

      <Panel>
        <div
          className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 bg-slate-50/50 p-4"
          role="group"
          aria-label="Lọc trạng thái nhà hàng"
        >
          <div className="flex flex-wrap gap-1.5">
            {statusOptions.map((option) => (
              <button
                key={String(option.value)}
                type="button"
                aria-pressed={statusFilter === option.value}
                onClick={() => {
                  setStatusFilter(option.value);
                  setPage(1);
                }}
                className={`rounded-full border px-3.5 py-1.5 text-xs font-semibold transition ${
                  statusFilter === option.value
                    ? 'border-orange-500 bg-orange-500 text-white shadow-xs'
                    : 'border-slate-200 bg-white text-slate-600 hover:border-orange-300 hover:text-orange-700'
                }`}
              >
                {option.label}
              </button>
            ))}
          </div>
          <span className="text-xs font-semibold text-slate-500">
            {result?.meta.totalCount ?? 0} nhà hàng
          </span>
        </div>

        {query.isLoading ? (
          <LoadingState message="Đang tải danh sách nhà hàng..." />
        ) : query.isError ? (
          <EmptyState
            icon={Store}
            title="Không tải được danh sách nhà hàng"
            description="Vui lòng thử tải lại sau giây lát."
          />
        ) : restaurants.length === 0 ? (
          <EmptyState
            icon={Store}
            title="Chưa có hồ sơ nhà hàng nào"
            description="Không có nhà hàng phù hợp với bộ lọc trạng thái hiện tại."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[1000px] text-left text-sm">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/60 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                  <th className="px-5 py-3.5">Nhà hàng</th>
                  <th className="px-5 py-3.5">Chủ nhà hàng</th>
                  <th className="px-5 py-3.5">Địa chỉ</th>
                  <th className="px-5 py-3.5">Giờ hoạt động</th>
                  <th className="px-5 py-3.5">Trạng thái</th>
                  <th className="px-5 py-3.5 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {restaurants.map((restaurant) => {
                  const badge = statusDetails(restaurant.applicationStatus);
                  return (
                    <tr key={restaurant.restaurantId} className="transition-colors hover:bg-orange-50/30">
                      <td className="px-5 py-4">
                        <p className="font-semibold text-slate-900">{restaurant.name}</p>
                        <p className="mt-1 flex items-center gap-1.5 text-xs text-slate-500">
                          <Phone size={12} />
                          {restaurant.phone}
                        </p>
                      </td>
                      <td className="px-5 py-4">
                        <p className="font-medium text-slate-800">{restaurant.ownerName}</p>
                        <p className="mt-0.5 text-xs text-slate-500">{restaurant.ownerEmail}</p>
                        <p className="mt-0.5 text-xs text-slate-400">{restaurant.ownerPhone}</p>
                      </td>
                      <td className="max-w-64 px-5 py-4 text-xs text-slate-600">
                        <span className="flex gap-1.5">
                          <MapPin size={14} className="mt-0.5 shrink-0 text-slate-400" />
                          <span className="line-clamp-2">{restaurant.address}</span>
                        </span>
                      </td>
                      <td className="px-5 py-4 text-xs font-medium text-slate-600">
                        {formatTime(restaurant.openTime)} – {formatTime(restaurant.closeTime)}
                      </td>
                      <td className="px-5 py-4">
                        <span className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold ${badge.style}`}>
                          {badge.label}
                        </span>
                        <p className="mt-1 text-[11px] text-slate-500">
                          {restaurant.isOpen ? 'Đang mở cửa' : 'Đang đóng cửa'}
                        </p>
                      </td>
                      <td className="px-5 py-4 text-right">
                        <button
                          type="button"
                          onClick={() => {
                            setSelectedApplication(restaurant);
                            setRejectReason('');
                          }}
                          className={`inline-flex items-center gap-1.5 rounded-xl px-3 py-1.5 text-xs font-bold transition ${
                            restaurant.applicationStatus === 0
                              ? 'bg-orange-500 text-white shadow-xs hover:bg-orange-600'
                              : 'border border-slate-200 bg-white text-slate-700 hover:bg-slate-50'
                          }`}
                        >
                          <Eye size={14} />
                          {restaurant.applicationStatus === 0 ? 'Xét duyệt' : 'Chi tiết'}
                        </button>
                      </td>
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
          itemLabel="nhà hàng"
          onPageChange={setPage}
        />
      </Panel>

      <AdminModal
        open={Boolean(selectedApplication)}
        onClose={() => {
          if (!isReviewing) setSelectedApplication(null);
        }}
        title={selectedApplication?.applicationStatus === 0 ? 'Xét duyệt nhà hàng' : 'Chi tiết nhà hàng'}
        description={selectedApplication?.ownerName}
        size="lg"
      >
        {selectedApplication && (
          <div className="space-y-5">
            <div className="grid gap-4 sm:grid-cols-2">
              <Detail label="Tên nhà hàng" value={selectedApplication.name} />
              <Detail label="Điện thoại nhà hàng" value={selectedApplication.phone} />
              <Detail
                label="Chủ sở hữu"
                value={`${selectedApplication.ownerName} · ${selectedApplication.ownerEmail}`}
              />
              <Detail label="Số điện thoại chủ" value={selectedApplication.ownerPhone} />
              <Detail label="Địa chỉ" value={selectedApplication.address} />
              <Detail
                label="Tọa độ"
                value={`${selectedApplication.latitude.toFixed(5)}, ${selectedApplication.longitude.toFixed(5)}`}
              />
              <Detail
                label="Giờ hoạt động"
                value={`${formatTime(selectedApplication.openTime)} – ${formatTime(selectedApplication.closeTime)}`}
              />
              <Detail label="Ngày đăng ký" value={formatDate(selectedApplication.createdAt)} />
            </div>
            {selectedApplication.rejectionReason && (
              <p className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-red-700">
                <strong>Lý do từ chối:</strong> {selectedApplication.rejectionReason}
              </p>
            )}
            {selectedApplication.applicationStatus === 0 && (
              <div className="border-t border-slate-200 pt-4">
                <Input
                  label="Lý do từ chối (bắt buộc nếu từ chối)"
                  maxLength={500}
                  value={rejectReason}
                  onChange={(event) => setRejectReason(event.target.value)}
                  placeholder="Nêu thông tin cần bổ sung..."
                  fullWidth
                />
                <div className="mt-4 flex flex-wrap justify-end gap-2">
                  <Button
                    type="button"
                    variant="danger"
                    isLoading={isReviewing}
                    disabled={rejectReason.trim().length < 5}
                    onClick={() => void handleReview(selectedApplication, false, rejectReason.trim())}
                  >
                    Từ chối
                  </Button>
                  <Button
                    type="button"
                    isLoading={isReviewing}
                    leftIcon={<Check size={16} />}
                    onClick={() => void handleReview(selectedApplication, true)}
                  >
                    Duyệt nhà hàng
                  </Button>
                </div>
              </div>
            )}
          </div>
        )}
      </AdminModal>
    </AdminLayout>
  );
}

function Detail({ label, value }: { label: string; value: string }) {
  return (
    <div className="min-w-0 rounded-xl border border-slate-100 bg-slate-50/70 p-3">
      <p className="text-[11px] font-semibold uppercase tracking-wider text-slate-400">{label}</p>
      <p className="mt-1 break-words text-sm font-semibold text-slate-800">{value}</p>
    </div>
  );
}
