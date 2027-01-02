import { useCallback, useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronDown, ChevronLeft, ChevronRight, ChevronUp, Clock, CreditCard, Loader2, MapPin, MessageCircle, Package, RefreshCw } from "lucide-react";
import { OrderChatModal } from "@/components/modals/OrderChatModal";
import { OrderDeliveryHistoryModal } from "@/components/modals/OrderDeliveryHistoryModal";
import { OrderLiveTrackingModal } from "@/components/modals/OrderLiveTrackingModal";
import { OutOfStockProposalModal } from "@/components/modals/OutOfStockProposalModal";
import { CancelOrderModal } from "@/components/modals/CancelOrderModal";
import { OrderReviewModal } from "@/components/modals/OrderReviewModal";
import { getImageUrl } from "@/utils/image";
import { orderService, type OrderDetail, type OrderHistoryItem } from "@/services/order.service";
import { emitRealtimeRefresh } from "@/services/realtimeSync";
import { reviewService, type OrderItemReviewRequest } from "@/services/review.service";
import { ORDER_CHAT_CHANNEL, type OrderChatChannel } from "@/types";
import { appToast, getApiErrorMessage } from "@/utils/toast";

const PAGE_SIZE = 5;
const CUSTOMER_CANCEL_SUGGESTIONS = [
  "Tôi muốn đổi địa chỉ nhận hàng",
  "Tôi muốn thay đổi món / thêm bớt món",
  "Thời gian chuẩn bị / giao hàng quá lâu",
  "Tôi đặt nhầm đơn hàng",
  "Tìm thấy món khác / quán khác phù hợp hơn",
];

const STATUS_CONFIG: Record<string, { label: string; className: string }> = {
  "1": { label: "Chờ xác nhận", className: "bg-amber-100 text-amber-800" },
  "2": { label: "Chờ bạn phản hồi", className: "bg-orange-100 text-orange-800" },
  "3": { label: "Đã xác nhận", className: "bg-sky-100 text-sky-800" },
  "4": { label: "Đang chuẩn bị", className: "bg-blue-100 text-blue-800" },
  "5": { label: "Chờ lấy hàng", className: "bg-indigo-100 text-indigo-800" },
  "6": { label: "Đang giao", className: "bg-orange-100 text-orange-800" },
  "7": { label: "Đã giao", className: "bg-emerald-100 text-emerald-800" },
  "8": { label: "Đã hủy", className: "bg-slate-100 text-slate-600" },
  Pending: { label: "Chờ xác nhận", className: "bg-amber-100 text-amber-800" },
  WaitingCustomerDecision: { label: "Chờ bạn phản hồi", className: "bg-orange-100 text-orange-800" },
  Confirmed: { label: "Đã xác nhận", className: "bg-sky-100 text-sky-800" },
  Preparing: { label: "Đang chuẩn bị", className: "bg-blue-100 text-blue-800" },
  ReadyForPickup: { label: "Chờ lấy hàng", className: "bg-indigo-100 text-indigo-800" },
  Shipping: { label: "Đang giao", className: "bg-orange-100 text-orange-800" },
  Completed: { label: "Đã giao", className: "bg-emerald-100 text-emerald-800" },
  Cancelled: { label: "Đã hủy", className: "bg-slate-100 text-slate-600" },
};

function formatVnd(value: number) {
  return `${value.toLocaleString("vi-VN")}đ`;
}

function formatDate(value: string | null) {
  if (!value) return "Chưa cập nhật";
  return new Intl.DateTimeFormat("vi-VN", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value));
}

function getStatus(status: number | string) {
  const config = STATUS_CONFIG[String(status)];
  return config ?? { label: String(status), className: "bg-slate-100 text-slate-600" };
}

function getErrorMessage(error: unknown, fallback: string) {
  if (error instanceof Error && error.message) return error.message;
  if (typeof error === "object" && error !== null && "message" in error) {
    const message = (error as { message?: unknown }).message;
    if (typeof message === "string" && message.trim()) return message;
  }
  return fallback;
}

