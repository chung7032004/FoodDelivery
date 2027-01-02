import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  ArrowLeft,
  CheckCircle2,
  Clock3,
  MapPin,
  Percent,
  Tag,
  Ticket,
  Truck,
  Wallet,
  X,
} from "lucide-react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { Footer } from "@/components/layout/Footer";
import { HeaderNav } from "@/components/layout/header/HeaderNav";
import { addressService } from "@/services/address.service";
import { cartQueryKey, cartService } from "@/services/cart.service";
import {
  orderService,
  type CreatedOrder,
  type PaymentMethod,
  type ShippingService,
} from "@/services/order.service";
import { productService } from "@/services/product.service";
import {
  voucherService,
  type AvailableVoucher,
  type VoucherPreviewResponse,
} from "@/services/voucher.service";
import { walletService } from "@/services/wallet.service";
import { emitRealtimeRefresh } from "@/services/realtimeSync";
import { getImageUrl } from "@/utils/image";
import { appToast, getApiErrorMessage } from "@/utils/toast";

function formatVnd(value: number) {
  return value.toLocaleString("vi-VN") + "đ";
}

export function CheckoutPage() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const productId = searchParams.get("productId");
  const quantity = Math.max(1, Math.floor(Number(searchParams.get("quantity")) || 1));
  const requestedCartItemIds = searchParams.get("cartItemIds")?.split(",").filter(Boolean);
  const requestedModifierOptionIds = searchParams.get("modifierOptionIds")?.split(",").filter(Boolean) ?? [];
  const [addressId, setAddressId] = useState("");
  const [shippingService, setShippingService] = useState<ShippingService>("Standard");
  const [paymentMethod, setPaymentMethod] = useState<PaymentMethod>(0);
  const [note, setNote] = useState("");
  const [placedOrder, setPlacedOrder] = useState<CreatedOrder | null>(null);

  // Voucher state
  const [voucherInput, setVoucherInput] = useState("");
  const [appliedVoucher, setAppliedVoucher] = useState<VoucherPreviewResponse | null>(null);
  const [voucherPickerOpen, setVoucherPickerOpen] = useState(false);

  const cartQuery = useQuery({
    queryKey: cartQueryKey,
    queryFn: cartService.getCart,
    enabled: !productId,
  });
  const productQuery = useQuery({
    queryKey: ["product-detail", productId],
    queryFn: () => productService.getDetailById(productId!),
    enabled: Boolean(productId),
  });
  const walletQuery = useQuery({
    queryKey: ["wallet-balance"],
    queryFn: walletService.getBalance,
  });
  const walletBalance = walletQuery.data?.data?.balance ?? 0;
  const addressQuery = useQuery({
    queryKey: ["my-addresses"],
    queryFn: addressService.getMine,
  });

  const allCartItems = cartQuery.data?.data?.data ?? [];
  const selectedItems = requestedCartItemIds
    ? allCartItems.filter((item) => requestedCartItemIds.includes(item.id))
    : allCartItems;
  const product = productQuery.data?.data;
  const addresses = addressQuery.data?.data ?? [];
  const selectedAddress =
    addresses.find((address) => address.id === addressId) ??
    addresses.find((address) => address.isDefault) ??
    addresses[0];
  const restaurantIds = new Set(selectedItems.map((item) => item.restaurantId));
  const hasMixedRestaurants = restaurantIds.size > 1;
  const restaurantId =
    product?.restaurantId ?? (restaurantIds.size === 1 ? selectedItems[0]?.restaurantId : undefined);
  const buyNowSelectedModifiers = (product?.modifierGroups ?? [])
    .flatMap((g) => g.options.map((o) => ({ groupName: g.name, option: o })))
    .filter((entry) => requestedModifierOptionIds.includes(entry.option.id));
  const buyNowUnitPrice = product
    ? product.price + buyNowSelectedModifiers.reduce((sum, entry) => sum + entry.option.priceDelta, 0)
    : 0;
  const subtotal = product
    ? buyNowUnitPrice * quantity
    : selectedItems.reduce((sum, item) => sum + item.price * item.quantity, 0);

  const shippingFeeQuery = useQuery({
    queryKey: ["shipping-fee", selectedAddress?.id, restaurantId, subtotal, shippingService],
    queryFn: () => {
      if (!selectedAddress || !restaurantId) {
        throw new Error("Vui lòng chọn địa chỉ và sản phẩm từ cùng một nhà hàng.");
      }
      return orderService.calculateShippingFee(
        selectedAddress.id,
        restaurantId,
        subtotal,
        shippingService,
      );
    },
    enabled: Boolean(selectedAddress && restaurantId && subtotal > 0 && !hasMixedRestaurants),
  });
  const shippingEstimate = shippingFeeQuery.data?.isSuccess ? shippingFeeQuery.data.data : null;
  const shippingFeeError =
    shippingFeeQuery.data && !shippingFeeQuery.data.isSuccess ? shippingFeeQuery.data.message : null;
  const shippingFee = shippingEstimate?.shippingFee ?? 0;

  const availableVouchersQuery = useQuery({
    queryKey: ["available-vouchers", restaurantId, subtotal, shippingFee],
    queryFn: () => voucherService.getAvailableForCheckout(restaurantId!, subtotal, shippingFee),
    enabled: Boolean(restaurantId && subtotal > 0 && shippingEstimate && !hasMixedRestaurants),
  });
  const availableVouchers = availableVouchersQuery.data?.data ?? [];
  const eligibleCount = availableVouchers.filter((v) => v.isEligible).length;

  const previewVoucherMutation = useMutation({
    mutationFn: async (code: string) => {
      if (!restaurantId) throw new Error("Chưa xác định được nhà hàng.");
      const res = await voucherService.preview({
        code: code.trim(),
        restaurantId,
        subtotal,
        shippingFee,
      });
      if (!res.isSuccess || !res.data) {
        throw new Error(res.message ?? "Mã khuyến mãi không hợp lệ.");
      }
      return res.data;
    },
    onSuccess: (preview) => {
      setAppliedVoucher(preview);
      setVoucherInput(preview.code);
      setVoucherPickerOpen(false);
      appToast.success(
        `Đã áp dụng mã ${preview.code} — tiết kiệm ${formatVnd(preview.totalDiscountAmount)}!`,
      );
    },
    onError: (error: unknown) => {
      appToast.error(getApiErrorMessage(error, "Không thể áp dụng mã khuyến mãi."));
    },
  });

  // Revalidate applied voucher when shipping fee changes (e.g., switching Standard/Express or address)
  useEffect(() => {
    if (!appliedVoucher || !restaurantId || !shippingEstimate) return;
    let cancelled = false;
    voucherService
      .preview({
        code: appliedVoucher.code,
        restaurantId,
        subtotal,
        shippingFee: shippingEstimate.shippingFee,
      })
      .then((res) => {
        if (cancelled) return;
        if (res.isSuccess && res.data) {
          setAppliedVoucher(res.data);
        } else {
          setAppliedVoucher(null);
        }
      })
      .catch(() => {
        if (!cancelled) setAppliedVoucher(null);
      });
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [shippingEstimate?.shippingFee, subtotal, restaurantId]);

  const foodDiscount = appliedVoucher?.foodDiscountAmount ?? 0;
  const shippingDiscount = appliedVoucher?.shippingDiscountAmount ?? 0;
  const platformFee = shippingEstimate?.platformFee ?? 0;
  const total = Math.max(0, subtotal - foodDiscount + (shippingFee - shippingDiscount) + platformFee);

  const placeOrderMutation = useMutation({
    mutationFn: () => {
      if (!selectedAddress || !shippingEstimate) {
        throw new Error("Vui lòng chọn địa chỉ và chờ tính phí giao hàng.");
      }
      if (productId) {
        return orderService.buyNow({
          productId,
          quantity,
          modifierOptionIds:
            requestedModifierOptionIds.length > 0 ? requestedModifierOptionIds : undefined,
          addressId: selectedAddress.id,
          shippingService,
          paymentMethod,
          voucherCode: appliedVoucher?.code,
          note: note.trim() || undefined,
        });
      }
      return orderService.checkout({
        addressId: selectedAddress.id,
        cartItemIds: selectedItems.map((item) => item.id),
        shippingService,
        paymentMethod,
        voucherCode: appliedVoucher?.code,
        note: note.trim() || undefined,
      });
    },
    onSuccess: async (result) => {
      if (!result.isSuccess || !result.data) {
        appToast.error(result.message ?? "Không thể tạo đơn hàng. Vui lòng thử lại.");
        return;
      }
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: cartQueryKey }),
        queryClient.invalidateQueries({ queryKey: ["my-order-history"] }),
        queryClient.invalidateQueries({ queryKey: ["available-vouchers"] }),
        queryClient.invalidateQueries({ queryKey: ["wallet-balance"] }),
        queryClient.invalidateQueries({ queryKey: ["wallet-history"] }),
      ]);
      emitRealtimeRefresh(["orders", "wallet", "restaurant", "admin"]);
      if (result.data.paymentUrl) {
        appToast.info("Đang chuyển hướng tới cổng thanh toán VNPAY...", {
          title: "Thanh toán VNPAY",
        });
        window.location.href = result.data.paymentUrl;
        return;
      }
      setPlacedOrder(result.data);
      appToast.success(`Đặt hàng thành công: ${result.data.orderCode}`);
    },
    onError: (error: unknown) =>
      appToast.error(getApiErrorMessage(error, "Không thể tạo đơn hàng. Vui lòng thử lại.")),
  });

  const isLoading = productId ? productQuery.isPending : cartQuery.isPending;
  const hasItems = productId ? Boolean(product) : selectedItems.length > 0;
  const dataFailed = productId
    ? productQuery.isError || (productQuery.data !== undefined && !productQuery.data.isSuccess)
    : cartQuery.isError || (cartQuery.data !== undefined && !cartQuery.data.isSuccess);
  const isWalletInsufficient = paymentMethod === 4 && walletBalance < total;
  const canPlaceOrder = Boolean(
    hasItems &&
      selectedAddress &&
      !hasMixedRestaurants &&
      shippingEstimate &&
      !shippingFeeQuery.isPending &&
      !placeOrderMutation.isPending &&
      !isWalletInsufficient &&
      (productId ? product?.isAvailable : true),
  );

  return (
    <div className="flex min-h-screen flex-col bg-background text-slate-900">
      <HeaderNav />
      <main className="mx-auto w-full max-w-5xl flex-1 px-5 py-10 lg:px-8">
        <Link
          to={productId ? `/product/${productId}` : "/cart"}
          className="inline-flex items-center gap-2 text-sm text-slate-500 hover:text-[#fb6900]"
        >
          <ArrowLeft size={16} /> Quay lại
        </Link>
        <h1 className="mt-5 font-display text-3xl font-bold">Xác nhận đơn hàng</h1>
        <p className="mb-8 mt-2 text-slate-500">
          Kiểm tra lại món, áp dụng mã khuyến mãi và chọn cách giao hàng trước khi đặt.
        </p>

        {placedOrder ? (
          <section
            role="status"
            className="rounded-2xl border border-emerald-200 bg-emerald-50 p-6 text-emerald-900"
          >
            <CheckCircle2 size={32} className="text-emerald-600" />
            <h2 className="mt-3 text-xl font-semibold">Đặt hàng thành công</h2>
            <p className="mt-2">Mã đơn: {placedOrder.orderCode}</p>
            <p className="mt-1">
              Tiền món: {formatVnd(placedOrder.subtotal)} · Phí giao hàng:{" "}
              {formatVnd(placedOrder.shippingFee)}
              {(placedOrder.platformFee ?? 0) > 0 && ` · Phí nền tảng: ${formatVnd(placedOrder.platformFee ?? 0)}`}
            </p>
            {placedOrder.voucherCode && (
              <p className="mt-1 text-sm font-medium text-emerald-800">
                Mã ưu đãi {placedOrder.voucherCode}: -
                {formatVnd(
                  (placedOrder.foodDiscountAmount ?? 0) + (placedOrder.shippingDiscountAmount ?? 0),
                )}
              </p>
            )}
            <p className="mt-1 font-semibold">
              Tổng thanh toán: {formatVnd(placedOrder.totalAmount)}
            </p>
            <p className="mt-1">
              Dự kiến giao: {new Date(placedOrder.estimatedDeliveryTime).toLocaleString("vi-VN")}
            </p>
            <button
              onClick={() => navigate("/account?tab=orders")}
              className="mt-5 rounded-xl bg-[#fb6900] px-5 py-2.5 font-semibold text-white hover:bg-[#e35f00]"
            >
              Xem đơn hàng
            </button>
          </section>
        ) : isLoading || addressQuery.isPending ? (
          <p className="py-16 text-center text-slate-500">Đang tải thông tin đơn hàng...</p>
        ) : dataFailed ? (
          <p role="alert" className="border-y border-red-200 py-5 text-red-600">
            {productQuery.data?.message ??
              cartQuery.data?.message ??
              "Không thể tải thông tin đơn hàng. Vui lòng thử lại."}
          </p>
        ) : !hasItems ? (
          <div className="border-y border-slate-200 py-12 text-center">
            <p className="text-slate-600">Không tìm thấy sản phẩm đã chọn để thanh toán.</p>
            <Link
              to="/cart"
              className="mt-4 inline-flex font-semibold text-[#fb6900] hover:underline"
            >
              Quay lại giỏ hàng
            </Link>
          </div>
        ) : (
          <div className="grid gap-8 lg:grid-cols-[1fr_360px]">
            <div className="space-y-7">
              {/* Địa chỉ */}
              <section>
                <h2 className="flex items-center gap-2 text-lg font-semibold">
                  <MapPin size={19} /> Địa chỉ giao hàng
                </h2>
                {addressQuery.isError || (addressQuery.data && !addressQuery.data.isSuccess) ? (
                  <p role="alert" className="mt-3 text-sm text-red-600">
                    {addressQuery.data?.message ?? "Không thể tải địa chỉ giao hàng. Vui lòng thử lại."}
                  </p>
                ) : addresses.length === 0 ? (
                  <div className="mt-3 rounded-xl border border-amber-200 bg-amber-50 p-4 text-sm text-slate-700">
                    <p>Bạn chưa có địa chỉ giao hàng.</p>
                    <Link
                      to="/account?tab=addresses"
                      className="mt-2 inline-flex font-semibold text-[#fb6900] hover:underline"
                    >
                      Thêm địa chỉ
                    </Link>
                  </div>
                ) : (
                  <fieldset className="mt-3 space-y-2">
                    <legend className="sr-only">Chọn địa chỉ giao hàng</legend>
                    {addresses.map((address) => (
                      <label
                        key={address.id}
                        className={`block cursor-pointer rounded-xl border bg-white p-4 transition-colors ${
                          selectedAddress?.id === address.id
                            ? "border-[#fb6900] bg-[#fb6900]/5"
                            : "border-slate-200 hover:border-slate-300"
                        }`}
                      >
                        <span className="flex items-start gap-3">
                          <input
                            type="radio"
                            name="deliveryAddress"
                            checked={selectedAddress?.id === address.id}
                            onChange={() => setAddressId(address.id)}
                            className="mt-1 accent-[#fb6900]"
                          />
                          <span className="min-w-0 text-sm">
                            <span className="font-semibold">
                              {address.label || "Địa chỉ"}
                              {address.isDefault ? " · Mặc định" : ""}
                            </span>
                            <span className="mt-1 block text-slate-600">{address.fullAddress}</span>
                            <span className="mt-1 block text-slate-500">
                              {address.receiverName} · {address.phoneNumber}
                            </span>
                          </span>
                        </span>
                      </label>
                    ))}
                    <Link
                      to="/account?tab=addresses"
                      className="inline-flex text-sm font-medium text-[#fb6900] hover:underline"
                    >
                      Quản lý địa chỉ
                    </Link>
                  </fieldset>
                )}
              </section>

              {/* Kiểu giao hàng */}
              <section>
                <h2 className="flex items-center gap-2 text-lg font-semibold">
                  <Truck size={19} /> Kiểu giao hàng
                </h2>
                <fieldset className="mt-3 grid gap-3 sm:grid-cols-2">
                  <legend className="sr-only">Chọn kiểu giao hàng</legend>
                  {([
                    { value: "Standard", label: "Giao tiêu chuẩn", description: "Phí giao hàng tiết kiệm" },
                    { value: "Express", label: "Giao nhanh", description: "Ưu tiên giao hàng" },
                  ] as const).map((option) => (
                    <label
                      key={option.value}
                      className={`cursor-pointer rounded-xl border bg-white p-4 transition-colors ${
                        shippingService === option.value
                          ? "border-[#fb6900] bg-[#fb6900]/5"
                          : "border-slate-200 hover:border-slate-300"
                      }`}
                    >
                      <span className="flex items-start gap-3">
                        <input
                          type="radio"
                          name="shippingService"
                          value={option.value}
                          checked={shippingService === option.value}
                          onChange={() => setShippingService(option.value)}
                          className="mt-1 accent-[#fb6900]"
                        />
                        <span>
                          <span className="block font-semibold">{option.label}</span>
                          <span className="mt-1 block text-sm text-slate-500">
                            {option.description}
                          </span>
                          {shippingService === option.value && shippingEstimate && (
                            <span className="mt-2 block text-sm text-slate-600">
                              {formatVnd(shippingEstimate.shippingFee)} · khoảng{" "}
                              {shippingEstimate.estimatedMinutes} phút
                            </span>
                          )}
                        </span>
                      </span>
                    </label>
                  ))}
                </fieldset>
                {shippingFeeQuery.isPending && (
                  <p className="mt-3 text-sm text-slate-500">Đang tính phí giao hàng...</p>
                )}
                {(shippingFeeQuery.isError || shippingFeeError) && (
                  <p role="alert" className="mt-3 text-sm text-red-600">
                    {shippingFeeError || "Không thể tính phí giao hàng. Vui lòng thử lại."}
                  </p>
                )}
                {shippingEstimate && (
                  <p className="mt-2 flex items-center gap-1.5 text-sm text-slate-500">
                    <Clock3 size={15} /> Khoảng {shippingEstimate.estimatedMinutes} phút ·{" "}
                    {shippingEstimate.distance.toFixed(1)} km
                  </p>
                )}
              </section>

              {/* Mã khuyến mãi */}
              <section className="rounded-2xl border border-slate-200 bg-white p-5">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h2 className="flex items-center gap-2 text-lg font-semibold">
                    <Ticket size={19} className="text-brand" /> Mã khuyến mãi
                  </h2>
                  {availableVouchers.length > 0 && (
                    <button
                      type="button"
                      onClick={() => setVoucherPickerOpen(true)}
                      className="inline-flex items-center gap-1.5 rounded-lg bg-orange-50 px-3 py-1.5 text-xs font-bold text-orange-700 transition hover:bg-orange-100"
                    >
                      <Tag size={13} />
                      Chọn mã ưu đãi ({eligibleCount} khả dụng)
                    </button>
                  )}
                </div>

                {appliedVoucher ? (
                  <div className="mt-3 flex items-center justify-between gap-3 rounded-xl border border-emerald-200 bg-emerald-50/70 px-4 py-3">
                    <div className="min-w-0">
                      <div className="flex items-center gap-2">
                        <span className="rounded-md bg-emerald-600 px-2 py-0.5 font-mono text-xs font-bold text-white">
                          {appliedVoucher.code}
                        </span>
                        <span className="truncate text-sm font-semibold text-emerald-900">
                          {appliedVoucher.title}
                        </span>
                      </div>
                      <p className="mt-1 text-xs font-medium text-emerald-700">
                        Tiết kiệm {formatVnd(appliedVoucher.totalDiscountAmount)} cho đơn này
                      </p>
                    </div>
                    <button
                      type="button"
                      onClick={() => {
                        setAppliedVoucher(null);
                        setVoucherInput("");
                      }}
                      aria-label="Gỡ mã khuyến mãi"
                      className="rounded-lg p-1.5 text-emerald-700 transition hover:bg-emerald-100"
                    >
                      <X size={16} />
                    </button>
                  </div>
                ) : (
                  <form
                    className="mt-3 flex gap-2"
                    onSubmit={(event) => {
                      event.preventDefault();
                      if (!voucherInput.trim()) return;
                      previewVoucherMutation.mutate(voucherInput);
                    }}
                  >
                    <input
                      type="text"
                      value={voucherInput}
                      onChange={(e) => setVoucherInput(e.target.value.toUpperCase())}
                      placeholder="Nhập mã khuyến mãi (VD: WELCOME30)"
                      className="h-11 flex-1 rounded-xl border border-slate-200 bg-slate-50/60 px-3.5 font-mono text-sm uppercase outline-none transition focus:border-brand focus:bg-white"
                    />
                    <button
                      type="submit"
                      disabled={
                        !voucherInput.trim() ||
                        !shippingEstimate ||
                        previewVoucherMutation.isPending
                      }
                      className="h-11 shrink-0 rounded-xl bg-slate-900 px-4 text-sm font-bold text-white transition hover:bg-brand disabled:cursor-not-allowed disabled:opacity-40"
                    >
                      {previewVoucherMutation.isPending ? "Đang kiểm tra..." : "Áp dụng"}
                    </button>
                  </form>
                )}
              </section>

              {/* Phương thức thanh toán */}
              <section>
                <h2 className="mb-3 flex items-center gap-2 text-lg font-semibold">
                  <Truck size={19} /> Phương thức thanh toán
                </h2>
                <div className="space-y-3">
                  <label
                    onClick={() => setPaymentMethod(0)}
                    className={`flex cursor-pointer items-start gap-3 rounded-2xl border bg-white p-4 transition-all ${
                      paymentMethod === 0
                        ? "border-[#fb6900] bg-orange-50/40"
                        : "border-slate-200 hover:bg-slate-50"
                    }`}
                  >
                    <input
                      type="radio"
                      name="paymentMethod"
                      checked={paymentMethod === 0}
                      onChange={() => setPaymentMethod(0)}
                      className="mt-1 accent-[#fb6900]"
                    />
                    <span>
                      <span className="block font-semibold">Thanh toán khi nhận hàng (COD)</span>
                      <span className="mt-1 block text-sm text-slate-500">
                        Thanh toán bằng tiền mặt khi shipper giao món.
                      </span>
                    </span>
                  </label>

                  <label
                    onClick={() => setPaymentMethod(3)}
                    className={`flex cursor-pointer items-start gap-3 rounded-2xl border bg-white p-4 transition-all ${
                      paymentMethod === 3
                        ? "border-[#fb6900] bg-orange-50/40"
                        : "border-slate-200 hover:bg-slate-50"
                    }`}
                  >
                    <input
                      type="radio"
                      name="paymentMethod"
                      checked={paymentMethod === 3}
                      onChange={() => setPaymentMethod(3)}
                      className="mt-1 accent-[#fb6900]"
                    />
                    <span>
                      <span className="flex items-center gap-2 font-semibold">
                        Thanh toán qua VNPAY
                        <span className="rounded bg-blue-100 px-2 py-0.5 text-xs font-bold text-blue-700">
                          QR / Thẻ ATM
                        </span>
                      </span>
                      <span className="mt-1 block text-sm text-slate-500">
                        Quét mã VNPAY-QR hoặc thẻ ATM / Internet Banking nội địa.
                      </span>
                    </span>
                  </label>

                  <label
                    onClick={() => setPaymentMethod(4)}
                    className={`flex cursor-pointer items-start gap-3 rounded-2xl border bg-white p-4 transition-all ${
                      paymentMethod === 4
                        ? "border-[#fb6900] bg-orange-50/40"
                        : "border-slate-200 hover:bg-slate-50"
                    }`}
                  >
                    <input
                      type="radio"
                      name="paymentMethod"
                      checked={paymentMethod === 4}
                      onChange={() => setPaymentMethod(4)}
                      className="mt-1 accent-[#fb6900]"
                    />
                    <span className="min-w-0 flex-1">
                      <span className="flex flex-wrap items-center gap-2 font-semibold">
                        <Wallet size={16} className="text-emerald-600" />
                        Thanh toán bằng Ví nội bộ
                        <span
                          className={`rounded px-2 py-0.5 text-xs font-bold ${
                            walletBalance >= total
                              ? "bg-emerald-100 text-emerald-700"
                              : "bg-amber-100 text-amber-700"
                          }`}
                        >
                          Số dư: {formatVnd(walletBalance)}
                        </span>
                      </span>
                      <span className="mt-1 block text-sm text-slate-500">
                        Trừ trực tiếp từ số dư ví EatRush và hoàn tiền tức thì nếu đơn bị hủy.
                      </span>
                      {paymentMethod === 4 && walletBalance < total && (
                        <span className="mt-1.5 block text-xs font-semibold text-red-600">
                          Số dư ví chưa đủ (thiếu {formatVnd(total - walletBalance)}). Vui lòng chọn COD hoặc VNPAY.
                        </span>
                      )}
                    </span>
                  </label>
                </div>
              </section>

              {/* Ghi chú */}
              <section>
                <label htmlFor="checkout-note" className="block text-lg font-semibold">
                  Ghi chú cho nhà hàng
                </label>
                <textarea
                  id="checkout-note"
                  value={note}
                  onChange={(event) => setNote(event.target.value)}
                  rows={3}
                  maxLength={500}
                  placeholder="Ví dụ: ít cay, gọi trước khi giao..."
                  className="mt-3 w-full resize-y rounded-xl border border-slate-300 bg-white px-3.5 py-2.5 text-sm outline-none focus:border-[#fb6900]"
                />
              </section>
            </div>

            {/* Sidebar tóm tắt đơn hàng */}
            <aside className="self-start rounded-2xl border border-slate-200 bg-white p-5 shadow-sm lg:sticky lg:top-24">
              <h2 className="text-lg font-semibold">Đơn hàng của bạn</h2>
              <div className="mt-4 max-h-64 space-y-4 overflow-y-auto">
                {product ? (
                  <div className="flex items-center gap-3">
                    <img
                      src={getImageUrl(
                        product.images.find((image) => image.isMain)?.imageUrl ??
                          product.images[0]?.imageUrl,
                      )}
                      alt={product.name}
                      className="h-14 w-14 rounded-lg object-cover"
                    />
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-sm font-medium">{product.name}</p>
                      {buyNowSelectedModifiers.length > 0 && (
                        <p className="mt-0.5 text-[11px] text-orange-700">
                          {buyNowSelectedModifiers.map((m) => m.option.name).join(" • ")}
                        </p>
                      )}
                      <p className="mt-1 text-xs text-slate-500">Số lượng: {quantity}</p>
                    </div>
                    <span className="text-sm font-semibold">{formatVnd(buyNowUnitPrice * quantity)}</span>
                  </div>
                ) : (
                  selectedItems.map((item) => (
                    <div key={item.id} className="flex items-center gap-3">
                      <img
                        src={getImageUrl(item.imageUrl)}
                        alt={item.productName}
                        className="h-14 w-14 rounded-lg object-cover"
                      />
                      <div className="min-w-0 flex-1">
                        <p className="truncate text-sm font-medium">{item.productName}</p>
                        {item.modifiers && item.modifiers.length > 0 && (
                          <p className="mt-0.5 text-[11px] text-orange-700">
                            {item.modifiers.map((m) => m.optionName).join(" • ")}
                          </p>
                        )}
                        <p className="mt-1 text-xs text-slate-500">Số lượng: {item.quantity}</p>
                      </div>
                      <span className="text-sm font-semibold">
                        {formatVnd(item.price * item.quantity)}
                      </span>
                    </div>
                  ))
                )}
              </div>
              {hasMixedRestaurants && (
                <p role="alert" className="mt-4 text-sm text-red-600">
                  Vui lòng chọn món từ cùng một nhà hàng.
                </p>
              )}
              {!product?.isAvailable && productId && (
                <p role="alert" className="mt-4 text-sm text-red-600">
                  Món này hiện không khả dụng.
                </p>
              )}
              <div className="mt-5 space-y-2.5 border-t border-slate-200 pt-4 text-sm">
                <div className="flex justify-between gap-3 text-slate-600">
                  <span>Tạm tính</span>
                  <span>{formatVnd(subtotal)}</span>
                </div>
                <div className="flex justify-between gap-3 text-slate-600">
                  <span>Phí giao hàng</span>
                  <span>{shippingEstimate ? formatVnd(shippingFee) : "—"}</span>
                </div>
                {platformFee > 0 && (
                  <div className="flex justify-between gap-3 text-slate-600">
                    <span>Phí nền tảng</span>
                    <span>{formatVnd(platformFee)}</span>
                  </div>
                )}
                {foodDiscount > 0 && (
                  <div className="flex justify-between gap-3 font-medium text-emerald-600">
                    <span>Giảm tiền món ({appliedVoucher?.code})</span>
                    <span>-{formatVnd(foodDiscount)}</span>
                  </div>
                )}
                {shippingDiscount > 0 && (
                  <div className="flex justify-between gap-3 font-medium text-emerald-600">
                    <span>Giảm phí giao hàng ({appliedVoucher?.code})</span>
                    <span>-{formatVnd(shippingDiscount)}</span>
                  </div>
                )}
                <div className="flex justify-between gap-3 border-t border-slate-200 pt-3.5 text-base font-bold">
                  <span>Tổng cộng</span>
                  <span className="text-[#fb6900]">{formatVnd(total)}</span>
                </div>
              </div>
              <button
                disabled={!canPlaceOrder}
                onClick={() => placeOrderMutation.mutate()}
                className="mt-5 h-11 w-full rounded-xl bg-[#fb6900] font-semibold text-white transition-colors hover:bg-[#e35f00] disabled:cursor-not-allowed disabled:bg-slate-200 disabled:text-slate-500"
              >
                {placeOrderMutation.isPending
                  ? "Đang đặt hàng..."
                  : isWalletInsufficient
                    ? "Số dư ví không đủ"
                    : paymentMethod === 4
                      ? `Thanh toán bằng Ví (${formatVnd(total)})`
                      : "Đặt hàng"}
              </button>
            </aside>
          </div>
        )}
      </main>
      <Footer />

      {/* Modal chọn mã ưu đãi */}
      {voucherPickerOpen && (
        <VoucherPickerModal
          vouchers={availableVouchers}
          selectedCode={appliedVoucher?.code ?? null}
          isApplying={previewVoucherMutation.isPending}
          onSelect={(code) => previewVoucherMutation.mutate(code)}
          onClose={() => setVoucherPickerOpen(false)}
        />
      )}
    </div>
  );
}

