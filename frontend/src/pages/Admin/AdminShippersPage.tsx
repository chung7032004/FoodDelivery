import { useCallback, useEffect, useState } from 'react';
import { Check, RefreshCw, Truck, X } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import { AdminModal } from '@/components/admin/AdminModal';
import { ConfirmationModal } from '@/components/modals/ConfirmationModal';
import {
  EmptyState,
  LoadingState,
  PageHeader,
  PaginationBar,
  Panel,
} from '@/components/admin/AdminUI';
import Button from '@/components/ui/Button';
import { adminService, PagedResult, ShipperApplication } from '@/services/admin.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { appToast, getApiErrorMessage } from '@/utils/toast';

export default function AdminShippersPage() {
  const [result, setResult] = useState<PagedResult<ShipperApplication> | null>(null);
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [processingId, setProcessingId] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [approvingShipper, setApprovingShipper] = useState<ShipperApplication | null>(null);
  const [rejectingShipper, setRejectingShipper] = useState<ShipperApplication | null>(null);
  const [rejectReason, setRejectReason] = useState('');

  const loadShippers = useCallback(async (currentPage: number, silent = false) => {
    if (!silent) setLoading(true);
    if (!silent) setError('');
    try {
      const data = await adminService.getPendingShippers(currentPage, 10);
      setResult(data);
      setError('');
    } catch (err) {
      if (!silent) setError(getApiErrorMessage(err, 'Không thể tải danh sách hồ sơ shipper.'));
    } finally {
      if (!silent) setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadShippers(page, false);
  }, [loadShippers, page]);

  useRealtimeRefresh(['shipper', 'roles', 'admin'], () => {
    void loadShippers(page, true);
  });

  async function handleReview(shipper: ShipperApplication, approved: boolean, reason?: string) {
    setProcessingId(shipper.shipperId);
    setError('');

    try {
      await adminService.reviewShipper(shipper.shipperId, approved, reason);
      if (approved) {
        setApprovingShipper(null);
        appToast.success(`Đã duyệt hồ sơ shipper ${shipper.fullName}.`);
      } else {
        setRejectingShipper(null);
        setRejectReason('');
        appToast.info(`Đã từ chối hồ sơ shipper ${shipper.fullName}.`);
      }
      invalidateTopics(['shipper', 'roles', 'admin']);
      await loadShippers(page, true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể cập nhật trạng thái hồ sơ shipper.');
      setError(message);
      appToast.error(message);
    } finally {
      setProcessingId(null);
    }
  }

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Xét duyệt đối tác"
        title="Hồ sơ Shipper chờ duyệt"
        description="Kiểm tra CCCD, phương tiện và biển số trước khi cấp quyền giao hàng cho tài xế."
        action={
          <button
            type="button"
            onClick={() => void loadShippers(page)}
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

      <Panel
        title="Danh sách ứng viên"
        subtitle={`${result?.meta?.totalCount ?? 0} hồ sơ đang chờ xét duyệt`}
      >
        {loading ? (
          <LoadingState message="Đang tải hồ sơ shipper..." />
        ) : !result?.data?.length ? (
          <EmptyState
            icon={Truck}
            title="Không có hồ sơ shipper chờ duyệt"
            description="Mọi hồ sơ đăng ký tài xế mới sẽ xuất hiện tại đây."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[900px] text-left text-sm">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/60 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                  <th className="px-5 py-3.5">Ứng viên</th>
                  <th className="px-5 py-3.5">CCCD/CMND</th>
                  <th className="px-5 py-3.5">Phương tiện</th>
                  <th className="px-5 py-3.5">Biển số</th>
                  <th className="px-5 py-3.5">Ngày đăng ký</th>
                  <th className="px-5 py-3.5 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {result.data.map((shipper) => {
                  const isProcessing = processingId === shipper.shipperId;
                  return (
                    <tr key={shipper.shipperId} className="transition-colors hover:bg-orange-50/30">
                      <td className="px-5 py-4">
                        <p className="font-semibold text-slate-900">{shipper.fullName}</p>
                        <p className="mt-0.5 text-xs text-slate-500">
                          {shipper.email} · {shipper.phone}
                        </p>
                      </td>
                      <td className="px-5 py-4 font-mono text-xs font-semibold text-slate-700">
                        {shipper.identityCard}
                      </td>
                      <td className="px-5 py-4 font-medium text-slate-700">{shipper.vehicleType}</td>
                      <td className="px-5 py-4">
                        <span className="inline-block rounded-lg bg-slate-100 px-2.5 py-1 font-mono text-xs font-bold text-slate-800">
                          {shipper.vehiclePlate}
                        </span>
                      </td>
                      <td className="px-5 py-4 text-xs text-slate-500">
                        {new Date(shipper.appliedAt).toLocaleDateString('vi-VN')}
                      </td>
                      <td className="px-5 py-4 text-right">
                        <div className="inline-flex items-center gap-2">
                          <button
                            type="button"
                            disabled={isProcessing}
                            onClick={() => setApprovingShipper(shipper)}
                            className="inline-flex items-center gap-1.5 rounded-xl bg-emerald-600 px-3 py-1.5 text-xs font-bold text-white shadow-xs transition hover:bg-emerald-700 disabled:opacity-40"
                          >
                            <Check size={14} />
                            Duyệt
                          </button>
                          <button
                            type="button"
                            disabled={isProcessing}
                            onClick={() => {
                              setRejectingShipper(shipper);
                              setRejectReason('');
                            }}
                            className="inline-flex items-center gap-1.5 rounded-xl border border-red-200 bg-white px-3 py-1.5 text-xs font-bold text-red-600 transition hover:bg-red-50 disabled:opacity-40"
                          >
                            <X size={14} />
                            Từ chối
                          </button>
                        </div>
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
          totalPages={result?.meta?.totalPages || 1}
          totalCount={result?.meta?.totalCount}
          itemLabel="hồ sơ"
          onPageChange={setPage}
        />
      </Panel>

      <ConfirmationModal
        open={Boolean(approvingShipper)}
        title="Duyệt hồ sơ shipper?"
        description={
          approvingShipper
            ? `Xác nhận thông tin của ${approvingShipper.fullName}: CCCD ${approvingShipper.identityCard}, ${approvingShipper.vehicleType}, biển số ${approvingShipper.vehiclePlate}. Duyệt sẽ cấp quyền shipper cho tài khoản này.`
            : ''
        }
        confirmLabel="Duyệt hồ sơ"
        tone="primary"
        isLoading={Boolean(approvingShipper && processingId === approvingShipper.shipperId)}
        onCancel={() => setApprovingShipper(null)}
        onConfirm={() => {
          if (approvingShipper) return handleReview(approvingShipper, true);
        }}
      />

      <AdminModal
        open={Boolean(rejectingShipper)}
        onClose={() => {
          if (!processingId) setRejectingShipper(null);
        }}
        title="Từ chối hồ sơ shipper"
        description={
          rejectingShipper
            ? `${rejectingShipper.fullName} · CCCD ${rejectingShipper.identityCard}`
            : undefined
        }
        size="sm"
      >
        <form
          className="space-y-4"
          onSubmit={(event) => {
            event.preventDefault();
            if (rejectingShipper) void handleReview(rejectingShipper, false, rejectReason.trim());
          }}
        >
          <label className="block text-sm font-medium text-slate-700">
            Lý do từ chối
            <textarea
              required
              minLength={5}
              maxLength={300}
              rows={4}
              value={rejectReason}
              onChange={(event) => setRejectReason(event.target.value)}
              placeholder="Nêu thông tin cần bổ sung hoặc chưa hợp lệ..."
              className="mt-1.5 w-full resize-y rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm text-slate-900 outline-none transition focus:border-orange-500 focus:ring-2 focus:ring-orange-500/15"
            />
          </label>
          <div className="flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setRejectingShipper(null)}
              disabled={Boolean(processingId)}
              className="h-10 rounded-xl border border-slate-200 px-4 text-sm font-semibold text-slate-700 hover:bg-slate-50 disabled:opacity-50"
            >
              Hủy
            </button>
            <Button
              type="submit"
              variant="danger"
              isLoading={Boolean(rejectingShipper && processingId === rejectingShipper.shipperId)}
            >
              Từ chối hồ sơ
            </Button>
          </div>
        </form>
      </AdminModal>
    </AdminLayout>
  );
}