function isAwaitingVnPayPayment(order: {
  currentStatus: number | string;
  paymentMethod?: number | string;
  paymentStatus?: number | string;
}): boolean {
  const isPending = ["1", "Pending"].includes(String(order.currentStatus));
  const isVnPay = ["3", "VnPay"].includes(String(order.paymentMethod ?? ""));
  const isUnpaid = ["0", "Unpaid"].includes(String(order.paymentStatus ?? ""));
  return isPending && isVnPay && isUnpaid;
}

function formatRemainingCountdown(remainingSeconds: number): string {
  const safe = Math.max(0, Math.floor(remainingSeconds));
  const mins = Math.floor(safe / 60);
  const secs = safe % 60;
  return `${String(mins).padStart(2, "0")}:${String(secs).padStart(2, "0")}`;
}

export function OrdersTab() {
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const [expandedOrderId, setExpandedOrderId] = useState<string | null>(null);
  const [proposalOrderId, setProposalOrderId] = useState<string | null>(null);
  const [cancellingOrder, setCancellingOrder] = useState<{ id: string; code: string } | null>(null);
  const [reviewingOrderId, setReviewingOrderId] = useState<string | null>(null);
  const [chatOrder, setChatOrder] = useState<{
    id: string;
    code: string;
    channel: OrderChatChannel;
  } | null>(null);
  const [retryingOrderId, setRetryingOrderId] = useState<string | null>(null);
  const [nowMs, setNowMs] = useState(() => Date.now());

  const retryVnPayMutation = useMutation({
    mutationFn: (orderId: string) => orderService.retryVnPayPayment(orderId),
    onMutate: (orderId) => {
      setRetryingOrderId(orderId);
    },
    onSuccess: (res) => {
      if (!res.isSuccess || !res.data?.paymentUrl) {
        appToast.error(res.message ?? "Không thể tạo lại liên kết thanh toán VNPAY.");
        void queryClient.invalidateQueries({ queryKey: ["my-order-history"] });
        setRetryingOrderId(null);
        return;
      }
      appToast.info("Đang chuyển hướng tới cổng thanh toán VNPAY...");
      window.location.href = res.data.paymentUrl;
    },
    onError: (error) => {
      appToast.error(getApiErrorMessage(error, "Không thể thanh toán lại đơn hàng này."));
      void queryClient.invalidateQueries({ queryKey: ["my-order-history"] });
      setRetryingOrderId(null);
    },
  });

  const cancelMutation = useMutation({
    mutationFn: ({ orderId, reason }: { orderId: string; reason: string }) =>
      orderService.cancelOrder(orderId, reason),
    onSuccess: async () => {
      setCancellingOrder(null);
      emitRealtimeRefresh(["orders", "wallet", "restaurant", "shipper", "admin"]);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["my-order-history"] }),
        queryClient.invalidateQueries({ queryKey: ["my-order-detail"] }),
        queryClient.invalidateQueries({ queryKey: ["wallet-balance"] }),
        queryClient.invalidateQueries({ queryKey: ["wallet-history"] }),
      ]);
    },
  });
  const reviewMutation = useMutation({
    mutationFn: async ({ orderId, items }: { orderId: string; items: OrderItemReviewRequest[] }) => {
      const result = await reviewService.createOrderReviews(orderId, items);
      if (!result.isSuccess) throw new Error(result.message ?? "Không thể gửi đánh giá.");
      return result;
    },
    onSuccess: async (_result, variables) => {
      setReviewingOrderId(null);
      appToast.success("Cảm ơn bạn đã đánh giá món ăn.");
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["my-order-history"] }),
        queryClient.invalidateQueries({ queryKey: ["my-order-detail", variables.orderId] }),
        queryClient.invalidateQueries({ queryKey: ["my-reviews"] }),
        queryClient.invalidateQueries({ queryKey: ["product-detail"] }),
        queryClient.invalidateQueries({ queryKey: ["product-reviews"] }),
        queryClient.invalidateQueries({ queryKey: ["public-restaurant"] }),
      ]);
    },
  });
  const historyQuery = useQuery({
    queryKey: ["my-order-history", page],
    queryFn: () => orderService.getMyHistory(page, PAGE_SIZE),
  });
  const detailQuery = useQuery({
    queryKey: ["my-order-detail", expandedOrderId],
    queryFn: async () => {
      const result = await orderService.getDetail(expandedOrderId!);
      if (!result.isSuccess || !result.data) {
        throw new Error(result.message ?? "Không tải được chi tiết đơn hàng.");
      }
      return result;
    },
    enabled: Boolean(expandedOrderId),
  });

  const orders = historyQuery.data?.data?.data ?? [];
  const hasAwaitingVnPay = orders.some((order) => isAwaitingVnPayPayment(order));

  useEffect(() => {
    if (!hasAwaitingVnPay) return;
    setNowMs(Date.now());
    const timer = window.setInterval(() => {
      setNowMs(Date.now());
    }, 1000);
    return () => window.clearInterval(timer);
  }, [hasAwaitingVnPay]);

  const pagination = historyQuery.data?.data?.meta;
  const totalPages = Math.max(1, pagination?.totalPages ?? 1);
  const detail = detailQuery.data?.data ?? null;
  const proposalOrder = orders.find((order) => order.orderId === proposalOrderId);
  const proposalMutation = useMutation({
    mutationFn: ({ orderId, isAccepted }: { orderId: string; isAccepted: boolean }) =>
      orderService.respondToProposal(orderId, isAccepted),
    onSuccess: async (_result, variables) => {
      setProposalOrderId(null);
      setExpandedOrderId(null);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ["my-order-history"] }),
        queryClient.invalidateQueries({ queryKey: ["my-order-detail", variables.orderId] }),
      ]);
    },
  });
  const proposalError = proposalMutation.isError
    ? proposalMutation.error instanceof Error
      ? proposalMutation.error.message
      : "Không thể gửi phản hồi. Vui lòng thử lại."
    : "";
  const { isPending: isProposalPending, reset: resetProposalMutation } = proposalMutation;
  const closeProposalModal = useCallback(() => {
    if (isProposalPending) return;
    setProposalOrderId(null);
    resetProposalMutation();
  }, [isProposalPending, resetProposalMutation]);

  return (
    <section className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h2 className="font-display text-lg font-bold text-black">Lịch sử đơn hàng</h2>
          <p className="mt-1 text-sm text-muted">{pagination?.totalCount ?? 0} đơn hàng</p>
        </div>
        <button type="button" onClick={() => void historyQuery.refetch()} disabled={historyQuery.isFetching} aria-label="Tải lại lịch sử đơn hàng" className="rounded-lg border border-slate-200 p-2 text-slate-600 transition hover:bg-slate-50 disabled:opacity-50">
          <RefreshCw size={16} className={historyQuery.isFetching ? "animate-spin" : ""} />
        </button>
      </div>

      {historyQuery.isLoading ? (
        <div className="flex min-h-40 items-center justify-center text-sm text-muted">Đang tải lịch sử đơn hàng...</div>
      ) : historyQuery.isError || !historyQuery.data?.isSuccess ? (
        <div role="alert" className="flex flex-wrap items-center justify-between gap-3 border-y border-red-200 py-4 text-sm text-red-700">
          <span>{historyQuery.data?.message ?? "Không tải được lịch sử đơn hàng."}</span>
          <button type="button" onClick={() => void historyQuery.refetch()} className="font-semibold underline">Thử lại</button>
        </div>
      ) : orders.length === 0 ? (
        <div className="border-y border-slate-200 py-14 text-center">
          <Package size={30} className="mx-auto mb-3 text-slate-400" />
          <p className="font-medium text-slate-800">Bạn chưa có đơn hàng nào.</p>
          <p className="mt-1 text-sm text-muted">Các đơn đã đặt sẽ xuất hiện tại đây.</p>
        </div>
      ) : (
        <>
          <div className="divide-y divide-slate-200 border-y border-slate-200">
            {orders.map((order) => (
              <OrderRow
                key={order.orderId}
                order={order}
                expanded={expandedOrderId === order.orderId}
                onToggle={() => setExpandedOrderId((current) => current === order.orderId ? null : order.orderId)}
                detail={expandedOrderId === order.orderId ? detail : null}
                isDetailLoading={expandedOrderId === order.orderId && detailQuery.isLoading}
                detailError={expandedOrderId === order.orderId && detailQuery.isError ? "Không tải được chi tiết đơn hàng." : ""}
                onRespondToProposal={(orderId) => {
                  setExpandedOrderId(orderId);
                  setProposalOrderId(orderId);
                  proposalMutation.reset();
                }}
                onCancel={(orderId, orderCode) => {
                  cancelMutation.reset();
                  setCancellingOrder({ id: orderId, code: orderCode });
                }}
                onReview={(orderId) => {
                  reviewMutation.reset();
                  setReviewingOrderId(orderId);
                }}
                onOpenChat={(orderId, orderCode, channel) => {
                  setChatOrder({ id: orderId, code: orderCode, channel });
                }}
                nowMs={nowMs}
                isRetryingPayment={retryingOrderId === order.orderId}
                onRetryPayment={(orderId) => retryVnPayMutation.mutate(orderId)}
              />
            ))}
          </div>

          {totalPages > 1 && (
            <div className="flex items-center justify-between gap-3">
              <p className="text-sm text-muted">Trang {page} / {totalPages}</p>
              <div className="flex gap-2">
                <button type="button" onClick={() => { setPage((current) => current - 1); setExpandedOrderId(null); }} disabled={page <= 1} aria-label="Trang trước" className="rounded-lg border border-slate-200 p-2 text-slate-600 transition hover:bg-slate-50 disabled:opacity-40">
                  <ChevronLeft size={17} />
                </button>
                <button type="button" onClick={() => { setPage((current) => current + 1); setExpandedOrderId(null); }} disabled={page >= totalPages} aria-label="Trang sau" className="rounded-lg border border-slate-200 p-2 text-slate-600 transition hover:bg-slate-50 disabled:opacity-40">
                  <ChevronRight size={17} />
                </button>
              </div>
            </div>
          )}
        </>
      )}
      <OutOfStockProposalModal
        isOpen={Boolean(proposalOrderId)}
        orderCode={proposalOrder?.orderCode ?? ""}
        detail={proposalOrderId && expandedOrderId === proposalOrderId && !detailQuery.isFetching ? detail : null}
        isLoading={Boolean(proposalOrderId) && expandedOrderId === proposalOrderId && detailQuery.isFetching}
        loadError={
          proposalOrderId && expandedOrderId === proposalOrderId && detailQuery.isError
            ? "Không thể tải thông tin đề xuất."
            : ""
        }
        isSubmitting={proposalMutation.isPending}
        error={proposalError}
        onRetry={() => void detailQuery.refetch()}
        onAccept={() => {
          if (proposalOrderId) proposalMutation.mutate({ orderId: proposalOrderId, isAccepted: true });
        }}
        onReject={() => {
          if (proposalOrderId) proposalMutation.mutate({ orderId: proposalOrderId, isAccepted: false });
        }}
        onOpenChat={
          proposalOrderId
            ? () => {
                setChatOrder({
                  id: proposalOrderId,
                  code: proposalOrder?.orderCode ?? "",
                  channel: ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT,
                });
              }
            : undefined
        }
        onClose={closeProposalModal}
      />
      <CancelOrderModal
        isOpen={Boolean(cancellingOrder)}
        title={`Hủy đơn hàng${cancellingOrder ? ` #${cancellingOrder.code}` : ""}`}
        suggestedReasons={CUSTOMER_CANCEL_SUGGESTIONS}
        isSubmitting={cancelMutation.isPending}
        error={cancelMutation.isError
          ? cancelMutation.error instanceof Error
            ? cancelMutation.error.message
            : "Không thể hủy đơn hàng. Vui lòng thử lại."
          : ""}
        onConfirm={(reason) => {
          if (cancellingOrder) cancelMutation.mutate({ orderId: cancellingOrder.id, reason });
        }}
        onClose={() => {
          if (cancelMutation.isPending) return;
          setCancellingOrder(null);
          cancelMutation.reset();
        }}
      />
      <OrderReviewModal
        key={reviewingOrderId ?? "closed"}
        isOpen={Boolean(reviewingOrderId && detail && reviewingOrderId === detail.orderId)}
        orderCode={detail?.orderCode ?? ""}
        items={detail?.items.filter((item) => !item.isRemoved && !item.isReviewed) ?? []}
        isSubmitting={reviewMutation.isPending}
        error={reviewMutation.isError
          ? getErrorMessage(reviewMutation.error, "Không thể gửi đánh giá. Vui lòng thử lại.")
          : ""}
        onSubmit={(items) => {
          if (reviewingOrderId) reviewMutation.mutate({ orderId: reviewingOrderId, items });
        }}
        onClose={() => {
          if (reviewMutation.isPending) return;
          setReviewingOrderId(null);
          reviewMutation.reset();
        }}
      />
      {chatOrder && (
        <OrderChatModal
          isOpen
          orderId={chatOrder.id}
          orderCode={chatOrder.code}
          senderContext="Customer"
          initialChannel={chatOrder.channel}
          allowChannelSwitch
          onClose={() => setChatOrder(null)}
        />
      )}
    </section>
  );
}

