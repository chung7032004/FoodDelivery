import { useCallback, useEffect, useState } from 'react';
import { EyeOff, MessageSquare, RefreshCw, Star, Trash2 } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import {
  EmptyState,
  LoadingState,
  PageHeader,
  PaginationBar,
  Panel,
} from '@/components/admin/AdminUI';
import { ConfirmationModal } from '@/components/modals/ConfirmationModal';
import { AdminReview, adminService, PagedResult } from '@/services/admin.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { appToast, getApiErrorMessage } from '@/utils/toast';

export default function AdminReviewsPage() {
  const [result, setResult] = useState<PagedResult<AdminReview> | null>(null);
  const [ratingFilter, setRatingFilter] = useState<number | undefined>(undefined);
  const [hiddenFilter, setHiddenFilter] = useState<'all' | 'visible' | 'hidden'>('all');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [processingId, setProcessingId] = useState<string | null>(null);
  const [deletingReview, setDeletingReview] = useState<AdminReview | null>(null);
  const [error, setError] = useState('');

  const loadReviews = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    if (!silent) setError('');
    try {
      const data = await adminService.getReviews({
        rating: ratingFilter,
        isHidden: hiddenFilter === 'all' ? undefined : hiddenFilter === 'hidden',
        page,
        pageSize: 10,
      });
      setResult(data);
      setError('');
    } catch (err) {
      if (!silent) setError(getApiErrorMessage(err, 'Không thể tải danh sách đánh giá.'));
    } finally {
      if (!silent) setLoading(false);
    }
  }, [ratingFilter, hiddenFilter, page]);

  useEffect(() => {
    void loadReviews(false);
  }, [loadReviews]);

  useRealtimeRefresh(['reviews', 'admin'], () => {
    void loadReviews(true);
  });

  async function handleHideReview(review: AdminReview) {
    setProcessingId(review.id);
    setError('');
    try {
      await adminService.hideReview(review.id);
      appToast.info('Đã ẩn đánh giá khỏi trang công khai.');
      invalidateTopics(['reviews', 'admin']);
      await loadReviews(true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể ẩn đánh giá.');
      setError(message);
      appToast.error(message);
    } finally {
      setProcessingId(null);
    }
  }

  async function handleDeleteReview(review: AdminReview) {
    setProcessingId(review.id);
    setError('');
    try {
      await adminService.deleteReview(review.id);
      setDeletingReview(null);
      appToast.success('Đã xóa vĩnh viễn đánh giá.');
      invalidateTopics(['reviews', 'admin']);
      await loadReviews(true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể xóa đánh giá.');
      setError(message);
      appToast.error(message);
    } finally {
      setProcessingId(null);
    }
  }

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Kiểm duyệt nội dung"
        title="Quản lý Đánh giá"
        description="Lọc theo số sao, ẩn nội dung không phù hợp hoặc xóa vĩnh viễn đánh giá vi phạm."
        action={
          <button
            type="button"
            onClick={() => void loadReviews()}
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
        {/* Filter bar */}
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 bg-slate-50/50 p-4">
          <div className="flex flex-wrap items-center gap-1.5">
            {([
              { key: 'all', label: 'Tất cả' },
              { key: 'visible', label: 'Đang hiển thị' },
              { key: 'hidden', label: 'Đã ẩn' },
            ] as const).map((tab) => (
              <button
                key={tab.key}
                type="button"
                onClick={() => {
                  setHiddenFilter(tab.key);
                  setPage(1);
                }}
                className={`rounded-full border px-3 py-1.5 text-xs font-semibold transition ${
                  hiddenFilter === tab.key
                    ? 'border-orange-500 bg-orange-500 text-white shadow-xs'
                    : 'border-slate-200 bg-white text-slate-600 hover:border-orange-300'
                }`}
              >
                {tab.label}
              </button>
            ))}
          </div>

          <div className="flex flex-wrap items-center gap-1.5">
            <button
              type="button"
              onClick={() => {
                setRatingFilter(undefined);
                setPage(1);
              }}
              className={`rounded-full border px-3 py-1 text-xs font-semibold transition ${
                ratingFilter === undefined
                  ? 'border-amber-500 bg-amber-50 text-amber-800'
                  : 'border-slate-200 bg-white text-slate-600 hover:border-amber-300'
              }`}
            >
              Mọi số sao
            </button>
            {[5, 4, 3, 2, 1].map((star) => (
              <button
                key={star}
                type="button"
                onClick={() => {
                  setRatingFilter(star);
                  setPage(1);
                }}
                className={`inline-flex items-center gap-1 rounded-full border px-2.5 py-1 text-xs font-semibold transition ${
                  ratingFilter === star
                    ? 'border-amber-500 bg-amber-50 text-amber-800'
                    : 'border-slate-200 bg-white text-slate-600 hover:border-amber-300'
                }`}
              >
                {star}
                <Star size={11} className="fill-amber-400 text-amber-400" />
              </button>
            ))}
          </div>
        </div>

        {/* Review List */}
        {loading ? (
          <LoadingState message="Đang tải danh sách đánh giá..." />
        ) : !result?.data?.length ? (
          <EmptyState
            icon={MessageSquare}
            title="Chưa có đánh giá phù hợp"
            description="Thay đổi bộ lọc hoặc quay lại khi khách hàng gửi thêm đánh giá."
          />
        ) : (
          <div className="divide-y divide-slate-100">
            {result.data.map((review) => {
              const isProcessing = processingId === review.id;
              return (
                <article
                  key={review.id}
                  className="flex flex-wrap items-start justify-between gap-4 p-5 transition-colors hover:bg-slate-50/70"
                >
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2.5">
                      <h3 className="font-semibold text-slate-900">{review.customerName}</h3>
                      <div className="flex items-center gap-0.5 text-amber-400">
                        {Array.from({ length: 5 }).map((_, index) => (
                          <Star
                            key={index}
                            size={14}
                            className={
                              index < review.rating
                                ? 'fill-amber-400 text-amber-400'
                                : 'text-slate-200'
                            }
                          />
                        ))}
                        <span className="ml-1 text-xs font-bold text-slate-600">
                          {review.rating}.0
                        </span>
                      </div>
                      {review.isHidden && (
                        <span className="rounded-full bg-red-50 px-2.5 py-0.5 text-xs font-semibold text-red-700 ring-1 ring-red-200/70">
                          Đã ẩn
                        </span>
                      )}
                    </div>

                    <p className="mt-1 text-xs text-slate-500">
                      Món: <span className="font-semibold text-slate-700">{review.productName}</span> ·{' '}
                      {new Date(review.createdAt).toLocaleString('vi-VN')}
                    </p>

                    <p className="mt-2.5 text-sm leading-relaxed text-slate-700">
                      {review.comment || (
                        <em className="text-slate-400">Không có nội dung nhận xét.</em>
                      )}
                    </p>
                  </div>

                  <div className="flex shrink-0 items-center gap-2">
                    {!review.isHidden && (
                      <button
                        type="button"
                        disabled={isProcessing}
                        onClick={() => void handleHideReview(review)}
                        className="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-3 py-1.5 text-xs font-semibold text-slate-700 transition hover:border-amber-300 hover:bg-amber-50 hover:text-amber-800 disabled:opacity-40"
                      >
                        <EyeOff size={14} />
                        Ẩn
                      </button>
                    )}
                    <button
                      type="button"
                      disabled={isProcessing}
                      onClick={() => setDeletingReview(review)}
                      className="inline-flex items-center gap-1.5 rounded-xl border border-red-200 bg-white px-3 py-1.5 text-xs font-semibold text-red-600 transition hover:bg-red-50 disabled:opacity-40"
                    >
                      <Trash2 size={14} />
                      Xóa
                    </button>
                  </div>
                </article>
              );
            })}
          </div>
        )}

        <PaginationBar
          page={page}
          totalPages={result?.meta?.totalPages || 1}
          totalCount={result?.meta?.totalCount}
          itemLabel="đánh giá"
          onPageChange={setPage}
        />
      </Panel>

      <ConfirmationModal
        open={Boolean(deletingReview)}
        title="Xóa vĩnh viễn đánh giá?"
        description={
          deletingReview
            ? `Đánh giá của ${deletingReview.customerName} cho món "${deletingReview.productName}" sẽ bị xóa khỏi hệ thống và không thể hoàn tác.`
            : ''
        }
        confirmLabel="Xóa đánh giá"
        tone="danger"
        isLoading={Boolean(deletingReview && processingId === deletingReview.id)}
        onCancel={() => setDeletingReview(null)}
        onConfirm={() => {
          if (deletingReview) return handleDeleteReview(deletingReview);
        }}
      />
    </AdminLayout>
  );
}
