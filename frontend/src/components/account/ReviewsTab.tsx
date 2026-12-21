import { useState } from "react";
import { Link } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronLeft, ChevronRight, Pencil, RefreshCw, Star, Utensils } from "lucide-react";
import { appToast } from "@/utils/toast";
import { reviewService, type MyReviewItem } from "@/services/review.service";
import { getImageUrl } from "@/utils/image";

const PAGE_SIZE = 5;
const EDIT_WINDOW_MS = 3 * 24 * 60 * 60 * 1000;

function formatDate(value: string) {
  return new Intl.DateTimeFormat("vi-VN", { dateStyle: "medium", timeStyle: "short" }).format(
    new Date(value),
  );
}

function canEditReview(createdAt: string) {
  return Date.now() - new Date(createdAt).getTime() <= EDIT_WINDOW_MS;
}

function getErrorMessage(error: unknown, fallback: string) {
  if (error instanceof Error && error.message) return error.message;
  if (typeof error === "object" && error !== null && "message" in error) {
    const message = (error as { message?: unknown }).message;
    if (typeof message === "string" && message.trim()) return message;
  }
  return fallback;
}

export function ReviewsTab() {
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const [editingReviewId, setEditingReviewId] = useState<string | null>(null);
  const [editRating, setEditRating] = useState(5);
  const [editComment, setEditComment] = useState("");

  const reviewsQuery = useQuery({
    queryKey: ["my-reviews", page],
    queryFn: () => reviewService.getMyReviews(page, PAGE_SIZE),
  });

  const updateMutation = useMutation({
    mutationFn: async ({ reviewId, rating, comment }: { reviewId: string; rating: number; comment: string }) => {
      const result = await reviewService.updateReview(reviewId, { rating, comment });
      if (!result.isSuccess) throw new Error(result.message ?? "Không thể cập nhật đánh giá.");
      return result;
    },
    onSuccess: async () => {
      setEditingReviewId(null);
      appToast.success("Đã cập nhật đánh giá.");
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["my-reviews"] }),
        queryClient.invalidateQueries({ queryKey: ["product-detail"] }),
        queryClient.invalidateQueries({ queryKey: ["product-reviews"] }),
        queryClient.invalidateQueries({ queryKey: ["public-restaurant"] }),
      ]);
    },
    onError: (error) => {
      appToast.error(getErrorMessage(error, "Không thể cập nhật đánh giá."));
    },
  });

  const reviews = reviewsQuery.data?.data?.data ?? [];
  const meta = reviewsQuery.data?.data?.meta;
  const totalPages = Math.max(1, meta?.totalPages ?? 1);

  function startEditing(review: MyReviewItem) {
    updateMutation.reset();
    setEditingReviewId(review.id);
    setEditRating(review.rating);
    setEditComment(review.comment ?? "");
  }

  return (
    <section className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h2 className="font-display text-lg font-bold text-black">Đánh giá của tôi</h2>
          <p className="mt-1 text-sm text-muted">
            {meta?.totalCount ?? 0} đánh giá · Bạn có thể chỉnh sửa trong vòng 3 ngày sau khi gửi.
          </p>
        </div>
        <button
          type="button"
          onClick={() => void reviewsQuery.refetch()}
          disabled={reviewsQuery.isFetching}
          aria-label="Tải lại đánh giá"
          className="rounded-lg border border-slate-200 p-2 text-slate-600 transition hover:bg-slate-50 disabled:opacity-50"
        >
          <RefreshCw size={16} className={reviewsQuery.isFetching ? "animate-spin" : ""} />
        </button>
      </div>

      {reviewsQuery.isLoading ? (
        <div className="flex min-h-40 items-center justify-center text-sm text-muted">
          Đang tải đánh giá...
        </div>
      ) : reviewsQuery.isError || !reviewsQuery.data?.isSuccess ? (
        <div
          role="alert"
          className="flex flex-wrap items-center justify-between gap-3 border-y border-red-200 py-4 text-sm text-red-700"
        >
          <span>{reviewsQuery.data?.message ?? "Không tải được danh sách đánh giá."}</span>
          <button type="button" onClick={() => void reviewsQuery.refetch()} className="font-semibold underline">
            Thử lại
          </button>
        </div>
      ) : reviews.length === 0 ? (
        <div className="border-y border-slate-200 py-14 text-center">
          <Star size={30} className="mx-auto mb-3 text-slate-400" />
          <p className="font-medium text-slate-800">Bạn chưa gửi đánh giá nào.</p>
          <p className="mt-1 text-sm text-muted">
            Sau khi đơn hàng hoàn tất, bạn có thể đánh giá từng món trong mục Đơn hàng.
          </p>
        </div>
      ) : (
        <>
          <div className="divide-y divide-slate-200 border-y border-slate-200">
            {reviews.map((review) => {
              const isEditing = editingReviewId === review.id;
              const editable = canEditReview(review.createdAt);

              return (
                <article key={review.id} className="py-4">
                  <div className="flex items-start gap-3">
                    {review.productImageUrl ? (
                      <img
                        src={getImageUrl(review.productImageUrl)}
                        alt={review.productName}
                        className="h-14 w-14 shrink-0 rounded-xl border border-slate-100 object-cover"
                      />
                    ) : (
                      <div className="flex h-14 w-14 shrink-0 items-center justify-center rounded-xl bg-slate-100 text-slate-400">
                        <Utensils size={20} />
                      </div>
                    )}

                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-start justify-between gap-2">
                        <div>
                          <Link
                            to={`/product/${review.productId}`}
                            className="font-semibold text-slate-900 hover:text-orange-600"
                          >
                            {review.productName}
                          </Link>
                          <p className="mt-0.5 text-xs text-muted">{formatDate(review.createdAt)}</p>
                        </div>

                        {editable && !isEditing && (
                          <button
                            type="button"
                            onClick={() => startEditing(review)}
                            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 px-2.5 py-1.5 text-xs font-semibold text-slate-700 transition hover:bg-slate-50"
                          >
                            <Pencil size={13} />
                            Sửa
                          </button>
                        )}
                      </div>

                      {isEditing ? (
                        <form
                          className="mt-3 space-y-3 rounded-xl border border-orange-200 bg-orange-50/40 p-4"
                          onSubmit={(event) => {
                            event.preventDefault();
                            updateMutation.mutate({
                              reviewId: review.id,
                              rating: editRating,
                              comment: editComment.trim(),
                            });
                          }}
                        >
                          <div className="flex items-center gap-1" role="group" aria-label="Chọn số sao">
                            {[1, 2, 3, 4, 5].map((star) => (
                              <button
                                key={star}
                                type="button"
                                aria-label={`${star} sao`}
                                onClick={() => setEditRating(star)}
                                className="rounded p-1 text-amber-400 transition hover:scale-110"
                              >
                                <Star size={21} className={star <= editRating ? "fill-current" : ""} />
                              </button>
                            ))}
                          </div>

                          <textarea
                            value={editComment}
                            maxLength={1000}
                            rows={3}
                            onChange={(event) => setEditComment(event.target.value)}
                            placeholder="Cập nhật nhận xét của bạn (không bắt buộc)..."
                            className="w-full resize-y rounded-xl border border-slate-200 bg-white p-3 text-sm outline-none focus:border-orange-400"
                          />

                          <div className="flex justify-end gap-2">
                            <button
                              type="button"
                              onClick={() => setEditingReviewId(null)}
                              disabled={updateMutation.isPending}
                              className="rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-xs font-semibold text-slate-600 hover:bg-slate-50 disabled:opacity-50"
                            >
                              Hủy
                            </button>
                            <button
                              type="submit"
                              disabled={updateMutation.isPending}
                              className="rounded-lg bg-[#fb6900] px-4 py-1.5 text-xs font-bold text-white hover:bg-[#e35f00] disabled:opacity-50"
                            >
                              {updateMutation.isPending ? "Đang lưu..." : "Lưu thay đổi"}
                            </button>
                          </div>
                        </form>
                      ) : (
                        <>
                          <div className="mt-2 flex items-center gap-0.5 text-amber-400">
                            {[1, 2, 3, 4, 5].map((star) => (
                              <Star
                                key={star}
                                size={14}
                                className={star <= review.rating ? "fill-current" : "text-slate-200"}
                              />
                            ))}
                          </div>
                          {review.comment ? (
                            <p className="mt-2 text-sm leading-relaxed text-slate-700">{review.comment}</p>
                          ) : (
                            <p className="mt-2 text-xs italic text-slate-400">Không có nhận xét.</p>
                          )}
                        </>
                      )}
                    </div>
                  </div>
                </article>
              );
            })}
          </div>

          {totalPages > 1 && (
            <div className="flex items-center justify-between gap-3">
              <p className="text-sm text-muted">
                Trang {page} / {totalPages}
              </p>
              <div className="flex gap-2">
                <button
                  type="button"
                  onClick={() => {
                    setEditingReviewId(null);
                    setPage((current) => current - 1);
                  }}
                  disabled={page <= 1}
                  aria-label="Trang trước"
                  className="rounded-lg border border-slate-200 p-2 text-slate-600 transition hover:bg-slate-50 disabled:opacity-40"
                >
                  <ChevronLeft size={17} />
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setEditingReviewId(null);
                    setPage((current) => current + 1);
                  }}
                  disabled={page >= totalPages}
                  aria-label="Trang sau"
                  className="rounded-lg border border-slate-200 p-2 text-slate-600 transition hover:bg-slate-50 disabled:opacity-40"
                >
                  <ChevronRight size={17} />
                </button>
              </div>
            </div>
          )}
        </>
      )}
    </section>
  );
}