function OrderRow({
  order,
  expanded,
  onToggle,
  detail,
  isDetailLoading,
  detailError,
  onRespondToProposal,
  onCancel,
  onReview,
  onOpenChat,
  nowMs,
  isRetryingPayment,
  onRetryPayment,
}: {
  order: OrderHistoryItem;
  expanded: boolean;
  onToggle: () => void;
  detail: OrderDetail | null;
  isDetailLoading: boolean;
  detailError: string;
  onRespondToProposal: (orderId: string) => void;
  onCancel: (orderId: string, orderCode: string) => void;
  onReview: (orderId: string) => void;
  onOpenChat: (orderId: string, orderCode: string, channel: OrderChatChannel) => void;
  nowMs: number;
  isRetryingPayment: boolean;
  onRetryPayment: (orderId: string) => void;
}) {
  const awaitingVnPay = isAwaitingVnPayPayment(order);
  const expiresAtMs = awaitingVnPay
    ? order.paymentExpiresAt
      ? new Date(order.paymentExpiresAt).getTime()
      : new Date(order.createdAt).getTime() + 15 * 60 * 1000
    : null;
  const remainingSeconds = expiresAtMs !== null ? Math.max(0, Math.ceil((expiresAtMs - nowMs) / 1000)) : 0;
  const isPaymentWindowExpired = awaitingVnPay && remainingSeconds <= 0;

  const status = awaitingVnPay
    ? { label: "Chờ thanh toán VNPAY", className: "bg-red-50 text-red-700 border border-red-200" }
    : getStatus(order.currentStatus);
  const canCancel = ["1", "2", "3", "Pending", "WaitingCustomerDecision", "Confirmed"]
    .includes(String(order.currentStatus));
  const isWaitingDecision =
    String(order.currentStatus) === "2" || String(order.currentStatus) === "WaitingCustomerDecision";
  const isTerminal =
    ["7", "8", "Completed", "Cancelled"].includes(String(order.currentStatus));
  const preferredChannel: OrderChatChannel =
    ["5", "6", "ReadyForPickup", "Shipping"].includes(String(order.currentStatus))
      ? ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
      : ORDER_CHAT_CHANNEL.CUSTOMER_RESTAURANT;

  return (
    <article className="py-4">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="min-w-0 space-y-1.5">
          <div className="flex flex-wrap items-center gap-2">
            <h3 className="font-semibold text-slate-900">{order.orderCode}</h3>
            <span className={`rounded-full px-2.5 py-1 text-xs font-semibold ${status.className}`}>{status.label}</span>
          </div>
          <p className="text-sm text-muted">Đặt lúc {formatDate(order.createdAt)}</p>
          {awaitingVnPay && (
            <p className="inline-flex items-center gap-1.5 rounded-lg bg-amber-50 px-2.5 py-1 text-xs font-semibold text-amber-800">
              <Clock size={13} className="shrink-0 text-amber-600" />
              {isPaymentWindowExpired
                ? "Đã quá hạn thanh toán 15 phút — đơn đang chờ hệ thống tự động hủy."
                : `Còn ${formatRemainingCountdown(remainingSeconds)} để thanh toán lại VNPAY (quá hạn đơn tự động hủy).`}
            </p>
          )}
          {!awaitingVnPay && order.estimatedDeliveryTime && <p className="text-xs text-muted">Dự kiến giao: {formatDate(order.estimatedDeliveryTime)}</p>}
          <div className="flex flex-wrap items-center gap-2 pt-1">
            {awaitingVnPay && !isPaymentWindowExpired && (
              <button
                type="button"
                disabled={isRetryingPayment}
                onClick={() => onRetryPayment(order.orderId)}
                className="inline-flex items-center gap-1.5 rounded-lg bg-[#fb6900] px-3 py-1.5 text-sm font-semibold text-white transition hover:bg-[#e05d00] disabled:opacity-60"
              >
                {isRetryingPayment ? (
                  <>
                    <Loader2 size={14} className="animate-spin" />
                    Đang tạo link VNPAY...
                  </>
                ) : (
                  <>
                    <CreditCard size={14} />
                    Thanh toán lại VNPAY
                  </>
                )}
              </button>
            )}
            {isWaitingDecision && (
              <button
                type="button"
                onClick={() => onRespondToProposal(order.orderId)}
                className="rounded-lg bg-amber-50 px-3 py-1.5 text-sm font-semibold text-amber-800 transition hover:bg-amber-100"
              >
                Phản hồi đề xuất của nhà hàng
              </button>
            )}
            {!awaitingVnPay && (
              <button
                type="button"
                onClick={() => onOpenChat(order.orderId, order.orderCode, preferredChannel)}
                className={`inline-flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-sm font-semibold transition ${
                  isWaitingDecision
                    ? "bg-orange-600 text-white hover:bg-orange-700"
                    : isTerminal
                      ? "border border-slate-200 text-slate-600 hover:bg-slate-50"
                      : "border border-orange-200 bg-orange-50/70 text-orange-700 hover:bg-orange-100"
                }`}
              >
                <MessageCircle size={14} />
                {isWaitingDecision
                  ? "Chat với nhà hàng"
                  : isTerminal
                    ? "Lịch sử chat"
                    : preferredChannel === ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER
                      ? "Chat tài xế / quán"
                      : "Nhắn tin"}
              </button>
            )}
            {canCancel && (
              <button
                type="button"
                onClick={() => onCancel(order.orderId, order.orderCode)}
                className="rounded-lg border border-red-200 px-3 py-1.5 text-sm font-semibold text-red-700 transition hover:bg-red-50"
              >
                Hủy đơn hàng
              </button>
            )}
          </div>
        </div>
        <div className="flex items-center gap-4">
          <p className="text-right text-sm font-semibold text-slate-900">{formatVnd(order.totalAmount)}</p>
          <button type="button" onClick={onToggle} aria-expanded={expanded} className="inline-flex items-center gap-1 rounded-lg px-2 py-1.5 text-sm font-medium text-orange-700 transition hover:bg-orange-50">
            {expanded ? "Thu gọn" : "Chi tiết"}
            {expanded ? <ChevronUp size={15} /> : <ChevronDown size={15} />}
          </button>
        </div>
      </div>

      {expanded && (
        <div className="mt-4 border-t border-slate-100 pt-4">
          {isDetailLoading ? <p className="text-sm text-muted">Đang tải chi tiết đơn hàng...</p> : null}
          {detailError ? <p role="alert" className="text-sm text-red-600">{detailError}</p> : null}
          {detail ? <OrderDetailPanel detail={detail} onReview={() => onReview(detail.orderId)} /> : null}
        </div>
      )}
    </article>
  );
}

