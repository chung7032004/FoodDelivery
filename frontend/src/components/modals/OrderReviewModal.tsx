import { useEffect, useState } from "react";
import { Star, X } from "lucide-react";
import type { OrderItemDetail } from "@/services/order.service";
import { getImageUrl } from "@/utils/image";
import type { OrderItemReviewRequest } from "@/services/review.service";

const RATING_LABELS: Record<number, string> = {
  1: "Tệ",
  2: "Chưa hài lòng",
  3: "Bình thường",
  4: "Hài lòng",
  5: "Tuyệt vời",
};

interface OrderReviewModalProps {
  isOpen: boolean;
  orderCode: string;
  items: OrderItemDetail[];
  isSubmitting?: boolean;
  error?: string;
  onSubmit: (items: OrderItemReviewRequest[]) => void;
  onClose: () => void;
}

export function OrderReviewModal({
  isOpen,
  orderCode,
  items,
  isSubmitting = false,
  error = "",
  onSubmit,
  onClose,
}: OrderReviewModalProps) {
  const [values, setValues] = useState<Record<string, { rating: number; comment: string }>>(
    () => Object.fromEntries(items.map((item) => [item.orderItemId, { rating: 0, comment: "" }])),
  );
  const [validationError, setValidationError] = useState("");

  useEffect(() => {
    if (!isOpen) return;
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape" && !isSubmitting) onClose();
    };
    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [isOpen, isSubmitting, onClose]);

  if (!isOpen) return null;

  function handleSubmit(event: React.FormEvent) {
    event.preventDefault();
    if (items.some((item) => !values[item.orderItemId]?.rating)) {
      setValidationError("Vui lòng chọn số sao cho từng món.");
      return;
    }

    setValidationError("");
    onSubmit(items.map((item) => ({
      orderItemId: item.orderItemId,
      rating: values[item.orderItemId].rating,
      comment: values[item.orderItemId].comment.trim(),
    })));
  }

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
      <button
        type="button"
        aria-label="Đóng cửa sổ đánh giá"
        className="fixed inset-0 bg-slate-900/50 backdrop-blur-sm"
        onClick={() => !isSubmitting && onClose()}
      />
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="order-review-title"
        className="relative flex max-h-[90vh] w-full max-w-2xl flex-col rounded-2xl bg-white shadow-2xl"
      >
        <div className="flex items-start justify-between gap-4 border-b border-slate-100 p-5 sm:p-6">
          <div>
            <h2 id="order-review-title" className="text-lg font-bold text-slate-900">Đánh giá món ăn</h2>
            <p className="mt-1 text-sm text-slate-500">Đơn hàng #{orderCode}</p>
          </div>
          <button
            type="button"
            onClick={onClose}
            disabled={isSubmitting}
            aria-label="Đóng"
            className="rounded-lg p-1.5 text-slate-400 hover:bg-slate-100 disabled:opacity-50"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="overflow-y-auto p-5 sm:p-6">
          <div className="space-y-5">
            {items.map((item) => {
              const value = values[item.orderItemId] ?? { rating: 0, comment: "" };
              return (
                <section key={item.orderItemId} className="rounded-xl border border-slate-200 p-4">
                  <div className="flex items-center gap-3">
                    {item.productImage && (
                      <img src={getImageUrl(item.productImage)} alt="" className="h-12 w-12 rounded-lg object-cover" />
                    )}
                    <div className="min-w-0">
                      <h3 className="truncate text-sm font-semibold text-slate-800">{item.productName}</h3>
                      <p className="mt-0.5 text-xs text-slate-500">Số lượng: {item.quantity}</p>
                    </div>
                  </div>

                  <div className="mt-4">
                    <p className="text-xs font-semibold text-slate-700">Chất lượng món ăn</p>
                    <div className="mt-1 flex items-center gap-1" role="group" aria-label={`Đánh giá ${item.productName}`}>
                      {[1, 2, 3, 4, 5].map((rating) => (
                        <button
                          key={rating}
                          type="button"
                          aria-label={`${rating} sao`}
                          aria-pressed={value.rating === rating}
                          onClick={() => {
                            setValues((current) => {
                              const prev = current[item.orderItemId] ?? { rating: 0, comment: "" };
                              return {
                                ...current,
                                [item.orderItemId]: { ...prev, rating },
                              };
                            });
                            setValidationError("");
                          }}
                          className="rounded p-1 text-amber-400 transition hover:scale-110"
                        >
                          <Star size={23} className={rating <= value.rating ? "fill-current" : ""} />
                        </button>
                      ))}
                      {value.rating > 0 && (
                        <span className="ml-2 text-xs font-medium text-amber-700">
                          {RATING_LABELS[value.rating]}
                        </span>
                      )}
                    </div>
                  </div>

                  <label className="mt-3 block text-xs font-semibold text-slate-700">
                    Nhận xét (không bắt buộc)
                    <textarea
                      value={value.comment}
                      maxLength={1000}
                      rows={3}
                      onChange={(event) => {
                        const nextComment = event.target.value;
                        setValues((current) => {
                          const prev = current[item.orderItemId] ?? { rating: 0, comment: "" };
                          return {
                            ...current,
                            [item.orderItemId]: { ...prev, comment: nextComment },
                          };
                        });
                      }}
                      placeholder="Món ăn có hợp khẩu vị của bạn không?"
                      className="mt-1.5 w-full resize-y rounded-xl border border-slate-200 p-3 text-sm font-normal outline-none focus:border-orange-400 focus:ring-1 focus:ring-orange-400"
                    />
                  </label>
                </section>
              );
            })}
          </div>

          {(validationError || error) && (
            <p role="alert" className="mt-4 text-sm font-medium text-red-600">{validationError || error}</p>
          )}

          <div className="mt-6 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <button
              type="button"
              onClick={onClose}
              disabled={isSubmitting}
              className="rounded-xl border border-slate-200 px-4 py-2.5 text-sm font-semibold text-slate-600 hover:bg-slate-50 disabled:opacity-50"
            >
              Để sau
            </button>
            <button
              type="submit"
              disabled={isSubmitting || items.length === 0}
              className="rounded-xl bg-[#fb6900] px-5 py-2.5 text-sm font-bold text-white transition hover:bg-[#e35f00] disabled:opacity-50"
            >
              {isSubmitting ? "Đang gửi..." : "Gửi đánh giá"}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
