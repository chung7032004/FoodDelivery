import { useEffect, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "react-router-dom";
import {
  CheckCircle2,
  Clock,
  CreditCard,
  Loader2,
  MapPin,
  Minus,
  Plus,
  ShoppingBag,
  Store,
  Tag,
  Trash2,
  Truck,
  Wallet,
} from "lucide-react";
import type {
  AiOrderDraft,
  AiPaymentMethod,
  AiShippingService,
  CreatedOrder,
  CustomerAddress,
  PaymentMethod,
} from "@/types";
import { aiAssistantService } from "@/services/aiAssistant.service";
import { orderService } from "@/services/order.service";
import { addressService } from "@/services/address.service";
import { walletService } from "@/services/wallet.service";
import { emitRealtimeRefresh } from "@/services/realtimeSync";
import { getImageUrl } from "@/utils/image";
import { appToast, getApiErrorMessage } from "@/utils/toast";

interface AiOrderDraftCardProps {
  initialDraft: AiOrderDraft;
  sessionId: string | null;
  onDraftUpdated?: (updated: AiOrderDraft) => void;
  onOrderPlaced?: (created: CreatedOrder) => void;
}

function formatVnd(amount: number): string {
  return `${Math.round(amount).toLocaleString("vi-VN")}đ`;
}

function mapPaymentMethodToBackend(method: AiPaymentMethod): PaymentMethod {
  if (method === "VnPay") return 3;
  if (method === "Wallet") return 4;
  return 0;
}

export function AiOrderDraftCard({
  initialDraft,
  sessionId,
  onDraftUpdated,
  onOrderPlaced,
}: AiOrderDraftCardProps) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<AiOrderDraft>(initialDraft);
  const [addresses, setAddresses] = useState<CustomerAddress[]>([]);
  const [walletBalance, setWalletBalance] = useState<number | null>(
    initialDraft.wallet_balance ?? null,
  );
  const [note, setNote] = useState(initialDraft.note || "");
  const [isRecalculating, setIsRecalculating] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [placedOrder, setPlacedOrder] = useState<CreatedOrder | null>(null);
  const [warnings, setWarnings] = useState<string[]>([]);

  useEffect(() => {
    setDraft(initialDraft);
    setNote(initialDraft.note || "");
    if (typeof initialDraft.wallet_balance === "number") {
      setWalletBalance(initialDraft.wallet_balance);
    }
  }, [initialDraft]);

  useEffect(() => {
    let active = true;
    addressService
      .getMine()
      .then((res) => {
        if (active && res.isSuccess && Array.isArray(res.data)) {
          setAddresses(res.data);
        }
      })
      .catch(() => {
        // Keep draft's current address if address list cannot be fetched
      });
    walletService
      .getBalance()
      .then((res) => {
        if (active && res.isSuccess && res.data && typeof res.data.balance === "number") {
          setWalletBalance(res.data.balance);
        }
      })
      .catch(() => {
        // Keep draft's wallet_balance if balance endpoint fails
      });
    return () => {
      active = false;
    };
  }, []);

  const recalculate = async (next: {
    items?: { product_id: string; quantity: number }[];
    address_id?: string;
    shipping_service?: AiShippingService;
    payment_method?: AiPaymentMethod;
    voucher_code?: string | null;
    auto_best_voucher?: boolean;
    note?: string;
  }) => {
    const nextItems =
      next.items ??
      draft.items.map((item) => ({
        product_id: item.product_id,
        quantity: item.quantity,
      }));
    if (nextItems.length === 0) return;

    setIsRecalculating(true);
    try {
      const response = await aiAssistantService.recalculateDraft({
        session_id: sessionId,
        items: nextItems,
        address_id: next.address_id ?? draft.address.id,
        shipping_service: next.shipping_service ?? draft.shipping_service,
        payment_method: next.payment_method ?? draft.payment_method,
        voucher_code:
          next.voucher_code !== undefined ? next.voucher_code : draft.voucher_code,
        auto_best_voucher: next.auto_best_voucher ?? false,
        note: next.note ?? note,
      });
      setDraft(response.order_draft);
      if (typeof response.order_draft.wallet_balance === "number") {
        setWalletBalance(response.order_draft.wallet_balance);
      }
      setWarnings(response.warnings || []);
      onDraftUpdated?.(response.order_draft);
    } catch (error) {
      appToast.error(getApiErrorMessage(error, "Không thể cập nhật lại đơn nháp."));
    } finally {
      setIsRecalculating(false);
    }
  };

  const handleQuantityChange = (productId: string, delta: number) => {
    const nextItems = draft.items
      .map((item) =>
        item.product_id === productId
          ? { product_id: item.product_id, quantity: item.quantity + delta }
          : { product_id: item.product_id, quantity: item.quantity },
      )
      .filter((item) => item.quantity > 0);

    if (nextItems.length === 0) {
      appToast.warning("Đơn hàng phải có ít nhất 1 món.");
      return;
    }
    void recalculate({ items: nextItems });
  };

  const handleConfirmOrder = async () => {
    if (isSubmitting || isRecalculating || placedOrder) return;
    setIsSubmitting(true);
    try {
      const res = await orderService.createDirectOrder({
        items: draft.items.map((item) => ({
          productId: item.product_id,
          quantity: item.quantity,
        })),
        addressId: draft.address.id,
        shippingService: draft.shipping_service,
        paymentMethod: mapPaymentMethodToBackend(draft.payment_method),
        voucherCode: draft.voucher_code || undefined,
        note: note.trim() || undefined,
      });

      if (!res.isSuccess || !res.data) {
        appToast.error(res.message || "Không thể đặt đơn hàng.");
        return;
      }

      const created = res.data;
      setPlacedOrder(created);
      onOrderPlaced?.(created);
      void Promise.all([
        queryClient.invalidateQueries({ queryKey: ["wallet-balance"] }),
        queryClient.invalidateQueries({ queryKey: ["wallet-history"] }),
        queryClient.invalidateQueries({ queryKey: ["my-order-history"] }),
      ]);
      emitRealtimeRefresh(["orders", "wallet", "restaurant", "admin"]);

      void aiAssistantService.trackOrderConfirmed({
        session_id: sessionId,
        order_id: created.orderId,
        total_amount: created.totalAmount,
      });

      if (draft.payment_method === "VnPay" && created.paymentUrl) {
        appToast.success("Đang chuyển hướng sang cổng thanh toán VNPay...");
        window.location.href = created.paymentUrl;
        return;
      }

      appToast.success(`Đặt đơn #${created.orderCode} thành công!`, {
        actionLabel: "Xem đơn hàng",
        onAction: () => navigate("/account?tab=orders"),
      });
    } catch (error) {
      appToast.error(getApiErrorMessage(error, "Đặt đơn thất bại. Vui lòng thử lại."));
    } finally {
      setIsSubmitting(false);
    }
  };

  if (placedOrder) {
    return (
      <div className="mt-2.5 rounded-2xl border border-emerald-200 bg-emerald-50/90 p-3.5 text-slate-800">
        <div className="flex items-start gap-2.5">
          <CheckCircle2 className="mt-0.5 h-5 w-5 shrink-0 text-emerald-600" />
          <div className="min-w-0 flex-1">
            <p className="text-[13.5px] font-bold text-emerald-900">
              Đặt hàng thành công! #{placedOrder.orderCode}
            </p>
            <p className="mt-0.5 text-[12px] text-emerald-800">
              Quán: <span className="font-semibold">{draft.restaurant_name}</span> · Tổng:{" "}
              <span className="font-bold">{formatVnd(placedOrder.totalAmount)}</span>
            </p>
            <div className="mt-2.5 flex flex-wrap gap-2">
              <button
                type="button"
                onClick={() => navigate("/account?tab=orders")}
                className="rounded-lg bg-emerald-600 px-3 py-1.5 text-[12px] font-semibold text-white transition hover:bg-emerald-700"
              >
                Theo dõi đơn hàng
              </button>
              {placedOrder.paymentUrl && (
                <a
                  href={placedOrder.paymentUrl}
                  className="rounded-lg border border-emerald-600 bg-white px-3 py-1.5 text-[12px] font-semibold text-emerald-700 transition hover:bg-emerald-50"
                >
                  Thanh toán VNPay ngay
                </a>
              )}
            </div>
          </div>
        </div>
      </div>
    );
  }

  const eligibleVouchers = draft.available_vouchers.filter((v) => v.is_eligible);
  const isWalletInsufficient =
    draft.payment_method === "Wallet" &&
    walletBalance !== null &&
    walletBalance < draft.total_amount;

  return (
    <div className="relative mt-2.5 overflow-hidden rounded-2xl border border-orange-200 bg-white shadow-sm">
      {isRecalculating && (
        <div className="absolute inset-0 z-10 flex items-center justify-center bg-white/70 backdrop-blur-[1px]">
          <div className="flex items-center gap-2 rounded-full bg-slate-900 px-3 py-1.5 text-xs font-medium text-white shadow">
            <Loader2 className="h-3.5 w-3.5 animate-spin" />
            Đang cập nhật giá...
          </div>
        </div>
      )}

      {/* Header */}
      <div className="flex items-center justify-between gap-2 border-b border-orange-100 bg-gradient-to-r from-orange-50 to-amber-50 px-3.5 py-2.5">
        <div className="min-w-0">
          <div className="flex items-center gap-1.5 text-[12.5px] font-bold text-slate-900">
            <Store size={14} className="shrink-0 text-[#E8441A]" />
            <span className="truncate">{draft.restaurant_name}</span>
          </div>
          <div className="mt-0.5 flex items-center gap-2 text-[11px] text-slate-500">
            <span className="inline-flex items-center gap-0.5">
              <MapPin size={10} />
              {draft.distance_km.toFixed(1)} km
            </span>
            <span className="inline-flex items-center gap-0.5">
              <Clock size={10} />
              ~{draft.estimated_minutes} phút
            </span>
          </div>
        </div>
        <span className="shrink-0 rounded-full bg-[#E8441A]/10 px-2 py-0.5 text-[10.5px] font-semibold text-[#E8441A]">
          Đơn nháp AI
        </span>
      </div>

      {/* Items */}
      <div className="divide-y divide-slate-100 px-3.5 py-2">
        {draft.items.map((item) => (
          <div key={item.product_id} className="flex items-center gap-2.5 py-2">
            <img
              src={getImageUrl(item.product_image)}
              alt={item.product_name}
              className="h-10 w-10 shrink-0 rounded-lg border border-slate-100 object-cover"
              onError={(e) => {
                e.currentTarget.src = "/placeholder-food.png";
              }}
            />
            <div className="min-w-0 flex-1">
              <p className="truncate text-[12.5px] font-semibold text-slate-900">
                {item.product_name}
              </p>
              <p className="text-[11.5px] text-slate-500">
                {formatVnd(item.unit_price)} × {item.quantity} ={" "}
                <span className="font-semibold text-slate-800">{formatVnd(item.line_total)}</span>
              </p>
            </div>

            <div className="flex shrink-0 items-center gap-1">
              <button
                type="button"
                aria-label="Giảm số lượng"
                onClick={() => handleQuantityChange(item.product_id, -1)}
                className="flex h-6 w-6 items-center justify-center rounded-md border border-slate-200 text-slate-600 hover:bg-slate-100"
              >
                {item.quantity === 1 && draft.items.length > 1 ? (
                  <Trash2 size={12} className="text-red-500" />
                ) : (
                  <Minus size={12} />
                )}
              </button>
              <span className="w-5 text-center text-[12px] font-bold text-slate-900">
                {item.quantity}
              </span>
              <button
                type="button"
                aria-label="Tăng số lượng"
                onClick={() => handleQuantityChange(item.product_id, 1)}
                className="flex h-6 w-6 items-center justify-center rounded-md border border-slate-200 text-slate-600 hover:bg-slate-100"
              >
                <Plus size={12} />
              </button>
            </div>
          </div>
        ))}
      </div>

      {/* Controls: Address, Shipping, Voucher, Payment, Note */}
      <div className="space-y-2 border-t border-slate-100 bg-slate-50/70 px-3.5 py-2.5 text-[11.5px]">
        {/* Address */}
        <div>
          <label className="mb-1 flex items-center gap-1 font-semibold text-slate-600">
            <MapPin size={12} className="text-[#E8441A]" />
            Giao đến
          </label>
          {addresses.length > 1 ? (
            <select
              value={draft.address.id}
              onChange={(e) => void recalculate({ address_id: e.target.value })}
              className="w-full rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-[11.5px] text-slate-800 focus:border-[#E8441A] focus:outline-none"
            >
              {addresses.map((addr) => (
                <option key={addr.id} value={addr.id}>
                  {addr.label ? `[${addr.label}] ` : ""}
                  {addr.fullAddress}
                </option>
              ))}
            </select>
          ) : (
            <p className="rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-slate-700">
              {draft.address.label ? `[${draft.address.label}] ` : ""}
              {draft.address.full_address}
            </p>
          )}
        </div>

        {/* Shipping & Payment toggles */}
        <div className="grid grid-cols-2 gap-2">
          <div>
            <span className="mb-1 flex items-center gap-1 font-semibold text-slate-600">
              <Truck size={12} className="text-[#E8441A]" />
              Giao hàng
            </span>
            <div className="grid grid-cols-2 gap-1 rounded-lg bg-slate-200/70 p-0.5">
              {(["Standard", "Express"] as AiShippingService[]).map((svc) => (
                <button
                  key={svc}
                  type="button"
                  onClick={() => {
                    if (draft.shipping_service !== svc) {
                      void recalculate({ shipping_service: svc });
                    }
                  }}
                  className={`rounded-md py-1 text-[11px] font-semibold transition ${
                    draft.shipping_service === svc
                      ? "bg-white text-[#E8441A] shadow-xs"
                      : "text-slate-600 hover:text-slate-900"
                  }`}
                >
                  {svc === "Standard" ? "Tiêu chuẩn" : "Hỏa tốc"}
                </button>
              ))}
            </div>
          </div>

          <div>
            <span className="mb-1 flex items-center gap-1 font-semibold text-slate-600">
              <CreditCard size={12} className="text-[#E8441A]" />
              Thanh toán
            </span>
            <div className="grid grid-cols-3 gap-1 rounded-lg bg-slate-200/70 p-0.5">
              {(["Cash", "VnPay", "Wallet"] as AiPaymentMethod[]).map((method) => (
                <button
                  key={method}
                  type="button"
                  onClick={() => {
                    if (draft.payment_method !== method) {
                      setDraft((prev) => ({ ...prev, payment_method: method }));
                      void recalculate({ payment_method: method });
                    }
                  }}
                  className={`rounded-md py-1 text-[10.5px] font-semibold transition ${
                    draft.payment_method === method
                      ? "bg-white text-[#E8441A] shadow-xs"
                      : "text-slate-600 hover:text-slate-900"
                  }`}
                >
                  {method === "Cash" ? "COD" : method === "VnPay" ? "VNPay" : "Ví"}
                </button>
              ))}
            </div>
          </div>
        </div>

        {draft.payment_method === "Wallet" && walletBalance !== null && (
          <div
            className={`flex items-center justify-between rounded-lg border px-2.5 py-1.5 text-[11px] ${
              isWalletInsufficient
                ? "border-red-200 bg-red-50 text-red-700"
                : "border-emerald-200 bg-emerald-50 text-emerald-800"
            }`}
          >
            <span className="inline-flex items-center gap-1 font-semibold">
              <Wallet size={12} />
              Số dư ví: {formatVnd(walletBalance)}
            </span>
            <span>
              {isWalletInsufficient
                ? `Thiếu ${formatVnd(draft.total_amount - walletBalance)}`
                : "Đủ thanh toán"}
            </span>
          </div>
        )}

        {/* Voucher selector */}
        {eligibleVouchers.length > 0 && (
          <div>
            <label className="mb-1 flex items-center gap-1 font-semibold text-slate-600">
              <Tag size={12} className="text-emerald-600" />
              Mã giảm giá
            </label>
            <select
              value={draft.voucher_code || ""}
              onChange={(e) =>
                void recalculate({
                  voucher_code: e.target.value || null,
                  auto_best_voucher: false,
                })
              }
              className="w-full rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-[11.5px] text-slate-800 focus:border-[#E8441A] focus:outline-none"
            >
              <option value="">Không dùng mã</option>
              {eligibleVouchers.map((v) => (
                <option key={v.code} value={v.code}>
                  {v.code} — Giảm {formatVnd(v.estimated_total_discount)}
                  {v.title ? ` (${v.title})` : ""}
                </option>
              ))}
            </select>
          </div>
        )}

        {/* Note */}
        <input
          type="text"
          value={note}
          onChange={(e) => setNote(e.target.value)}
          placeholder="Ghi chú cho quán (vd: ít cơm, không hành)..."
          className="w-full rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-[11.5px] text-slate-800 placeholder:text-slate-400 focus:border-[#E8441A] focus:outline-none"
        />

        {warnings.length > 0 && (
          <div className="rounded-lg border border-amber-200 bg-amber-50 px-2.5 py-1.5 text-[11px] text-amber-800">
            {warnings.map((w, idx) => (
              <p key={idx}>• {w}</p>
            ))}
          </div>
        )}
      </div>

      {/* Pricing Summary & Confirm CTA */}
      <div className="border-t border-slate-200 px-3.5 py-3">
        <div className="space-y-1 text-[12px] text-slate-600">
          <div className="flex justify-between">
            <span>Tạm tính</span>
            <span className="font-medium text-slate-800">{formatVnd(draft.subtotal)}</span>
          </div>
          <div className="flex justify-between">
            <span>Phí giao hàng</span>
            <span className="font-medium text-slate-800">{formatVnd(draft.shipping_fee)}</span>
          </div>
          {draft.total_discount_amount > 0 && (
            <div className="flex justify-between text-emerald-600">
              <span>Giảm giá {draft.voucher_code ? `(${draft.voucher_code})` : ""}</span>
              <span className="font-semibold">-{formatVnd(draft.total_discount_amount)}</span>
            </div>
          )}
          <div className="flex items-center justify-between border-t border-slate-100 pt-1.5 text-[13.5px] font-bold text-slate-900">
            <span>Tổng thanh toán</span>
            <span className="text-[#E8441A]">{formatVnd(draft.total_amount)}</span>
          </div>
        </div>

        <button
          type="button"
          disabled={isSubmitting || isRecalculating || isWalletInsufficient}
          onClick={handleConfirmOrder}
          className="mt-3 flex w-full items-center justify-center gap-2 rounded-xl bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-4 py-2.5 text-[13px] font-bold text-white shadow-sm transition hover:brightness-105 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {isSubmitting ? (
            <>
              <Loader2 size={15} className="animate-spin" />
              Đang tạo đơn hàng...
            </>
          ) : isWalletInsufficient ? (
            <>
              <Wallet size={15} />
              Số dư ví không đủ
            </>
          ) : draft.payment_method === "Wallet" ? (
            <>
              <Wallet size={15} />
              Xác nhận & Thanh toán bằng Ví
            </>
          ) : draft.payment_method === "VnPay" ? (
            <>
              <CreditCard size={15} />
              Xác nhận & Thanh toán VNPay
            </>
          ) : (
            <>
              <ShoppingBag size={15} />
              Xác nhận đặt đơn (COD)
            </>
          )}
        </button>
      </div>
    </div>
  );
}