function OrderDetailPanel({ detail, onReview }: { detail: OrderDetail; onReview: () => void }) {
  const [isHistoryOpen, setIsHistoryOpen] = useState(false);
  const [isTrackingOpen, setIsTrackingOpen] = useState(false);
  const isCompleted = ["7", "Completed"].includes(String(detail.currentStatus));
  const canTrackLive = ["3", "4", "5", "6", "Confirmed", "Preparing", "ReadyForPickup", "Shipping"]
    .includes(String(detail.currentStatus));
  const reviewableItems = detail.items.filter((item) => !item.isRemoved && !item.isReviewed);

  return (
    <div className="space-y-4">
      <div className="grid gap-3 text-sm sm:grid-cols-2">
        <div>
          <p className="text-xs text-muted">Người nhận</p>
          <p className="mt-1 font-medium text-slate-800">{detail.receiverName} · {detail.receiverPhone}</p>
        </div>
        <div>
          <p className="text-xs text-muted">Địa chỉ giao hàng</p>
          <p className="mt-1 font-medium text-slate-800">{detail.shippingAddress}</p>
        </div>
      </div>

      <div className="divide-y divide-slate-100 border-y border-slate-100">
        {detail.items.map((item) => (
          <div key={item.orderItemId} className="flex items-center gap-3 py-3">
            {item.productImage && <img src={getImageUrl(item.productImage)} alt="" className="h-12 w-12 rounded-lg border border-slate-100 object-cover" />}
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <p className="truncate text-sm font-medium text-slate-800">{item.productName}</p>
                {item.isReviewed && (
                  <span className="rounded-full bg-emerald-50 px-2 py-0.5 text-[11px] font-semibold text-emerald-700">
                    Đã đánh giá
                  </span>
                )}
              </div>
              <p className="mt-0.5 text-xs text-muted">{item.quantity} × {formatVnd(item.unitPrice)}</p>
              {item.isRemoved && item.removeReason && <p className="mt-1 text-xs text-amber-700">{item.removeReason}</p>}
            </div>
            <p className="shrink-0 text-sm font-semibold text-slate-800">{formatVnd(item.totalPrice)}</p>
          </div>
        ))}
      </div>
      {isCompleted && reviewableItems.length > 0 && (
        <button
          type="button"
          onClick={onReview}
          className="rounded-lg bg-orange-50 px-3 py-2 text-sm font-semibold text-orange-700 transition hover:bg-orange-100"
        >
          Đánh giá {reviewableItems.length} món
        </button>
      )}
      {isCompleted && reviewableItems.length === 0 && detail.items.some((item) => !item.isRemoved) && (
        <p className="text-sm font-medium text-emerald-700">Bạn đã đánh giá tất cả món trong đơn này.</p>
      )}

      <div className="ml-auto max-w-sm space-y-1.5 text-sm">
        <div className="flex justify-between gap-4 text-muted"><span>Tạm tính</span><span>{formatVnd(detail.subtotal)}</span></div>
        <div className="flex justify-between gap-4 text-muted"><span>Phí giao hàng</span><span>{formatVnd(detail.shippingFee)}</span></div>
        {(detail.foodDiscountAmount ?? 0) > 0 && (
          <div className="flex justify-between gap-4 font-medium text-emerald-600">
            <span>Giảm tiền món{detail.voucherCode ? ` (${detail.voucherCode})` : ""}</span>
            <span>-{formatVnd(detail.foodDiscountAmount ?? 0)}</span>
          </div>
        )}
        {(detail.shippingDiscountAmount ?? 0) > 0 && (
          <div className="flex justify-between gap-4 font-medium text-emerald-600">
            <span>Giảm phí ship{detail.voucherCode ? ` (${detail.voucherCode})` : ""}</span>
            <span>-{formatVnd(detail.shippingDiscountAmount ?? 0)}</span>
          </div>
        )}
        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-slate-200 pt-2 font-semibold text-slate-900">
          <span>Tổng cộng</span>
          <div className="flex flex-wrap items-center gap-2">
            <span>{formatVnd(detail.totalAmount)}</span>
            {canTrackLive && (
              <button
                type="button"
                onClick={() => setIsTrackingOpen(true)}
                className="inline-flex items-center gap-1 rounded-lg bg-emerald-600 px-3 py-1.5 text-xs font-semibold text-white transition hover:bg-emerald-700"
              >
                <MapPin size={13} />
                Theo dõi trực tiếp
              </button>
            )}
            <button
              type="button"
              onClick={() => setIsHistoryOpen(true)}
              className="rounded-lg border border-orange-200 px-3 py-1.5 text-xs font-semibold text-orange-700 transition hover:bg-orange-50"
            >
              Lịch sử giao hàng
            </button>
          </div>
        </div>
      </div>
      {detail.cancelReason && <p className="text-sm text-slate-600">Lý do hủy: {detail.cancelReason}</p>}
      <OrderDeliveryHistoryModal
        isOpen={isHistoryOpen}
        onClose={() => setIsHistoryOpen(false)}
        orderCode={detail.orderCode}
        statusHistories={detail.statusHistories ?? []}
      />
      <OrderLiveTrackingModal
        isOpen={isTrackingOpen}
        orderId={detail.orderId}
        orderCode={detail.orderCode}
        onClose={() => setIsTrackingOpen(false)}
      />
    </div>
  );
}