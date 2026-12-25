import { useCallback, useEffect, useState } from "react";
import {
  ArrowDownLeft,
  ArrowUpRight,
  Banknote,
  Building2,
  CheckCircle2,
  Landmark,
  Percent,
  RefreshCw,
  ShieldCheck,
  TrendingUp,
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
import type {
  OrderSettlementDto,
  PlatformFinanceSummaryDto,
  PlatformTransactionDto,
} from "@/types/finance";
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
  const [activeTab, setActiveTab] = useState<"transactions" | "settlements">("transactions");
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  // Settings form
  const [restaurantRatePct, setRestaurantRatePct] = useState("20");
  const [shipperRatePct, setShipperRatePct] = useState("20");
  const [platformFeeInput, setPlatformFeeInput] = useState("3000");
  const [savingSettings, setSavingSettings] = useState(false);

  // Withdraw form
  const [withdrawAmount, setWithdrawAmount] = useState("");
  const [withdrawDesc, setWithdrawDesc] = useState("");
  const [withdrawing, setWithdrawing] = useState(false);
  const [backfilling, setBackfilling] = useState(false);

  const loadFinanceData = useCallback(async (showToastOnError = false) => {
    setLoading(true);
    setError("");
    try {
      const [summaryRes, txRes, settlementRes] = await Promise.all([
        financeService.getSummary(),
        financeService.getTransactions({ page: 1, pageSize: 30 }),
        financeService.getSettlements({ page: 1, pageSize: 30 }),
      ]);
      setSummary(summaryRes);
      setTransactions(txRes.data ?? []);
      setSettlements(settlementRes.data ?? []);
      setRestaurantRatePct(String(Math.round(summaryRes.restaurantCommissionRate * 10000) / 100));
      setShipperRatePct(String(Math.round(summaryRes.shipperCommissionRate * 10000) / 100));
      setPlatformFeeInput(String(summaryRes.platformFeePerOrder));
    } catch (err) {
      const msg = getApiErrorMessage(err, "Không thể tải dữ liệu tài chính nền tảng.");
      setError(msg);
      if (showToastOnError) appToast.error(msg);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadFinanceData(false);
  }, [loadFinanceData]);

  const handleSaveSettings = async (e: React.FormEvent) => {
    e.preventDefault();
    const restRate = Number(restaurantRatePct) / 100;
    const shipRate = Number(shipperRatePct) / 100;
    const fee = Number(platformFeeInput);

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

    setSavingSettings(true);
    try {
      const updated = await financeService.updateSettings({
        restaurantCommissionRate: restRate,
        shipperCommissionRate: shipRate,
        platformFeePerOrder: fee,
      });
      setSummary(updated);
      appToast.success("Đã cập nhật biểu phí & tỷ lệ hoa hồng sàn.");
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

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Quỹ Nền tảng · System Treasury"
        title="Tài chính & Doanh thu Sàn"
        description="Quỹ chung duy nhất cho toàn bộ tài khoản Admin. Tự động thu hoa hồng, phí nền tảng và đối soát chi trả cho Quán/Shipper khi đơn hoàn thành."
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
              Mọi tài khoản Admin đều dùng chung 1 sổ quỹ nền tảng độc lập với ví cá nhân. Mọi thao tác đổi biểu phí & rút quỹ đều lưu tên Admin thực hiện.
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
              label="Phí nền tảng & Voucher"
              value={formatVnd(summary.totalPlatformFee)}
              detail={`Trợ giá voucher sàn: -${formatVnd(summary.totalVoucherSubsidy)}`}
              icon={Banknote}
              tone="blue"
            />
            <StatCard
              label="Tổng GMV đã đối soát"
              value={formatVnd(summary.totalSettledGmv)}
              detail={`${summary.settledOrderCount} đơn · Quán nhận ${formatVnd(summary.totalRestaurantNetPayout)}`}
              icon={Building2}
              tone="purple"
            />
          </div>

          {/* Configuration + Withdrawal Row */}
          <div className="grid gap-6 lg:grid-cols-2">
            <Panel
              title="Cấu hình biểu phí & tỷ lệ hoa hồng"
              subtitle="Áp dụng tự động cho các đơn hoàn thành tiếp theo"
            >
              <form onSubmit={handleSaveSettings} className="space-y-4 p-5">
                <div className="grid gap-4 sm:grid-cols-3">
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
                </div>

                <div className="flex items-center justify-between border-t border-slate-100 pt-3">
                  <p className="text-xs text-slate-500">
                    Quán giữ {Math.max(0, 100 - Number(restaurantRatePct || 0))}% tiền món · Shipper giữ {Math.max(0, 100 - Number(shipperRatePct || 0))}% tiền ship
                  </p>
                  <button
                    type="submit"
                    disabled={savingSettings}
                    className="rounded-xl bg-slate-900 px-4 py-2 text-xs font-bold text-white transition hover:bg-slate-800 disabled:opacity-50"
                  >
                    {savingSettings ? "Đang lưu..." : "Lưu biểu phí"}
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

          {/* Ledger & Settlements Tabs */}
          <Panel
            title={activeTab === "transactions" ? "Sổ cái giao dịch Quỹ Nền tảng" : "Chi tiết đối soát theo Đơn hàng"}
            subtitle={
              activeTab === "transactions"
                ? "Mọi khoản cộng hoa hồng, phí nền tảng, trợ giá voucher và rút quỹ"
                : "Ảnh chụp chia tiền minh bạch giữa Quán – Shipper – Sàn cho từng đơn hoàn thành"
            }
            action={
              <div className="inline-flex rounded-xl bg-slate-100 p-1">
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
              </div>
            }
          >
            {activeTab === "transactions" ? (
              transactions.length === 0 ? (
                <div className="px-6 py-12 text-center text-sm text-slate-500">
                  Chưa có giao dịch nào trong Quỹ Nền tảng. Khi có đơn hoàn thành (hoặc bấm đối soát đơn cũ), số liệu sẽ hiển thị tại đây.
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
            ) : settlements.length === 0 ? (
              <div className="px-6 py-12 text-center text-sm text-slate-500">
                Chưa có đơn hàng nào được đối soát.
              </div>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[900px] text-left text-sm">
                  <thead className="border-b border-slate-100 bg-slate-50/70 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                    <tr>
                      <th className="px-5 py-3">Đơn hàng</th>
                      <th className="px-4 py-3">Thanh toán</th>
                      <th className="px-4 py-3 text-right">Tiền món + Ship</th>
                      <th className="px-4 py-3 text-right">Quán thực nhận</th>
                      <th className="px-4 py-3 text-right">Shipper thực nhận</th>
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
                              Đã cộng ví đối tác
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
                          {formatVnd(s.shipperNetPayout)}
                          <p className="text-[11px] font-normal text-slate-400">
                            -{Math.round(s.shipperCommissionRate * 100)}% ({formatVnd(s.shipperCommissionAmount)})
                          </p>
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
            )}
          </Panel>
        </div>
      ) : null}
    </AdminLayout>
  );
}