function VoucherPickerModal({
  vouchers,
  selectedCode,
  isApplying,
  onSelect,
  onClose,
}: {
  vouchers: AvailableVoucher[];
  selectedCode: string | null;
  isApplying: boolean;
  onSelect: (code: string) => void;
  onClose: () => void;
}) {
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
      <button
        type="button"
        aria-label="Đóng chọn mã"
        onClick={onClose}
        className="fixed inset-0 bg-slate-950/50 backdrop-blur-xs"
      />
      <div
        role="dialog"
        aria-modal="true"
        className="relative flex max-h-[85vh] w-full max-w-lg flex-col overflow-hidden rounded-2xl bg-white shadow-2xl"
      >
        <div className="flex items-center justify-between border-b border-slate-100 px-5 py-4">
          <div>
            <h3 className="font-display text-base font-bold text-slate-900">
              Chọn mã khuyến mãi
            </h3>
            <p className="text-xs text-slate-500">
              Mỗi đơn hàng áp dụng 1 mã ưu đãi tốt nhất
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="rounded-lg p-1.5 text-slate-400 hover:bg-slate-100"
          >
            <X size={18} />
          </button>
        </div>

        <div className="space-y-3 overflow-y-auto p-5">
          {vouchers.length === 0 ? (
            <p className="py-8 text-center text-sm text-slate-500">
              Chưa có mã khuyến mãi nào cho nhà hàng này.
            </p>
          ) : (
            vouchers.map((voucher) => {
              const isSelected = selectedCode === voucher.code;
              return (
                <div
                  key={voucher.id}
                  className={`rounded-xl border p-4 transition ${
                    !voucher.isEligible
                      ? "border-slate-200 bg-slate-50 opacity-65"
                      : isSelected
                        ? "border-emerald-500 bg-emerald-50/40"
                        : "border-slate-200 bg-white hover:border-orange-300"
                  }`}
                >
                  <div className="flex items-start justify-between gap-3">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="inline-flex items-center gap-1 rounded-md bg-orange-100 px-2 py-0.5 font-mono text-xs font-bold text-orange-800">
                          <Percent size={11} />
                          {voucher.code}
                        </span>
                        <span className="rounded-full bg-slate-100 px-2 py-0.5 text-[10px] font-bold uppercase text-slate-600">
                          {voucher.scope === 0 ? "Toàn sàn" : "Nhà hàng"}
                        </span>
                      </div>
                      <p className="mt-1.5 text-sm font-bold text-slate-900">{voucher.title}</p>
                      {voucher.isEligible ? (
                        <p className="mt-1 text-xs font-semibold text-emerald-700">
                          Tiết kiệm {formatVnd(voucher.estimatedTotalDiscount)}
                        </p>
                      ) : (
                        <p className="mt-1 text-xs font-medium text-amber-700">
                          {voucher.ineligibleReason}
                        </p>
                      )}
                      <p className="mt-1 text-[11px] text-slate-400">
                        HSD: {new Date(voucher.endAt).toLocaleDateString("vi-VN")}
                      </p>
                    </div>

                    <button
                      type="button"
                      disabled={!voucher.isEligible || isApplying || isSelected}
                      onClick={() => onSelect(voucher.code)}
                      className={`shrink-0 rounded-xl px-3.5 py-2 text-xs font-bold transition ${
                        isSelected
                          ? "bg-emerald-600 text-white"
                          : voucher.isEligible
                            ? "bg-brand text-white hover:bg-brand-dark disabled:opacity-50"
                            : "cursor-not-allowed bg-slate-200 text-slate-500"
                      }`}
                    >
                      {isSelected ? "Đang dùng" : "Áp dụng"}
                    </button>
                  </div>
                </div>
              );
            })
          )}
        </div>
      </div>
    </div>
  );
}
