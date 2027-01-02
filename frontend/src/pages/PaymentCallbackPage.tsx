import { useEffect, useState } from "react";
import { useSearchParams, useNavigate } from "react-router-dom";
import { CheckCircle2, XCircle, ArrowRight, RefreshCw, Clock, Loader2 } from "lucide-react";
import { api } from "@/services/api";
import { orderService } from "@/services/order.service";
import { emitRealtimeRefresh } from "@/services/realtimeSync";
import { appToast, getApiErrorMessage } from "@/utils/toast";

function parseOrderIdFromTxnRef(txnRef: string | null): string | null {
    if (!txnRef) return null;
    const idPart = txnRef.trim().split("_")[0];
    return idPart || null;
}

export function PaymentCallbackPage() {
    const [params] = useSearchParams();
    const navigate = useNavigate();
    const [loading, setLoading] = useState(true);
    const [isSuccess, setIsSuccess] = useState(false);
    const [isTopUp, setIsTopUp] = useState(false);
    const [orderId, setOrderId] = useState<string | null>(null);
    const [canRetry, setCanRetry] = useState(false);
    const [retrying, setRetrying] = useState(false);
    const [retryError, setRetryError] = useState("");
    const [message, setMessage] = useState("");

    const orderInfo = params.get("vnp_OrderInfo");
    const amount = Number(params.get("vnp_Amount") || 0) / 100;

    useEffect(() => {
        async function verify() {
            try {
                const { data } = await api.get(`/payment/vnpay-verify?${params.toString()}`);
                setIsTopUp(data.type === "topup");
                if (data.orderId) setOrderId(String(data.orderId));
                if (data.success) {
                    setIsSuccess(true);
                    setCanRetry(false);
                    setMessage(
                        data.type === "topup"
                            ? "Nạp tiền vào ví thành công!"
                            : "Giao dịch thanh toán thành công!"
                    );
                    emitRealtimeRefresh(["orders", "wallet", "restaurant", "admin"]);
                } else {
                    setIsSuccess(false);
                    setCanRetry(Boolean(data.canRetry) && data.type !== "topup");
                    setMessage(data.message || "Thanh toán không thành công.");
                    emitRealtimeRefresh(["orders", "wallet"]);
                }
            } catch (err: any) {
                const resData = err.response?.data;
                const topUpFlag = resData?.type === "topup";
                setIsTopUp(topUpFlag);
                setOrderId(resData?.orderId ? String(resData.orderId) : parseOrderIdFromTxnRef(params.get("vnp_TxnRef")));
                setCanRetry(Boolean(resData?.canRetry ?? !topUpFlag));
                setIsSuccess(false);
                setMessage(resData?.message || "Thanh toán VNPAY thất bại hoặc đã bị hủy.");
            } finally {
                setLoading(false);
            }
        }
        verify();
    }, [params]);

    const handleRetryPayment = async () => {
        if (!orderId || retrying) return;
        setRetrying(true);
        setRetryError("");
        try {
            const res = await orderService.retryVnPayPayment(orderId);
            if (!res.isSuccess || !res.data?.paymentUrl) {
                const errMsg = res.message || "Không thể tạo lại liên kết thanh toán VNPAY.";
                setRetryError(errMsg);
                setCanRetry(false);
                appToast.error(errMsg);
                return;
            }
            appToast.info("Đang chuyển hướng sang cổng thanh toán VNPAY...");
            window.location.href = res.data.paymentUrl;
        } catch (err) {
            const errMsg = getApiErrorMessage(err, "Không thể thanh toán lại đơn hàng này.");
            setRetryError(errMsg);
            setCanRetry(false);
            appToast.error(errMsg);
        } finally {
            setRetrying(false);
        }
    };

    if (loading) {
        return (
            <div className="flex min-h-[60vh] flex-col items-center justify-center">
                <div className="h-12 w-12 animate-spin rounded-full border-4 border-orange-500 border-t-transparent"></div>
                <p className="mt-4 font-medium text-slate-600">Đang kiểm tra kết quả giao dịch...</p>
            </div>
        );
    }

    return (
        <div className="mx-auto max-w-lg px-4 py-16">
            <div className="rounded-3xl border border-slate-100 bg-white p-8 text-center shadow-xl">
                {isSuccess ? (
                    <>
                        <CheckCircle2 className="mx-auto h-16 w-16 text-emerald-500" />
                        <h1 className="mt-4 text-2xl font-bold text-slate-900">Thanh toán thành công!</h1>
                        <p className="mt-2 text-slate-500">{orderInfo}</p>
                        <p className="mt-4 text-3xl font-extrabold text-[#fb6900]">
                            {new Intl.NumberFormat("vi-VN", { style: "currency", currency: "VND" }).format(amount)}
                        </p>
                    </>
                ) : (
                    <>
                        <XCircle className="mx-auto h-16 w-16 text-red-500" />
                        <h1 className="mt-4 text-2xl font-bold text-slate-900">Thanh toán thất bại</h1>
                        <p className="mt-2 text-slate-600">{message}</p>

                        {!isTopUp && canRetry && orderId && (
                            <div className="mt-4 rounded-2xl border border-amber-200 bg-amber-50 p-3.5 text-left text-xs leading-relaxed text-amber-900">
                                <div className="flex items-center gap-1.5 font-bold">
                                    <Clock className="h-4 w-4 shrink-0 text-amber-600" />
                                    Bạn có thể thanh toán lại trong vòng 15 phút
                                </div>
                                <p className="mt-1 text-amber-800">
                                    Đơn hàng chỉ được gửi sang nhà hàng sau khi thanh toán thành công. Hệ thống sẽ tự kiểm tra lại tình trạng mở cửa &amp; món ăn trước khi mở cổng VNPAY; nếu quá 15 phút đơn sẽ tự động hủy.
                                </p>
                            </div>
                        )}

                        {retryError && (
                            <div className="mt-4 rounded-2xl border border-red-200 bg-red-50 p-3.5 text-left text-xs font-medium text-red-700">
                                {retryError}
                            </div>
                        )}
                    </>
                )}

                <div className="mt-8 flex flex-col gap-3">
                    {!isSuccess && !isTopUp && canRetry && orderId && (
                        <button
                            type="button"
                            disabled={retrying}
                            onClick={handleRetryPayment}
                            className="flex w-full items-center justify-center gap-2 rounded-xl bg-[#fb6900] py-3.5 font-bold text-white transition hover:bg-[#e05d00] disabled:opacity-60"
                        >
                            {retrying ? (
                                <>
                                    <Loader2 className="h-4 w-4 animate-spin" />
                                    Đang kiểm tra món &amp; tạo link VNPAY...
                                </>
                            ) : (
                                <>
                                    <RefreshCw className="h-4 w-4" />
                                    Thanh toán lại qua VNPAY
                                </>
                            )}
                        </button>
                    )}

                    <button
                        type="button"
                        onClick={() => navigate(isTopUp ? "/account?tab=wallet" : "/account?tab=orders")}
                        className={`flex w-full items-center justify-center gap-2 rounded-xl py-3.5 font-bold transition ${
                            !isSuccess && !isTopUp && canRetry && orderId
                                ? "border border-orange-200 bg-orange-50 text-[#e05d00] hover:bg-orange-100"
                                : "bg-[#fb6900] text-white hover:bg-[#e05d00]"
                        }`}
                    >
                        {isTopUp ? "Xem số dư ví của bạn" : "Xem đơn hàng của bạn"} <ArrowRight className="h-4 w-4" />
                    </button>
                    <button
                        type="button"
                        onClick={() => navigate("/")}
                        className="w-full rounded-xl border border-slate-200 py-3 font-semibold text-slate-600 hover:bg-slate-50"
                    >
                        Về trang chủ
                    </button>
                </div>
            </div>
        </div>
    );
}
