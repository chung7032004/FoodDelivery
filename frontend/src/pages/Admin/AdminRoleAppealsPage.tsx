import { useCallback, useEffect, useState } from 'react';
import { Check, Clock3, MessageSquareWarning, RefreshCw, X } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import { EmptyState, LoadingState, PageHeader, Panel } from '@/components/admin/AdminUI';
import { adminService, type AdminRoleAppeal } from '@/services/admin.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import Button from '@/components/ui/Button';
import { appToast, getApiErrorMessage } from '@/utils/toast';

export default function AdminRoleAppealsPage() {
  const [appeals, setAppeals] = useState<AdminRoleAppeal[]>([]);
  const [responses, setResponses] = useState<Record<string, string>>({});
  const [loading, setLoading] = useState(true);
  const [processingId, setProcessingId] = useState<string | null>(null);
  const [error, setError] = useState('');

  const loadAppeals = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    if (!silent) setError('');
    try {
      setAppeals(await adminService.getRoleAppeals());
      setError('');
    } catch (err) {
      if (!silent) setError(getApiErrorMessage(err, 'Không thể tải danh sách khiếu nại.'));
    } finally {
      if (!silent) setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadAppeals(false);
  }, [loadAppeals]);

  useRealtimeRefresh(['roles', 'admin'], () => {
    void loadAppeals(true);
  });

  async function review(appeal: AdminRoleAppeal, isApproved: boolean) {
    const response = responses[appeal.appealId]?.trim();
    if (!isApproved && (!response || response.length < 5)) {
      appToast.warning('Vui lòng nhập lý do từ chối ít nhất 5 ký tự.');
      return;
    }
    setProcessingId(appeal.appealId);
    setError('');
    try {
      await adminService.reviewRoleAppeal(appeal.appealId, isApproved, response);
      if (isApproved) {
        appToast.success(`Đã khôi phục quyền cho ${appeal.userName}.`);
      } else {
        appToast.info(`Đã từ chối khiếu nại của ${appeal.userName}.`);
      }
      invalidateTopics(['roles', 'restaurant', 'shipper', 'admin']);
      await loadAppeals(true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể xử lý khiếu nại. Hãy tải lại danh sách và thử lại.');
      setError(message);
      appToast.error(message);
    } finally {
      setProcessingId(null);
    }
  }

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Quản lý phân quyền"
        title="Khiếu nại thu hồi quyền"
        description="Xem xét yêu cầu khôi phục quyền Shipper hoặc chủ nhà hàng đã bị tạm khóa."
        action={
          <button
            type="button"
            onClick={() => void loadAppeals()}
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

      {loading ? (
        <Panel>
          <LoadingState message="Đang tải danh sách khiếu nại..." />
        </Panel>
      ) : appeals.length === 0 ? (
        <Panel>
          <EmptyState
            icon={MessageSquareWarning}
            title="Không có khiếu nại đang chờ xử lý"
            description="Tất cả yêu cầu khôi phục quyền của người dùng sẽ hiển thị tại đây."
          />
        </Panel>
      ) : (
        <div className="space-y-4">
          {appeals.map((appeal) => (
            <article
              key={appeal.appealId}
              className="rounded-2xl border border-slate-200/80 bg-white p-5 shadow-sm"
            >
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <h2 className="font-display text-base font-bold text-slate-900">{appeal.userName}</h2>
                  <p className="mt-0.5 text-xs text-slate-500">
                    {appeal.userEmail} ·{' '}
                    <span className="font-semibold text-slate-700">
                      {appeal.roleName === 'Shipper' ? 'Shipper' : 'Chủ nhà hàng'}
                    </span>
                  </p>
                </div>
                <span className="inline-flex items-center gap-1.5 rounded-full bg-amber-50 px-3 py-1 text-xs font-semibold text-amber-800 ring-1 ring-amber-200/70">
                  <Clock3 size={13} />
                  Chờ xử lý
                </span>
              </div>

              <div className="mt-4 grid gap-4 sm:grid-cols-2">
                <div className="rounded-xl border border-red-100 bg-red-50/50 p-3.5">
                  <p className="text-[11px] font-bold uppercase tracking-wider text-red-600">
                    Lý do thu hồi quyền
                  </p>
                  <p className="mt-1.5 whitespace-pre-wrap text-sm text-slate-800">
                    {appeal.restrictionReason}
                  </p>
                </div>
                <div className="rounded-xl border border-orange-100 bg-orange-50/50 p-3.5">
                  <p className="text-[11px] font-bold uppercase tracking-wider text-orange-600">
                    Nội dung khiếu nại
                  </p>
                  <p className="mt-1.5 whitespace-pre-wrap text-sm text-slate-800">
                    {appeal.appealReason}
                  </p>
                </div>
              </div>

              <p className="mt-3 text-xs text-slate-400">
                Gửi lúc {new Date(appeal.submittedAt).toLocaleString('vi-VN')}
              </p>

              <textarea
                aria-label={`Phản hồi cho ${appeal.userName}`}
                maxLength={500}
                rows={2}
                value={responses[appeal.appealId] ?? ''}
                onChange={(event) =>
                  setResponses((current) => ({ ...current, [appeal.appealId]: event.target.value }))
                }
                placeholder="Nhập phản hồi khi từ chối khiếu nại (tối thiểu 5 ký tự)..."
                className="mt-4 w-full rounded-xl border border-slate-200 bg-slate-50/60 p-3 text-sm outline-none transition focus:border-orange-500 focus:bg-white focus:ring-2 focus:ring-orange-500/15"
              />

              <div className="mt-3 flex flex-wrap justify-end gap-2">
                <Button
                  type="button"
                  variant="danger"
                  isLoading={processingId === appeal.appealId}
                  leftIcon={<X size={15} />}
                  disabled={(responses[appeal.appealId]?.trim().length ?? 0) < 5}
                  onClick={() => void review(appeal, false)}
                >
                  Từ chối
                </Button>
                <Button
                  type="button"
                  isLoading={processingId === appeal.appealId}
                  leftIcon={<Check size={15} />}
                  disabled={processingId !== null}
                  onClick={() => void review(appeal, true)}
                >
                  Khôi phục quyền
                </Button>
              </div>
            </article>
          ))}
        </div>
      )}
    </AdminLayout>
  );
}
