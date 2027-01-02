import { useCallback, useEffect, useState } from "react";
import {
  AlertTriangle,
  ArrowDownLeft,
  ArrowUpRight,
  Banknote,
  CheckCircle2,
  Landmark,
  Lock,
  Percent,
  RefreshCw,
  ShieldCheck,
  TrendingUp,
  Unlock,
  Wallet,
} from "lucide-react";
import { AdminLayout } from "./AdminLayout";
import {
  LoadingState,
  PageHeader,
  Panel,
  StatCard,
} from "@/components/admin/AdminUI";
import { financeService } from "@/services/finance.service";
import { useRealtimeRefresh } from "@/services/realtimeSync";
import type {
  OrderSettlementDto,
  PlatformFinanceSummaryDto,
  PlatformTransactionDto,
  ShipperCodDebtItemDto,
} from "@/types/finance";
import type { WalletTopUpDto, WithdrawalRequestDto } from "@/types/wallet";
import { appToast, getApiErrorMessage } from "@/utils/toast";

function formatVnd(amount: number): string {
  return `${new Intl.NumberFormat("vi-VN").format(Math.round(amount))}đ`;
}

function formatDateTime(iso: string): string {
  return new Date(iso).toLocaleString("vi-VN", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
}

const TRANSACTION_TYPE_META: Record<string, { label: string; tone: string }> = {
  RestaurantCommission: {
    label: "Hoa hồng quán",
    tone: "bg-emerald-50 text-emerald-700 border-emerald-200",
  },
  ShipperCommission: {
    label: "Chiết khấu ship",
    tone: "bg-sky-50 text-sky-700 border-sky-200",
  },
  PlatformFee: {
    label: "Phí nền tảng",
    tone: "bg-indigo-50 text-indigo-700 border-indigo-200",
  },
  VoucherSubsidy: {
    label: "Trợ giá voucher",
    tone: "bg-amber-50 text-amber-700 border-amber-200",
  },
  AdminWithdraw: {
    label: "Admin rút quỹ",
    tone: "bg-rose-50 text-rose-700 border-rose-200",
  },
  AdminAdjustment: {
    label: "Điều chỉnh quỹ",
    tone: "bg-slate-100 text-slate-700 border-slate-200",
  },
};

export default function AdminFinancePage() {
  const [summary, setSummary] = useState<PlatformFinanceSummaryDto | null>(null);
  const [transactions, setTransactions] = useState<PlatformTransactionDto[]>([]);
  const [settlements, setSettlements] = useState<OrderSettlementDto[]>([]);
  const [shipperDebts, setShipperDebts] = useState<ShipperCodDebtItemDto[]>([]);
  const [adminTopUps, setAdminTopUps] = useState<WalletTopUpDto[]>([]);
  const [adminWithdrawals, setAdminWithdrawals] = useState<WithdrawalRequestDto[]>([]);
  const [activeTab, setActiveTab] = useState<
    "transactions" | "settlements" | "shipperDebts" | "topups" | "withdrawals"
  >("transactions");
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  // Settings form
  const [restaurantRatePct, setRestaurantRatePct] = useState("20");
  const [shipperRatePct, setShipperRatePct] = useState("20");
  const [platformFeeInput, setPlatformFeeInput] = useState("3000");
  const [codCreditLimitInput, setCodCreditLimitInput] = useState("200000");
  const [savingSettings, setSavingSettings] = useState(false);

  // Withdraw form
  const [withdrawAmount, setWithdrawAmount] = useState("");
  const [withdrawDesc, setWithdrawDesc] = useState("");
  const [withdrawing, setWithdrawing] = useState(false);
  const [backfilling, setBackfilling] = useState(false);

  // Shipper COD Repayment form
  const [settlingShipper, setSettlingShipper] = useState<ShipperCodDebtItemDto | null>(null);
  const [repayAmount, setRepayAmount] = useState("");
  const [repayDesc, setRepayDesc] = useState("");
  const [submittingRepay, setSubmittingRepay] = useState(false);

  // Admin TopUp / Withdrawal review state
  const [reviewingWithdrawal, setReviewingWithdrawal] = useState<{
    item: WithdrawalRequestDto;
    action: "approve" | "reject";
  } | null>(null);
  const [withdrawalRefOrReason, setWithdrawalRefOrReason] = useState("");
  const [processingReview, setProcessingReview] = useState(false);

  const loadFinanceData = useCallback(async (showToastOnError = false, silent = false) => {
    if (!silent) setLoading(true);
    if (!silent) setError("");
    try {
      const [summaryRes, txRes, settlementRes, debtRes, topUpsRes, withdrawalsRes] = await Promise.all([
        financeService.getSummary(),
        financeService.getTransactions({ page: 1, pageSize: 30 }),
        financeService.getSettlements({ page: 1, pageSize: 30 }),
        financeService.getShipperCodDebts(false),
        financeService.getAdminTopUps({ page: 1, pageSize: 30 }),
        financeService.getAdminWithdrawals({ page: 1, pageSize: 30 }),
      ]);
      setSummary(summaryRes);
      setTransactions(txRes.data ?? []);
      setSettlements(settlementRes.data ?? []);
      setShipperDebts(debtRes ?? []);
      setAdminTopUps(topUpsRes.data ?? []);
      setAdminWithdrawals(withdrawalsRes.data ?? []);
      setError("");
      if (!silent) {
        setRestaurantRatePct(String(Math.round(summaryRes.restaurantCommissionRate * 10000) / 100));
        setShipperRatePct(String(Math.round(summaryRes.shipperCommissionRate * 10000) / 100));
        setPlatformFeeInput(String(summaryRes.platformFeePerOrder));
        setCodCreditLimitInput(String(summaryRes.shipperCodCreditLimit));
      }
    } catch (err) {
      if (!silent) {
        const msg = getApiErrorMessage(err, "Không thể tải dữ liệu tài chính nền tảng.");
        setError(msg);
        if (showToastOnError) appToast.error(msg);
      }
    } finally {
      if (!silent) setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadFinanceData(false, false);
  }, [loadFinanceData]);

  useRealtimeRefresh(["wallet", "orders", "admin"], () => {
    void loadFinanceData(false, true);
  });

  const handleSaveSettings = async (e: React.FormEvent) => {
    e.preventDefault();
    const restRate = Number(restaurantRatePct) / 100;
    const shipRate = Number(shipperRatePct) / 100;
    const fee = Number(platformFeeInput);
    const codLimit = Number(codCreditLimitInput);

    if (!Number.isFinite(restRate) || restRate < 0 || restRate > 0.5) {
      appToast.error("Hoa hồng nhà hàng phải từ 0% đến 50%.");
      return;
    }
    if (!Number.isFinite(shipRate) || shipRate < 0 || shipRate > 0.5) {
      appToast.error("Chiết khấu ship phải từ 0% đến 50%.");
      return;
    }
    if (!Number.isFinite(fee) || fee < 0 || fee > 100000) {
      appToast.error("Phí nền tảng phải từ 0đ đến 100.000đ.");
      return;
    }
    if (!Number.isFinite(codLimit) || codLimit < 0 || codLimit > 50000000) {
      appToast.error("Hạn mức nợ COD phải từ 0đ đến 50.000.000đ.");
      return;
    }

    setSavingSettings(true);
    try {
      const updated = await financeService.updateSettings({
        restaurantCommissionRate: restRate,
        shipperCommissionRate: shipRate,
        platformFeePerOrder: fee,
        shipperCodCreditLimit: codLimit,
      });
      setSummary(updated);
      appToast.success("Đã cập nhật biểu phí & hạn mức COD sàn.");
      await loadFinanceData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, "Cập nhật thất bại."));
    } finally {
      setSavingSettings(false);
    }
  };

  const handleWithdraw = async (e: React.FormEvent) => {
    e.preventDefault();
    const amount = Number(withdrawAmount);
    if (!Number.isFinite(amount) || amount <= 0) {
      appToast.error("Số tiền rút phải lớn hơn 0.");
      return;
    }
    if (withdrawDesc.trim().length < 5) {
      appToast.error("Vui lòng nhập lý do/mã chứng từ rút quỹ (tối thiểu 5 ký tự).");
      return;
    }

    setWithdrawing(true);
    try {
      await financeService.withdraw({
        amount,
        description: withdrawDesc.trim(),
      });
      setWithdrawAmount("");
      setWithdrawDesc("");
      appToast.success(`Đã ghi nhận rút ${formatVnd(amount)} từ Quỹ Nền tảng.`);
      await loadFinanceData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, "Rút quỹ thất bại."));
    } finally {
      setWithdrawing(false);
    }
  };

  const handleBackfill = async () => {
    setBackfilling(true);
    try {
      const res = await financeService.backfillCompletedOrders();
      appToast.success(
        `Đã đối soát ${res.settledCount} đơn hoàn thành cũ (+${formatVnd(res.addedPlatformNetRevenue)} doanh thu sàn).`
      );
      await loadFinanceData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, "Đối soát đơn cũ thất bại."));
    } finally {
      setBackfilling(false);
    }
  };

  const openSettleDebt = (shipper: ShipperCodDebtItemDto) => {
    setSettlingShipper(shipper);
    setRepayAmount(shipper.currentCodDebt > 0 ? String(Math.ceil(shipper.currentCodDebt)) : "200000");
    setRepayDesc(
      shipper.currentCodDebt > 0
        ? `Thu tiền mặt nộp bù công nợ COD từ shipper ${shipper.fullName}`
        : `Nạp ký quỹ COD cho shipper ${shipper.fullName}`
    );
  };

  const handleConfirmRepayment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!settlingShipper) return;
    const amount = Number(repayAmount);
    if (!Number.isFinite(amount) || amount <= 0) {
      appToast.error("Số tiền nộp bù phải lớn hơn 0.");
      return;
    }
    if (repayDesc.trim().length < 5) {
      appToast.error("Vui lòng nhập nội dung / mã biên nhận (tối thiểu 5 ký tự).");
      return;
    }

    setSubmittingRepay(true);
    try {
      await financeService.settleShipperCodDebt(settlingShipper.shipperId, {
        amount,
        description: repayDesc.trim(),
      });
      appToast.success(`Đã cộng ${formatVnd(amount)} vào ví ký quỹ COD của ${settlingShipper.fullName}.`);
      setSettlingShipper(null);
      setRepayAmount("");
      setRepayDesc("");
      await loadFinanceData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, "Xác nhận nộp bù COD thất bại."));
    } finally {
      setSubmittingRepay(false);
    }
  };

  const handleApproveTopUp = async (item: WalletTopUpDto) => {
    setProcessingReview(true);
    try {
      await financeService.approveTopUp(item.id, {
        gatewayTransactionNo: `BANK-${item.referenceCode}`,
        note: "Đã nhận chuyển khoản ngân hàng",
      });
      appToast.success(`Đã duyệt nạp ${formatVnd(item.amount)} vào ví ${item.userFullName}.`);
      await loadFinanceData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, "Duyệt nạp ví thất bại."));
    } finally {
      setProcessingReview(false);
    }
  };

  const handleRejectTopUp = async (item: WalletTopUpDto) => {
    setProcessingReview(true);
    try {
      await financeService.rejectTopUp(item.id, "Chưa nhận được tiền chuyển khoản tương ứng.");
      appToast.info(`Đã từ chối yêu cầu nạp ví ${item.referenceCode}.`);
      await loadFinanceData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, "Từ chối nạp ví thất bại."));
    } finally {
      setProcessingReview(false);
    }
  };

  const handleSubmitWithdrawalReview = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!reviewingWithdrawal) return;
    const text = withdrawalRefOrReason.trim();
    if (reviewingWithdrawal.action === "approve" && text.length < 3) {
      appToast.error("Vui lòng nhập mã giao dịch chuyển khoản (UNC).");
      return;
    }
    if (reviewingWithdrawal.action === "reject" && text.length < 5) {
      appToast.error("Vui lòng nhập lý do từ chối (tối thiểu 5 ký tự).");
      return;
    }

    setProcessingReview(true);
    try {
      if (reviewingWithdrawal.action === "approve") {
        await financeService.approveWithdrawal(reviewingWithdrawal.item.id, {
          bankTransferReference: text,
          adminNote: "Đã chuyển khoản thành công",
        });
        appToast.success(`Đã duyệt lệnh rút ${reviewingWithdrawal.item.requestCode}.`);
      } else {
        await financeService.rejectWithdrawal(reviewingWithdrawal.item.id, text);
        appToast.success(
          `Đã từ chối lệnh rút ${reviewingWithdrawal.item.requestCode} và hoàn ${formatVnd(reviewingWithdrawal.item.amount)} vào ví.`
        );
      }
      setReviewingWithdrawal(null);
      setWithdrawalRefOrReason("");
      await loadFinanceData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, "Xử lý yêu cầu rút tiền thất bại."));
    } finally {
      setProcessingReview(false);
    }
  };

  const pendingTopUpCount = adminTopUps.filter((t) => t.status === "Pending").length;
  const pendingWithdrawalCount = adminWithdrawals.filter((w) => w.status === "Pending").length;

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Quỹ Nền tảng · System Treasury"
        title="Tài chính & Doanh thu Sàn"
        description="Quỹ chung duy nhất cho toàn bộ tài khoản Admin. Tự động thu hoa hồng, phí nền tảng, khấu trừ ví ký quỹ COD Shipper và chi trả cho Chủ Quán khi đơn hoàn thành."
        action={
          <div className="flex flex-wrap items-center gap-2">
            {summary && summary.unsettledCompletedOrderCount > 0 && (
              <button
                type="button"
                onClick={() => void handleBackfill()}
                disabled={backfilling}
                className="inline-flex items-center gap-2 rounded-xl bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-3.5 py-2 text-xs font-bold text-white shadow-sm transition hover:opacity-95 disabled:opacity-50"
              >
                <CheckCircle2 size={14} />
                {backfilling
                  ? "Đang đối soát..."
                  : `Đối soát ${summary.unsettledCompletedOrderCount} đơn hoàn thành cũ`}
              </button>
            )}
            <button
              type="button"
              onClick={() => void loadFinanceData(true)}
              disabled={loading}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-orange-300 hover:text-orange-700 disabled:opacity-50"
            >
              <RefreshCw size={14} className={loading ? "animate-spin" : ""} />
              Làm mới
            </button>
          </div>
        }
      />

      {/* Shared Multi-Admin Notice */}
      <div className="mb-6 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-orange-200/80 bg-gradient-to-r from-orange-50 via-amber-50/60 to-white px-4 py-3 text-xs text-slate-700">
        <div className="flex items-center gap-2.5">
          <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl bg-orange-100 text-orange-700">
            <ShieldCheck size={17} />
          </span>
          <div>
            <p className="font-bold text-slate-900">
              Mã quỹ chung: <code className="rounded bg-white px-1.5 py-0.5 text-orange-700">{summary?.walletCode ?? "PLATFORM_TREASURY"}</code>
            </p>
            <p className="text-slate-600">
              Mọi tài khoản Admin quản trị chung 1 sổ quỹ độc lập với ví cá nhân. Đơn COD tự động trả Quán qua ví và trừ phần thu hộ từ Ví Shipper.
            </p>
          </div>
        </div>
        {summary?.updatedByAdminName && (
          <span className="rounded-lg border border-orange-200 bg-white px-2.5 py-1 text-[11px] font-medium text-slate-600">
            Cập nhật gần nhất bởi <strong className="text-slate-900">{summary.updatedByAdminName}</strong> · {formatDateTime(summary.updatedAt)}
          </span>
        )}
      </div>

      {error && (
        <div
          role="alert"
          className="mb-6 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
        >
          {error}
        </div>
      )}

      {loading && !summary ? (
        <Panel>
          <LoadingState message="Đang tải sổ quỹ & đối soát doanh thu sàn..." />
        </Panel>
      ) : summary ? (
        <div className="space-y-6">
          {/* 4 Main KPI Cards */}
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard
              label="Số dư Quỹ Nền tảng"
              value={formatVnd(summary.balance)}
              detail={`Đã rút về công ty: ${formatVnd(summary.totalWithdrawn)}`}
              icon={Landmark}
              tone="orange"
            />
            <StatCard
              label="Doanh thu ròng của Sàn"
              value={formatVnd(summary.totalPlatformNetRevenue)}
              detail={`Hoa hồng quán ${formatVnd(summary.totalRestaurantCommission)} · Ship ${formatVnd(summary.totalShipperCommission)}`}
              icon={TrendingUp}
              tone="green"
            />
            <StatCard
              label="Công nợ COD Shipper"
              value={formatVnd(summary.totalShipperCodDebt)}
              detail={`${summary.debtShipperCount} tài xế đang âm ví · Hạn mức ${formatVnd(summary.shipperCodCreditLimit)}`}
              icon={AlertTriangle}
              tone={summary.totalShipperCodDebt > 0 ? "rose" : "blue"}
            />
            <StatCard
              label="Tổng GMV đã đối soát"
              value={formatVnd(summary.totalSettledGmv)}
              detail={`${summary.settledOrderCount} đơn · Phí sàn ${formatVnd(summary.totalPlatformFee)}`}
              icon={Banknote}
              tone="purple"
            />
          </div>

          {/* Configuration + Withdrawal Row */}
          <div className="grid gap-6 lg:grid-cols-2">
            <Panel
              title="Cấu hình biểu phí & hạn mức COD"
              subtitle="Áp dụng tự động cho các đơn hoàn thành và kiểm soát nhận đơn COD"
            >
              <form onSubmit={handleSaveSettings} className="space-y-4 p-5">
                <div className="grid gap-3 sm:grid-cols-2">
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                      Hoa hồng quán (%)
                    </label>
                    <div className="relative">
                      <input
                        type="number"
                        step="0.5"
                        min={0}
                        max={50}
                        value={restaurantRatePct}
                        onChange={(e) => setRestaurantRatePct(e.target.value)}
                        className="w-full rounded-xl border border-slate-200 px-3 py-2 pr-8 text-sm font-semibold text-slate-900 focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-orange-500/15"
                      />
                      <Percent size={14} className="pointer-events-none absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400" />
                    </div>
                  </div>
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                      Chiết khấu ship (%)
                    </label>
                    <div className="relative">
                      <input
                        type="number"
                        step="0.5"
                        min={0}
                        max={50}
                        value={shipperRatePct}
                        onChange={(e) => setShipperRatePct(e.target.value)}
                        className="w-full rounded-xl border border-slate-200 px-3 py-2 pr-8 text-sm font-semibold text-slate-900 focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-orange-500/15"
                      />
                      <Percent size={14} className="pointer-events-none absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400" />
                    </div>
                  </div>
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                      Phí nền tảng / đơn (đ)
                    </label>
                    <input
                      type="number"
                      step={500}
                      min={0}
                      max={100000}
                      value={platformFeeInput}
                      onChange={(e) => setPlatformFeeInput(e.target.value)}
                      className="w-full rounded-xl border border-slate-200 px-3 py-2 text-sm font-semibold text-slate-900 focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-orange-500/15"
                    />
                  </div>
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                      Hạn mức nợ COD Shipper (đ)
                    </label>
                    <input
                      type="number"
                      step={50000}
                      min={0}
                      max={50000000}
                      value={codCreditLimitInput}
                      onChange={(e) => setCodCreditLimitInput(e.target.value)}
                      className="w-full rounded-xl border border-slate-200 px-3 py-2 text-sm font-semibold text-slate-900 focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-orange-500/15"
                    />
                  </div>
                </div>

                <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                  <p className="text-xs text-slate-500">
                    Đặt hạn mức COD = 0đ nếu muốn bắt buộc Shipper nạp ký quỹ dương 100%.
                  </p>
                  <button
                    type="submit"
                    disabled={savingSettings}
                    className="shrink-0 rounded-xl bg-slate-900 px-4 py-2 text-xs font-bold text-white transition hover:bg-slate-800 disabled:opacity-50"
                  >
                    {savingSettings ? "Đang lưu..." : "Lưu cấu hình"}
                  </button>
                </div>
              </form>
            </Panel>

            <Panel
              title="Rút tiền từ Quỹ Nền tảng"
              subtitle="Ghi nhận chuyển doanh thu về tài khoản ngân hàng công ty (kèm Audit Log)"
            >
              <form onSubmit={handleWithdraw} className="space-y-4 p-5">
                <div className="grid gap-4 sm:grid-cols-2">
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                      Số tiền rút (VNĐ)
                    </label>
                    <input
                      type="number"
                      min={1000}
                      step={1000}
                      placeholder="VD: 500000"
                      value={withdrawAmount}
                      onChange={(e) => setWithdrawAmount(e.target.value)}
                      className="w-full rounded-xl border border-slate-200 px-3 py-2 text-sm font-semibold text-slate-900 focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-orange-500/15"
                    />
                  </div>
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                      Nội dung / Mã chứng từ
                    </label>
                    <input
                      type="text"
                      placeholder="VD: Chuyển doanh thu tháng 12 về TK công ty"
                      value={withdrawDesc}
                      onChange={(e) => setWithdrawDesc(e.target.value)}
                      className="w-full rounded-xl border border-slate-200 px-3 py-2 text-sm text-slate-900 focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-orange-500/15"
                    />
                  </div>
                </div>

                <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                  <span className="inline-flex items-center gap-1.5 text-xs text-slate-500">
                    <Wallet size={14} className="text-orange-600" />
                    Khả dụng: <strong className="text-slate-900">{formatVnd(summary.balance)}</strong>
                  </span>
                  <button
                    type="submit"
                    disabled={withdrawing || summary.balance <= 0}
                    className="rounded-xl bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-4 py-2 text-xs font-bold text-white shadow-sm transition hover:opacity-95 disabled:opacity-50"
                  >
                    {withdrawing ? "Đang xử lý..." : "Xác nhận rút quỹ"}
                  </button>
                </div>
              </form>
            </Panel>
          </div>

          {/* Inline Repayment Modal/Card when Admin clicks Settle COD Debt */}
          {settlingShipper && (
            <Panel
              title={`Xác nhận thu nợ / nạp ký quỹ COD — ${settlingShipper.fullName}`}
              subtitle={`Số dư ví hiện tại: ${formatVnd(settlingShipper.walletBalance)} · Đang nợ COD: ${formatVnd(settlingShipper.currentCodDebt)}`}
              className="border-orange-300 ring-2 ring-orange-100"
            >
              <form onSubmit={handleConfirmRepayment} className="grid gap-4 p-5 sm:grid-cols-3">
                <div>
                  <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                    Số tiền Shipper đã nộp (VNĐ)
                  </label>
                  <input
                    type="number"
                    min={1000}
                    step={1000}
                    value={repayAmount}
                    onChange={(e) => setRepayAmount(e.target.value)}
                    className="w-full rounded-xl border border-slate-200 px-3 py-2 text-sm font-bold text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
                <div className="sm:col-span-2">
                  <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                    Biên nhận / Nội dung xác nhận
                  </label>
                  <div className="flex gap-2">
                    <input
                      type="text"
                      value={repayDesc}
                      onChange={(e) => setRepayDesc(e.target.value)}
                      className="flex-1 rounded-xl border border-slate-200 px-3 py-2 text-sm text-slate-900 focus:border-orange-500 focus:outline-none"
                    />
                    <button
                      type="submit"
                      disabled={submittingRepay}
                      className="rounded-xl bg-emerald-600 px-4 py-2 text-xs font-bold text-white transition hover:bg-emerald-700 disabled:opacity-50"
                    >
                      {submittingRepay ? "Đang lưu..." : "Xác nhận cộng ví"}
                    </button>
                    <button
                      type="button"
                      onClick={() => setSettlingShipper(null)}
                      className="rounded-xl border border-slate-200 px-3 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-50"
                    >
                      Hủy
                    </button>
                  </div>
                </div>
              </form>
            </Panel>
          )}

          {/* Inline Review Card for Withdrawal Approval/Rejection */}
          {reviewingWithdrawal && (
            <Panel
              title={
                reviewingWithdrawal.action === "approve"
                  ? `Duyệt chuyển khoản rút tiền — ${reviewingWithdrawal.item.requestCode}`
                  : `Từ chối & Hoàn ví — ${reviewingWithdrawal.item.requestCode}`
              }
              subtitle={`${reviewingWithdrawal.item.userFullName} · ${formatVnd(reviewingWithdrawal.item.amount)} · ${reviewingWithdrawal.item.bankName} - ${reviewingWithdrawal.item.bankAccountNumber} (${reviewingWithdrawal.item.bankAccountHolder})`}
              className="border-orange-300 ring-2 ring-orange-100"
            >
              <form onSubmit={handleSubmitWithdrawalReview} className="flex flex-wrap items-end gap-3 p-5">
                <div className="min-w-[260px] flex-1">
                  <label className="mb-1.5 block text-xs font-semibold text-slate-700">
                    {reviewingWithdrawal.action === "approve"
                      ? "Mã giao dịch chuyển khoản (UNC / FT...)"
                      : "Lý do từ chối (tiền sẽ tự động hoàn lại vào ví)"}
                  </label>
                  <input
                    type="text"
                    value={withdrawalRefOrReason}
                    onChange={(e) => setWithdrawalRefOrReason(e.target.value)}
                    placeholder={
                      reviewingWithdrawal.action === "approve"
                        ? "VD: FT261226001234"
                        : "VD: Sai thông tin số tài khoản thụ hưởng"
                    }
                    className="w-full rounded-xl border border-slate-200 px-3 py-2 text-sm text-slate-900 focus:border-orange-500 focus:outline-none"
                  />
                </div>
                <button
                  type="submit"
                  disabled={processingReview}
                  className={`rounded-xl px-4 py-2 text-xs font-bold text-white transition disabled:opacity-50 ${
                    reviewingWithdrawal.action === "approve"
                      ? "bg-emerald-600 hover:bg-emerald-700"
                      : "bg-rose-600 hover:bg-rose-700"
                  }`}
                >
                  {processingReview
                    ? "Đang xử lý..."
                    : reviewingWithdrawal.action === "approve"
                      ? "Xác nhận đã chuyển khoản"
                      : "Từ chối & Hoàn tiền ví"}
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setReviewingWithdrawal(null);
                    setWithdrawalRefOrReason("");
                  }}
                  className="rounded-xl border border-slate-200 px-3 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-50"
                >
                  Hủy
                </button>
              </form>
            </Panel>
          )}

          {/* Ledger, Settlements & Shipper COD Debts Tabs */}
          <Panel
            title={
              activeTab === "transactions"
                ? "Sổ cái giao dịch Quỹ Nền tảng"
                : activeTab === "settlements"
                  ? "Chi tiết đối soát theo Đơn hàng"
                  : activeTab === "shipperDebts"
                    ? "Theo dõi Ví Ký quỹ & Công nợ COD Shipper"
                    : activeTab === "topups"
                      ? "Duyệt yêu cầu Nạp tiền vào Ví"
                      : "Duyệt yêu cầu Rút tiền về Ngân hàng"
            }
            subtitle={
              activeTab === "transactions"
                ? "Mọi khoản cộng hoa hồng, phí nền tảng, trợ giá voucher và rút quỹ"
                : activeTab === "settlements"
                  ? "Ảnh chụp chia tiền minh bạch giữa Quán – Shipper – Sàn cho từng đơn hoàn thành"
                  : activeTab === "shipperDebts"
                    ? "Shipper vượt hạn mức nợ sẽ tự động bị khóa nhận đơn COD cho đến khi nạp bù hoặc chạy đơn Online"
                    : activeTab === "topups"
                      ? "Xác nhận lệnh nạp ví chuyển khoản ngân hàng từ Khách hàng & Shipper"
                      : "Duyệt chi trả doanh thu cho Chủ Quán, Shipper và Khách hàng (từ chối sẽ tự động hoàn ví)"
            }
            action={
              <div className="inline-flex flex-wrap rounded-xl bg-slate-100 p-1">
                <button
                  type="button"
                  onClick={() => setActiveTab("transactions")}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    activeTab === "transactions"
                      ? "bg-white text-slate-900 shadow-xs"
                      : "text-slate-500 hover:text-slate-800"
                  }`}
                >
                  Sổ cái quỹ ({transactions.length})
                </button>
                <button
                  type="button"
                  onClick={() => setActiveTab("settlements")}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    activeTab === "settlements"
                      ? "bg-white text-slate-900 shadow-xs"
                      : "text-slate-500 hover:text-slate-800"
                  }`}
                >
                  Đối soát đơn ({settlements.length})
                </button>
                <button
                  type="button"
                  onClick={() => setActiveTab("shipperDebts")}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    activeTab === "shipperDebts"
                      ? "bg-white text-slate-900 shadow-xs"
                      : "text-slate-500 hover:text-slate-800"
                  }`}
                >
                  Nợ COD ({summary.debtShipperCount})
                </button>
                <button
                  type="button"
                  onClick={() => setActiveTab("topups")}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    activeTab === "topups"
                      ? "bg-white text-slate-900 shadow-xs"
                      : "text-slate-500 hover:text-slate-800"
                  }`}
                >
                  Nạp ví ({pendingTopUpCount})
                </button>
                <button
                  type="button"
                  onClick={() => setActiveTab("withdrawals")}
                  className={`rounded-lg px-3 py-1.5 text-xs font-bold transition ${
                    activeTab === "withdrawals"
                      ? "bg-white text-slate-900 shadow-xs"
                      : "text-slate-500 hover:text-slate-800"
                  }`}
                >
                  Rút tiền ({pendingWithdrawalCount})
                </button>
              </div>
            }
          >
            {activeTab === "transactions" ? (
              transactions.length === 0 ? (
                <div className="px-6 py-12 text-center text-sm text-slate-500">
                  Chưa có giao dịch nào trong Quỹ Nền tảng.
                </div>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full min-w-[780px] text-left text-sm">
                    <thead className="border-b border-slate-100 bg-slate-50/70 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                      <tr>
                        <th className="px-5 py-3">Thời gian</th>
                        <th className="px-4 py-3">Loại</th>
                        <th className="px-4 py-3">Nội dung</th>
                        <th className="px-4 py-3">Admin / Người thực hiện</th>
                        <th className="px-4 py-3 text-right">Biến động</th>
                        <th className="px-5 py-3 text-right">Số dư sau</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {transactions.map((tx) => {
                        const meta = TRANSACTION_TYPE_META[tx.type] ?? {
                          label: tx.type,
                          tone: "bg-slate-100 text-slate-700 border-slate-200",
                        };
                        const isPositive = tx.amount >= 0;
                        return (
                          <tr key={tx.id} className="hover:bg-slate-50/60">
                            <td className="whitespace-nowrap px-5 py-3 text-xs text-slate-500">
                              {formatDateTime(tx.createdAt)}
                            </td>
                            <td className="whitespace-nowrap px-4 py-3">
                              <span
                                className={`inline-flex items-center gap-1 rounded-full border px-2.5 py-0.5 text-[11px] font-semibold ${meta.tone}`}
                              >
                                {isPositive ? <ArrowDownLeft size={12} /> : <ArrowUpRight size={12} />}
                                {meta.label}
                              </span>
                            </td>
                            <td className="px-4 py-3 text-xs text-slate-700">
                              <p className="font-medium text-slate-800">{tx.description}</p>
                              {tx.orderCode && (
                                <span className="text-[11px] text-slate-400">Mã đơn: #{tx.orderCode}</span>
                              )}
                            </td>
                            <td className="whitespace-nowrap px-4 py-3 text-xs text-slate-600">
                              {tx.performedByAdminName ?? "Hệ thống tự động"}
                            </td>
                            <td
                              className={`whitespace-nowrap px-4 py-3 text-right text-xs font-bold ${
                                isPositive ? "text-emerald-600" : "text-rose-600"
                              }`}
                            >
                              {isPositive ? "+" : ""}
                              {formatVnd(tx.amount)}
                            </td>
                            <td className="whitespace-nowrap px-5 py-3 text-right text-xs font-semibold text-slate-900">
                              {formatVnd(tx.balanceAfter)}
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )
            ) : activeTab === "settlements" ? (
              settlements.length === 0 ? (
                <div className="px-6 py-12 text-center text-sm text-slate-500">
                  Chưa có đơn hàng nào được đối soát.
                </div>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full min-w-[960px] text-left text-sm">
                    <thead className="border-b border-slate-100 bg-slate-50/70 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                      <tr>
                        <th className="px-5 py-3">Đơn hàng</th>
                        <th className="px-4 py-3">Thanh toán</th>
                        <th className="px-4 py-3 text-right">Tiền món + Ship</th>
                        <th className="px-4 py-3 text-right">Quán thực nhận</th>
                        <th className="px-4 py-3 text-right">Shipper (Công / Trừ COD)</th>
                        <th className="px-4 py-3 text-right">Trợ giá Voucher</th>
                        <th className="px-5 py-3 text-right">Sàn thực thu</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {settlements.map((s) => (
                        <tr key={s.id} className="hover:bg-slate-50/60">
                          <td className="px-5 py-3">
                            <p className="text-xs font-bold text-slate-900">#{s.orderCode}</p>
                            <p className="text-[11px] text-slate-500">
                              {s.restaurantName || "Nhà hàng"} · {formatDateTime(s.settledAt)}
                            </p>
                          </td>
                          <td className="whitespace-nowrap px-4 py-3">
                            <span className="rounded-full border border-slate-200 bg-slate-50 px-2.5 py-0.5 text-[11px] font-semibold text-slate-700">
                              {s.paymentMethod}
                            </span>
                            {s.partnerWalletsCredited && (
                              <p className="mt-0.5 text-[10px] font-medium text-emerald-600">
                                Đã đối soát ví
                              </p>
                            )}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3 text-right text-xs text-slate-700">
                            <p className="font-semibold">{formatVnd(s.orderSubtotal + s.shippingFee)}</p>
                            <p className="text-[11px] text-slate-400">
                              Món {formatVnd(s.orderSubtotal)} · Ship {formatVnd(s.shippingFee)}
                            </p>
                          </td>
                          <td className="whitespace-nowrap px-4 py-3 text-right text-xs font-semibold text-slate-900">
                            {formatVnd(s.restaurantNetPayout)}
                            <p className="text-[11px] font-normal text-slate-400">
                              -{Math.round(s.restaurantCommissionRate * 100)}% ({formatVnd(s.restaurantCommissionAmount)})
                            </p>
                          </td>
                          <td className="whitespace-nowrap px-4 py-3 text-right text-xs font-semibold text-slate-900">
                            <p>Công: {formatVnd(s.shipperNetPayout)}</p>
                            {s.shipperCodDeductionAmount > 0 ? (
                              <p className="text-[11px] font-semibold text-rose-600">
                                Trừ ví COD: -{formatVnd(s.shipperCodDeductionAmount)}
                              </p>
                            ) : (
                              <p className="text-[11px] font-normal text-emerald-600">
                                Cộng ví trực tiếp
                              </p>
                            )}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3 text-right text-xs font-medium text-amber-700">
                            {s.platformVoucherSubsidy > 0 ? `-${formatVnd(s.platformVoucherSubsidy)}` : "0đ"}
                          </td>
                          <td
                            className={`whitespace-nowrap px-5 py-3 text-right text-xs font-extrabold ${
                              s.platformNetRevenue >= 0 ? "text-emerald-600" : "text-rose-600"
                            }`}
                          >
                            {s.platformNetRevenue >= 0 ? "+" : ""}
                            {formatVnd(s.platformNetRevenue)}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )
            ) : activeTab === "shipperDebts" ? (
              shipperDebts.length === 0 ? (
                <div className="px-6 py-12 text-center text-sm text-slate-500">
                  Chưa có tài xế nào được duyệt trong hệ thống.
                </div>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full min-w-[880px] text-left text-sm">
                    <thead className="border-b border-slate-100 bg-slate-50/70 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                      <tr>
                        <th className="px-5 py-3">Shipper</th>
                        <th className="px-4 py-3 text-right">Số dư Ví</th>
                        <th className="px-4 py-3 text-right">Đang nợ COD</th>
                        <th className="px-4 py-3 text-right">Hạn mức COD còn lại</th>
                        <th className="px-4 py-3">Trạng thái COD</th>
                        <th className="px-5 py-3 text-right">Thao tác</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {shipperDebts.map((s) => (
                        <tr key={s.shipperId} className="hover:bg-slate-50/60">
                          <td className="px-5 py-3">
                            <p className="text-xs font-bold text-slate-900">{s.fullName}</p>
                            <p className="text-[11px] text-slate-500">
                              {s.phone} · {s.vehiclePlate} · {s.totalDeliveredOrders} đơn
                            </p>
                          </td>
                          <td
                            className={`whitespace-nowrap px-4 py-3 text-right text-xs font-bold ${
                              s.walletBalance < 0 ? "text-rose-600" : "text-emerald-700"
                            }`}
                          >
                            {formatVnd(s.walletBalance)}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3 text-right text-xs font-bold text-rose-600">
                            {s.currentCodDebt > 0 ? formatVnd(s.currentCodDebt) : "0đ"}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3 text-right text-xs font-semibold text-slate-800">
                            {formatVnd(s.availableCodCapacity)}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3">
                            {s.isCodLocked ? (
                              <span className="inline-flex items-center gap-1 rounded-full border border-rose-200 bg-rose-50 px-2.5 py-0.5 text-[11px] font-bold text-rose-700">
                                <Lock size={11} /> Đang khóa COD
                              </span>
                            ) : (
                              <span className="inline-flex items-center gap-1 rounded-full border border-emerald-200 bg-emerald-50 px-2.5 py-0.5 text-[11px] font-bold text-emerald-700">
                                <Unlock size={11} /> Đủ điều kiện COD
                              </span>
                            )}
                          </td>
                          <td className="whitespace-nowrap px-5 py-3 text-right">
                            <button
                              type="button"
                              onClick={() => openSettleDebt(s)}
                              className="rounded-xl border border-orange-200 bg-orange-50 px-3 py-1.5 text-xs font-bold text-orange-700 transition hover:bg-orange-100"
                            >
                              {s.currentCodDebt > 0 ? "Thu nợ COD" : "Nạp ký quỹ"}
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )
            ) : activeTab === "topups" ? (
              adminTopUps.length === 0 ? (
                <div className="px-6 py-12 text-center text-sm text-slate-500">
                  Chưa có yêu cầu nạp ví nào.
                </div>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full min-w-[860px] text-left text-sm">
                    <thead className="border-b border-slate-100 bg-slate-50/70 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                      <tr>
                        <th className="px-5 py-3">Mã nạp</th>
                        <th className="px-4 py-3">Người dùng</th>
                        <th className="px-4 py-3">Phương thức</th>
                        <th className="px-4 py-3 text-right">Số tiền</th>
                        <th className="px-4 py-3">Trạng thái</th>
                        <th className="px-5 py-3 text-right">Thao tác</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {adminTopUps.map((t) => (
                        <tr key={t.id} className="hover:bg-slate-50/60">
                          <td className="px-5 py-3">
                            <p className="font-mono text-xs font-bold text-slate-900">{t.referenceCode}</p>
                            <p className="text-[11px] text-slate-400">{formatDateTime(t.createdAt)}</p>
                          </td>
                          <td className="px-4 py-3">
                            <p className="text-xs font-semibold text-slate-900">{t.userFullName}</p>
                            <p className="text-[11px] text-slate-500">{t.userPhone}</p>
                          </td>
                          <td className="px-4 py-3 text-xs text-slate-700">
                            <p className="font-medium">{t.method}</p>
                            {t.note && <p className="text-[11px] text-slate-500">{t.note}</p>}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3 text-right text-xs font-bold text-emerald-600">
                            +{formatVnd(t.amount)}
                          </td>
                          <td className="whitespace-nowrap px-4 py-3">
                            <span
                              className={`rounded-full border px-2.5 py-0.5 text-[11px] font-semibold ${
                                t.status === "Completed"
                                  ? "border-emerald-200 bg-emerald-50 text-emerald-700"
                                  : t.status === "Pending"
                                    ? "border-amber-200 bg-amber-50 text-amber-700"
                                    : "border-slate-200 bg-slate-100 text-slate-600"
                              }`}
                            >
                              {t.status}
                            </span>
                            {t.reviewedByAdminName && (
                              <p className="mt-0.5 text-[10px] text-slate-400">bởi {t.reviewedByAdminName}</p>
                            )}
                          </td>
                          <td className="whitespace-nowrap px-5 py-3 text-right">
                            {t.status === "Pending" ? (
                              <div className="inline-flex gap-1.5">
                                <button
                                  type="button"
                                  disabled={processingReview}
                                  onClick={() => void handleApproveTopUp(t)}
                                  className="rounded-lg bg-emerald-600 px-2.5 py-1.5 text-xs font-bold text-white hover:bg-emerald-700 disabled:opacity-50"
                                >
                                  Duyệt cộng ví
                                </button>
                                <button
                                  type="button"
                                  disabled={processingReview}
                                  onClick={() => void handleRejectTopUp(t)}
                                  className="rounded-lg border border-rose-200 bg-rose-50 px-2.5 py-1.5 text-xs font-bold text-rose-700 hover:bg-rose-100 disabled:opacity-50"
                                >
                                  Từ chối
                                </button>
                              </div>
                            ) : (
                              <span className="text-xs text-slate-400">Đã xử lý</span>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )
            ) : adminWithdrawals.length === 0 ? (
              <div className="px-6 py-12 text-center text-sm text-slate-500">
                Chưa có yêu cầu rút tiền nào từ Quán / Shipper / Khách hàng.
              </div>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[920px] text-left text-sm">
                  <thead className="border-b border-slate-100 bg-slate-50/70 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                    <tr>
                      <th className="px-5 py-3">Mã lệnh</th>
                      <th className="px-4 py-3">Người rút</th>
                      <th className="px-4 py-3">Tài khoản nhận tiền</th>
                      <th className="px-4 py-3 text-right">Số tiền</th>
                      <th className="px-4 py-3">Trạng thái</th>
                      <th className="px-5 py-3 text-right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {adminWithdrawals.map((w) => (
                      <tr key={w.id} className="hover:bg-slate-50/60">
                        <td className="px-5 py-3">
                          <p className="font-mono text-xs font-bold text-slate-900">{w.requestCode}</p>
                          <p className="text-[11px] text-slate-400">{formatDateTime(w.createdAt)}</p>
                        </td>
                        <td className="px-4 py-3">
                          <p className="text-xs font-semibold text-slate-900">{w.userFullName}</p>
                          <p className="text-[11px] text-slate-500">{w.userPhone}</p>
                        </td>
                        <td className="px-4 py-3 text-xs text-slate-700">
                          <p className="font-semibold">{w.bankName}</p>
                          <p className="font-mono text-[11px]">
                            {w.bankAccountNumber} · {w.bankAccountHolder}
                          </p>
                          {w.bankTransferReference && (
                            <p className="text-[11px] text-emerald-700">UNC: {w.bankTransferReference}</p>
                          )}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 text-right text-xs font-bold text-slate-900">
                          {formatVnd(w.amount)}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <span
                            className={`rounded-full border px-2.5 py-0.5 text-[11px] font-semibold ${
                              w.status === "Approved"
                                ? "border-emerald-200 bg-emerald-50 text-emerald-700"
                                : w.status === "Pending"
                                  ? "border-amber-200 bg-amber-50 text-amber-700"
                                  : "border-rose-200 bg-rose-50 text-rose-700"
                            }`}
                          >
                            {w.status === "Approved"
                              ? "Đã chuyển"
                              : w.status === "Pending"
                                ? "Chờ duyệt"
                                : "Từ chối (Đã hoàn)"}
                          </span>
                          {w.reviewedByAdminName && (
                            <p className="mt-0.5 text-[10px] text-slate-400">bởi {w.reviewedByAdminName}</p>
                          )}
                        </td>
                        <td className="whitespace-nowrap px-5 py-3 text-right">
                          {w.status === "Pending" ? (
                            <div className="inline-flex gap-1.5">
                              <button
                                type="button"
                                onClick={() => {
                                  setReviewingWithdrawal({ item: w, action: "approve" });
                                  setWithdrawalRefOrReason("");
                                }}
                                className="rounded-lg bg-emerald-600 px-2.5 py-1.5 text-xs font-bold text-white hover:bg-emerald-700"
                              >
                                Duyệt
                              </button>
                              <button
                                type="button"
                                onClick={() => {
                                  setReviewingWithdrawal({ item: w, action: "reject" });
                                  setWithdrawalRefOrReason("");
                                }}
                                className="rounded-lg border border-rose-200 bg-rose-50 px-2.5 py-1.5 text-xs font-bold text-rose-700 hover:bg-rose-100"
                              >
                                Từ chối
                              </button>
                            </div>
                          ) : (
                            <span className="text-xs text-slate-400">Đã xử lý</span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </Panel>
        </div>
      ) : null}
    </AdminLayout>
  );
}
