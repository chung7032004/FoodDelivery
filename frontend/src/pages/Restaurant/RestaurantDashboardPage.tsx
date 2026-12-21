import { useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  AlertTriangle,
  ArrowDownRight,
  ArrowUpRight,
  CalendarRange,
  ChevronDown,
  ChevronUp,
  ClipboardList,
  Download,
  FileSpreadsheet,
  FileText,
  PackageOpen,
  Percent,
  RefreshCw,
  ShoppingBag,
  Store,
  TrendingUp,
  Wallet,
  XCircle,
} from 'lucide-react';
import { Link } from 'react-router-dom';
import { RestaurantLayout } from './RestaurantLayout';
import { EmptyState, LoadingState, PageHeader, Panel, ProgressBar } from '@/components/admin/AdminUI';
import { RevenueProfitChart } from '@/components/restaurant/RevenueProfitChart';
import { PeakHoursChart } from '@/components/restaurant/PeakHoursChart';
import { useAuth } from '@/contexts/AuthContext';
import { restaurantService } from '@/services/restaurant.service';
import { staffService } from '@/services/staff.service';
import type { AnalyticsGranularity, RestaurantAnalyticsQuery, TopSellingProduct } from '@/types';
import { getImageUrl } from '@/utils/image';
import { appToast, getApiErrorMessage } from '@/utils/toast';

const money = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

function formatDateInput(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

function getDefaultRange(granularity: AnalyticsGranularity): { from: string; to: string } {
  const today = new Date();
  const to = formatDateInput(today);
  if (granularity === 'day') {
    const start = new Date(today);
    start.setDate(start.getDate() - 13);
    return { from: formatDateInput(start), to };
  }
  if (granularity === 'week') {
    const start = new Date(today);
    const dayOfWeek = (start.getDay() + 6) % 7;
    start.setDate(start.getDate() - dayOfWeek - 7 * 11);
    return { from: formatDateInput(start), to };
  }
  const start = new Date(today.getFullYear(), today.getMonth() - 11, 1);
  return { from: formatDateInput(start), to };
}

type ProductSortKey = 'quantity' | 'profit' | 'cancellation';

export default function RestaurantDashboardPage() {
  const { user } = useAuth();
  const canViewRevenue = useMemo(
    () =>
      user?.roles.some((role) => {
        const lower = role.toLowerCase();
        return lower === 'restaurantowner' || lower === 'admin';
      }) ?? false,
    [user]
  );

  const initialRange = useMemo(() => getDefaultRange('day'), []);
  const [granularity, setGranularity] = useState<AnalyticsGranularity>('day');
  const [fromDate, setFromDate] = useState(initialRange.from);
  const [toDate, setToDate] = useState(initialRange.to);
  const [appliedQuery, setAppliedQuery] = useState<RestaurantAnalyticsQuery>({
    granularity: 'day',
    from: initialRange.from,
    to: initialRange.to,
    topProductsLimit: 10,
  });
  const [productSort, setProductSort] = useState<ProductSortKey>('quantity');
  const [showSeriesTable, setShowSeriesTable] = useState(false);
  const [exportingType, setExportingType] = useState<'excel' | 'pdf' | null>(null);

  const dashboardQuery = useQuery({
    queryKey: ['restaurant-revenue-dashboard', appliedQuery],
    queryFn: () => restaurantService.getRevenueAnalytics(appliedQuery),
    enabled: canViewRevenue,
  });

  const statsQuery = useQuery({
    queryKey: ['restaurant-order-stats'],
    queryFn: staffService.getStats,
  });

  const dashboard = dashboardQuery.data?.data;
  const stats = statsQuery.data?.data;

  const sortedProducts = useMemo<TopSellingProduct[]>(() => {
    const items = [...(dashboard?.topProducts ?? [])];
    if (productSort === 'profit') {
      items.sort((a, b) => b.grossProfit - a.grossProfit || b.netRevenue - a.netRevenue);
    } else if (productSort === 'cancellation') {
      items.sort(
        (a, b) =>
          b.cancelledQuantity +
            b.removedOutOfStockCount -
            (a.cancelledQuantity + a.removedOutOfStockCount) ||
          b.cancellationImpactRatePercent - a.cancellationImpactRatePercent
      );
    } else {
      items.sort((a, b) => b.quantitySold - a.quantitySold || b.netRevenue - a.netRevenue);
    }
    return items;
  }, [dashboard?.topProducts, productSort]);

  function handleSelectGranularity(next: AnalyticsGranularity) {
    const range = getDefaultRange(next);
    setGranularity(next);
    setFromDate(range.from);
    setToDate(range.to);
    setAppliedQuery({
      granularity: next,
      from: range.from,
      to: range.to,
      topProductsLimit: 10,
    });
  }

  function applyQuickPreset(preset: '7d' | '14d' | '30d' | 'thisMonth' | '12w' | '12m') {
    const today = new Date();
    const to = formatDateInput(today);
    let nextGranularity: AnalyticsGranularity = 'day';
    let from = to;

    if (preset === '7d') {
      const start = new Date(today);
      start.setDate(start.getDate() - 6);
      from = formatDateInput(start);
      nextGranularity = 'day';
    } else if (preset === '14d') {
      const start = new Date(today);
      start.setDate(start.getDate() - 13);
      from = formatDateInput(start);
      nextGranularity = 'day';
    } else if (preset === '30d') {
      const start = new Date(today);
      start.setDate(start.getDate() - 29);
      from = formatDateInput(start);
      nextGranularity = 'day';
    } else if (preset === 'thisMonth') {
      from = formatDateInput(new Date(today.getFullYear(), today.getMonth(), 1));
      nextGranularity = 'day';
    } else if (preset === '12w') {
      const range = getDefaultRange('week');
      from = range.from;
      nextGranularity = 'week';
    } else {
      const range = getDefaultRange('month');
      from = range.from;
      nextGranularity = 'month';
    }

    setGranularity(nextGranularity);
    setFromDate(from);
    setToDate(to);
    setAppliedQuery({
      granularity: nextGranularity,
      from,
      to,
      topProductsLimit: 10,
    });
  }

  function handleApplyCustomRange() {
    if (!fromDate || !toDate) {
      appToast.warning('Vui lòng chọn đầy đủ ngày bắt đầu và ngày kết thúc.');
      return;
    }
    if (fromDate > toDate) {
      appToast.error('Ngày bắt đầu không được lớn hơn ngày kết thúc.');
      return;
    }
    setAppliedQuery({
      granularity,
      from: fromDate,
      to: toDate,
      topProductsLimit: 10,
    });
  }

  async function handleExport(type: 'excel' | 'pdf') {
    setExportingType(type);
    try {
      const response =
        type === 'excel'
          ? await restaurantService.exportRevenueExcel(appliedQuery)
          : await restaurantService.exportRevenuePdf(appliedQuery);

      const blob = response.data;
      const ext = type === 'excel' ? 'xlsx' : 'pdf';
      const fallbackName = `bao-cao-doanh-thu-${appliedQuery.granularity}-${appliedQuery.from ?? 'all'}-den-${appliedQuery.to ?? 'now'}.${ext}`;
      const disposition = response.headers?.['content-disposition'] as string | undefined;
      const match = disposition?.match(/filename\*?=(?:UTF-8'')?"?([^";\n]+)"?/i);
      const fileName = match?.[1] ? decodeURIComponent(match[1]) : fallbackName;

      const url = window.URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName;
      document.body.appendChild(link);
      link.click();
      link.remove();
      window.URL.revokeObjectURL(url);

      appToast.success(
        type === 'excel'
          ? 'Đã tải xuống báo cáo Excel (.xlsx).'
          : 'Đã tải xuống báo cáo PDF (.pdf).'
      );
    } catch (error) {
      appToast.error(
        getApiErrorMessage(
          error,
          type === 'excel' ? 'Không thể xuất báo cáo Excel.' : 'Không thể xuất báo cáo PDF.'
        )
      );
    } finally {
      setExportingType(null);
    }
  }

  const activeStatuses = [
    { label: 'Đơn mới', count: stats?.pendingCount ?? 0, tone: 'text-amber-700 bg-amber-50 ring-amber-200/70' },
    { label: 'Chờ khách', count: stats?.waitingCustomerDecisionCount ?? 0, tone: 'text-violet-700 bg-violet-50 ring-violet-200/70' },
    { label: 'Đã xác nhận', count: stats?.confirmedCount ?? 0, tone: 'text-sky-700 bg-sky-50 ring-sky-200/70' },
    { label: 'Đang nấu', count: stats?.preparingCount ?? 0, tone: 'text-orange-700 bg-orange-50 ring-orange-200/70' },
    { label: 'Chờ lấy', count: stats?.readyCount ?? 0, tone: 'text-emerald-700 bg-emerald-50 ring-emerald-200/70' },
    { label: 'Đang giao', count: stats?.shippingCount ?? 0, tone: 'text-blue-700 bg-blue-50 ring-blue-200/70' },
  ];

  return (
    <RestaurantLayout>
      <PageHeader
        eyebrow="Phân tích kinh doanh"
        accent="sky"
        title="Dashboard Doanh thu & Lợi nhuận"
        description={
          dashboard
            ? `${dashboard.restaurantName} · Dữ liệu từ ${dashboard.fromDate} đến ${dashboard.toDate}`
            : 'Theo dõi doanh thu ròng, lợi nhuận gộp từ giá vốn, top món bán chạy, tỷ lệ hủy đơn và khung giờ cao điểm.'
        }
        action={
          canViewRevenue ? (
            <>
              <button
                type="button"
                onClick={() => {
                  void dashboardQuery.refetch();
                  void statsQuery.refetch();
                }}
                disabled={dashboardQuery.isFetching}
                className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-sky-300 hover:text-sky-700 disabled:opacity-50"
              >
                <RefreshCw size={14} className={dashboardQuery.isFetching ? 'animate-spin' : ''} />
                Làm mới
              </button>
              <button
                type="button"
                onClick={() => void handleExport('excel')}
                disabled={exportingType !== null || dashboardQuery.isPending}
                className="inline-flex items-center gap-2 rounded-xl border border-emerald-200 bg-emerald-50 px-3.5 py-2 text-xs font-bold text-emerald-700 shadow-sm transition hover:bg-emerald-100 disabled:opacity-50"
              >
                <FileSpreadsheet size={15} />
                {exportingType === 'excel' ? 'Đang xuất...' : 'Xuất Excel'}
              </button>
              <button
                type="button"
                onClick={() => void handleExport('pdf')}
                disabled={exportingType !== null || dashboardQuery.isPending}
                className="inline-flex items-center gap-2 rounded-xl bg-sky-600 px-3.5 py-2 text-xs font-bold text-white shadow-sm shadow-sky-600/20 transition hover:bg-sky-700 disabled:opacity-50"
              >
                <FileText size={15} />
                {exportingType === 'pdf' ? 'Đang xuất...' : 'Xuất PDF'}
              </button>
            </>
          ) : undefined
        }
      />

      {/* Today's Live Operations Strip */}
      <Panel
        title="Trạng thái đơn hôm nay"
        subtitle={`${stats?.totalOrdersToday ?? 0} đơn phát sinh trong ngày`}
        action={
          <Link
            to="/restaurant/orders"
            className="inline-flex items-center gap-1 rounded-lg px-2.5 py-1 text-xs font-bold text-sky-600 transition hover:bg-sky-50"
          >
            <ClipboardList size={14} />
            Vào bếp / Xử lý đơn
          </Link>
        }
        className="mb-6"
      >
        {statsQuery.isPending ? (
          <div className="p-4 text-xs text-slate-500">Đang tải trạng thái đơn hôm nay...</div>
        ) : (
          <div className="grid grid-cols-2 gap-2.5 p-4 sm:grid-cols-3 lg:grid-cols-6">
            {activeStatuses.map((item) => (
              <Link
                key={item.label}
                to="/restaurant/orders"
                className={`flex items-center justify-between rounded-xl px-3.5 py-2.5 ring-1 transition hover:-translate-y-0.5 ${item.tone}`}
              >
                <span className="text-xs font-semibold">{item.label}</span>
                <span className="font-display text-lg font-extrabold tabular-nums">{item.count}</span>
              </Link>
            ))}
          </div>
        )}
      </Panel>

      {!canViewRevenue ? (
        <Panel title="Báo cáo Doanh thu & Lợi nhuận">
          <EmptyState
            icon={Store}
            title="Chức năng phân tích tài chính chỉ dành cho Chủ nhà hàng"
            description="Tài khoản nhân viên có thể theo dõi trạng thái đơn hàng hôm nay và quản lý xử lý đơn tại mục Quản lý đơn hàng."
            action={
              <Link
                to="/restaurant/orders"
                className="inline-flex items-center gap-2 rounded-xl bg-sky-600 px-4 py-2 text-xs font-bold text-white transition hover:bg-sky-700"
              >
                <ClipboardList size={15} />
                Đi tới Quản lý đơn hàng
              </Link>
            }
          />
        </Panel>
      ) : (
        <>
          {/* Filter Bar */}
          <div className="mb-6 rounded-2xl border border-slate-200/80 bg-white p-4 shadow-sm">
            <div className="flex flex-wrap items-center justify-between gap-3">
              {/* Granularity tabs */}
              <div className="inline-flex rounded-xl border border-slate-200 bg-slate-50 p-1 text-xs font-bold">
                {(
                  [
                    ['day', 'Theo ngày'],
                    ['week', 'Theo tuần'],
                    ['month', 'Theo tháng'],
                  ] as const
                ).map(([value, label]) => (
                  <button
                    key={value}
                    type="button"
                    onClick={() => handleSelectGranularity(value)}
                    className={`rounded-lg px-3.5 py-1.5 transition ${
                      granularity === value
                        ? 'bg-sky-600 text-white shadow-sm'
                        : 'text-slate-600 hover:text-slate-900'
                    }`}
                  >
                    {label}
                  </button>
                ))}
              </div>

              {/* Quick presets */}
              <div className="flex flex-wrap items-center gap-1.5 text-xs">
                {(
                  [
                    ['7d', '7 ngày'],
                    ['14d', '14 ngày'],
                    ['30d', '30 ngày'],
                    ['thisMonth', 'Tháng này'],
                    ['12w', '12 tuần'],
                    ['12m', '12 tháng'],
                  ] as const
                ).map(([preset, label]) => (
                  <button
                    key={preset}
                    type="button"
                    onClick={() => applyQuickPreset(preset)}
                    className="rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 font-semibold text-slate-600 transition hover:border-sky-300 hover:bg-sky-50 hover:text-sky-700"
                  >
                    {label}
                  </button>
                ))}
              </div>
            </div>

            {/* Custom Date Inputs */}
            <div className="mt-3 flex flex-wrap items-end gap-3 border-t border-slate-100 pt-3">
              <div className="flex items-center gap-1.5 text-xs font-semibold text-slate-500">
                <CalendarRange size={15} className="text-sky-600" />
                <span>Khoảng tùy chỉnh:</span>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <label className="flex items-center gap-1.5 text-xs font-medium text-slate-600">
                  Từ
                  <input
                    type="date"
                    value={fromDate}
                    onChange={(e) => setFromDate(e.target.value)}
                    className="rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-800 focus:border-sky-500 focus:outline-none"
                  />
                </label>
                <label className="flex items-center gap-1.5 text-xs font-medium text-slate-600">
                  Đến
                  <input
                    type="date"
                    value={toDate}
                    onChange={(e) => setToDate(e.target.value)}
                    className="rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-800 focus:border-sky-500 focus:outline-none"
                  />
                </label>
                <button
                  type="button"
                  onClick={handleApplyCustomRange}
                  className="rounded-lg bg-slate-900 px-3.5 py-1.5 text-xs font-bold text-white transition hover:bg-slate-800"
                >
                  Áp dụng
                </button>
              </div>
            </div>
          </div>

          {dashboardQuery.isPending ? (
            <Panel>
              <LoadingState message="Đang tổng hợp dữ liệu doanh thu và lợi nhuận..." />
            </Panel>
          ) : dashboardQuery.isError || !dashboardQuery.data?.isSuccess || !dashboard ? (
            <div
              role="alert"
              className="rounded-2xl border border-red-200 bg-red-50 px-5 py-4 text-sm text-red-700"
            >
              {dashboardQuery.data?.message ||
                getApiErrorMessage(dashboardQuery.error, 'Không thể tải dữ liệu phân tích nhà hàng.')}
            </div>
          ) : (
            <div className="space-y-6">
              {/* Cost Coverage Banner */}
              {(dashboard.summary.ordersMissingCost > 0 || dashboard.summary.ordersUsingFallbackCost > 0) && (
                <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-amber-200 bg-amber-50/90 px-4 py-3 text-xs text-amber-900">
                  <div className="flex items-start gap-2.5">
                    <AlertTriangle size={16} className="mt-0.5 shrink-0 text-amber-600" />
                    <div className="space-y-0.5 leading-relaxed">
                      {dashboard.summary.ordersMissingCost > 0 && (
                        <p>
                          Có <strong>{dashboard.summary.ordersMissingCost}</strong> đơn hoàn tất chứa món chưa khai báo{' '}
                          <strong>Giá vốn (CostPrice)</strong> (độ phủ giá vốn:{' '}
                          <strong>{dashboard.summary.costCoveragePercent.toFixed(1)}%</strong>). Các món thiếu giá vốn
                          tạm tính COGS = 0đ.
                        </p>
                      )}
                      {dashboard.summary.ordersUsingFallbackCost > 0 && (
                        <p className="text-amber-800/90">
                          {dashboard.summary.ordersUsingFallbackCost} đơn cũ chưa lưu giá vốn thời điểm đặt đang dùng{' '}
                          <strong>CostPrice hiện tại</strong> của món để ước tính lợi nhuận.
                        </p>
                      )}
                    </div>
                  </div>
                  <Link
                    to="/restaurant/menu"
                    className="inline-flex shrink-0 items-center gap-1.5 rounded-lg bg-amber-600 px-3 py-1.5 text-xs font-bold text-white transition hover:bg-amber-700"
                  >
                    <PackageOpen size={14} />
                    Cập nhật giá vốn
                  </Link>
                </div>
              )}

              {/* Primary KPI Cards */}
              <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
                <KpiCard
                  label="Doanh thu ròng"
                  value={money.format(dashboard.summary.netRevenue)}
                  subtext={
                    dashboard.summary.restaurantVoucherDiscount > 0
                      ? `Gộp ${money.format(dashboard.summary.grossFoodRevenue)} · Giảm quán -${money.format(dashboard.summary.restaurantVoucherDiscount)}`
                      : `Tiền món hoàn tất (chưa tính phí ship)`
                  }
                  icon={Wallet}
                  tone="sky"
                  growth={dashboard.summary.netRevenueGrowthPercent}
                />

                <KpiCard
                  label="Lợi nhuận gộp"
                  value={money.format(dashboard.summary.grossProfit)}
                  subtext={`Biên LN ${dashboard.summary.grossMarginPercent.toFixed(1)}% · Giá vốn ${money.format(dashboard.summary.costOfGoodsSold)}`}
                  icon={TrendingUp}
                  tone="emerald"
                  growth={dashboard.summary.grossProfitGrowthPercent}
                />

                <KpiCard
                  label="Đơn hoàn tất"
                  value={`${dashboard.summary.completedOrders.toLocaleString('vi-VN')} / ${dashboard.summary.totalOrders.toLocaleString('vi-VN')}`}
                  subtext={`Giá trị đơn TB (AOV): ${money.format(dashboard.summary.averageOrderValue)}`}
                  icon={ShoppingBag}
                  tone="violet"
                  growth={dashboard.summary.completedOrdersGrowthPercent}
                />

                <KpiCard
                  label="Tỷ lệ hủy đơn"
                  value={`${dashboard.summary.cancellationRatePercent.toFixed(2)}%`}
                  subtext={`${dashboard.summary.cancelledOrders} đơn hủy · Mất ~${money.format(dashboard.cancellationBreakdown.estimatedLostRevenue)}`}
                  icon={XCircle}
                  tone="rose"
                  deltaPoints={dashboard.summary.cancellationRateDeltaPercent}
                  invertTrend
                />
              </div>

              {/* Financial Breakdown Formula Strip */}
              <div className="grid gap-3 rounded-2xl border border-slate-200/80 bg-white p-4 shadow-sm sm:grid-cols-2 lg:grid-cols-5">
                <MiniStat label="Doanh thu gộp tiền món" value={money.format(dashboard.summary.grossFoodRevenue)} />
                <MiniStat
                  label="Voucher quán chịu"
                  value={`-${money.format(dashboard.summary.restaurantVoucherDiscount)}`}
                  accent="text-rose-600"
                />
                <MiniStat
                  label="Voucher sàn trợ giá"
                  value={money.format(dashboard.summary.platformVoucherDiscount)}
                  accent="text-sky-600"
                  hint="Không trừ doanh thu quán"
                />
                <MiniStat
                  label="Giá vốn hàng bán (COGS)"
                  value={money.format(dashboard.summary.costOfGoodsSold)}
                  accent="text-amber-700"
                />
                <MiniStat
                  label="Biên lợi nhuận gộp"
                  value={`${dashboard.summary.grossMarginPercent.toFixed(2)}%`}
                  accent="text-emerald-700"
                />
              </div>

              {/* Main Chart Panel */}
              <Panel
                title="Biểu đồ Doanh thu ròng & Lợi nhuận gộp"
                subtitle="Doanh thu ròng = Tiền món đơn hoàn tất − Voucher quán chịu. Lợi nhuận gộp = Doanh thu ròng − Giá vốn (COGS)."
                action={
                  <button
                    type="button"
                    onClick={() => setShowSeriesTable((v) => !v)}
                    className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-xs font-semibold text-slate-600 transition hover:border-sky-300 hover:text-sky-700"
                  >
                    {showSeriesTable ? <ChevronUp size={14} /> : <ChevronDown size={14} />}
                    {showSeriesTable ? 'Ẩn bảng chi tiết' : 'Xem bảng chi tiết'}
                  </button>
                }
              >
                <div className="p-5">
                  <RevenueProfitChart points={dashboard.series} />
                </div>

                {showSeriesTable && (
                  <div className="overflow-x-auto border-t border-slate-100">
                    <table className="w-full text-left text-xs">
                      <thead className="bg-slate-50 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                        <tr>
                          <th className="px-4 py-3">Kỳ</th>
                          <th className="px-4 py-3 text-right">Hoàn tất</th>
                          <th className="px-4 py-3 text-right">Hủy</th>
                          <th className="px-4 py-3 text-right">Tỷ lệ hủy</th>
                          <th className="px-4 py-3 text-right">DT ròng</th>
                          <th className="px-4 py-3 text-right">Giá vốn</th>
                          <th className="px-4 py-3 text-right">Lợi nhuận gộp</th>
                          <th className="px-4 py-3 text-right">Biên LN</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100 tabular-nums">
                        {dashboard.series.map((row) => (
                          <tr key={row.periodKey} className="hover:bg-slate-50/70">
                            <td className="px-4 py-2.5 font-semibold text-slate-800">{row.label}</td>
                            <td className="px-4 py-2.5 text-right text-slate-700">{row.completedOrders}</td>
                            <td className="px-4 py-2.5 text-right text-rose-600">{row.cancelledOrders}</td>
                            <td className="px-4 py-2.5 text-right text-slate-600">
                              {row.cancellationRatePercent.toFixed(1)}%
                            </td>
                            <td className="px-4 py-2.5 text-right font-semibold text-sky-700">
                              {money.format(row.netRevenue)}
                            </td>
                            <td className="px-4 py-2.5 text-right text-amber-700">
                              {money.format(row.costOfGoodsSold)}
                            </td>
                            <td
                              className={`px-4 py-2.5 text-right font-bold ${
                                row.grossProfit >= 0 ? 'text-emerald-700' : 'text-rose-700'
                              }`}
                            >
                              {money.format(row.grossProfit)}
                            </td>
                            <td className="px-4 py-2.5 text-right text-slate-700">
                              {row.grossMarginPercent.toFixed(1)}%
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </Panel>

              {/* Top Products & Cancellation Analysis */}
              <div className="grid gap-6 xl:grid-cols-[1.45fr_0.95fr]">
                <Panel
                  title="Top món bán chạy & Hiệu quả lợi nhuận"
                  subtitle="Thống kê sản lượng, doanh thu ròng, lợi nhuận gộp và mức ảnh hưởng hủy/hết món"
                  action={
                    <div className="inline-flex rounded-xl border border-slate-200 bg-slate-50 p-0.5 text-[11px] font-bold">
                      {(
                        [
                          ['quantity', 'Bán chạy'],
                          ['profit', 'Lãi cao'],
                          ['cancellation', 'Bị hủy'],
                        ] as const
                      ).map(([key, label]) => (
                        <button
                          key={key}
                          type="button"
                          onClick={() => setProductSort(key)}
                          className={`rounded-lg px-2.5 py-1 transition ${
                            productSort === key
                              ? 'bg-white text-sky-700 shadow-sm'
                              : 'text-slate-500 hover:text-slate-800'
                          }`}
                        >
                          {label}
                        </button>
                      ))}
                    </div>
                  }
                >
                  {sortedProducts.length === 0 ? (
                    <EmptyState
                      icon={PackageOpen}
                      title="Chưa có món nào phát sinh trong kỳ"
                      description="Khi có đơn hàng hoàn tất hoặc hủy trong khoảng thời gian đã chọn, bảng xếp hạng món sẽ hiển thị tại đây."
                    />
                  ) : (
                    <div className="overflow-x-auto">
                      <table className="w-full text-left text-xs">
                        <thead className="bg-slate-50 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                          <tr>
                            <th className="px-4 py-3">Món ăn</th>
                            <th className="px-3 py-3 text-right">SL bán</th>
                            <th className="px-3 py-3 text-right">DT ròng</th>
                            <th className="px-3 py-3 text-right">Lãi gộp</th>
                            <th className="px-3 py-3 text-right">Biên LN</th>
                            <th className="px-4 py-3 text-right">Hủy / Hết món</th>
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-100 tabular-nums">
                          {sortedProducts.map((item, idx) => (
                            <tr key={item.productId} className="hover:bg-slate-50/80">
                              <td className="px-4 py-3">
                                <div className="flex items-center gap-3">
                                  <span
                                    className={`flex h-6 w-6 shrink-0 items-center justify-center rounded-lg text-[11px] font-extrabold ${
                                      idx === 0
                                        ? 'bg-amber-100 text-amber-800'
                                        : idx === 1
                                          ? 'bg-slate-200 text-slate-700'
                                          : idx === 2
                                            ? 'bg-orange-100 text-orange-700'
                                            : 'bg-slate-100 text-slate-500'
                                    }`}
                                  >
                                    {idx + 1}
                                  </span>
                                  {item.productImage ? (
                                    <img
                                      src={getImageUrl(item.productImage)}
                                      alt={item.productName}
                                      className="h-9 w-9 shrink-0 rounded-lg border border-slate-200 object-cover"
                                    />
                                  ) : (
                                    <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-400">
                                      <PackageOpen size={15} />
                                    </span>
                                  )}
                                  <div className="min-w-0">
                                    <p className="max-w-[180px] truncate font-bold text-slate-900">
                                      {item.productName}
                                    </p>
                                    <p className="flex items-center gap-1.5 text-[11px] text-slate-500">
                                      <span>{item.categoryName || 'Thực đơn'}</span>
                                      {item.hasMissingCost && (
                                        <span className="rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-semibold text-amber-800">
                                          Thiếu giá vốn
                                        </span>
                                      )}
                                    </p>
                                  </div>
                                </div>
                              </td>
                              <td className="px-3 py-3 text-right font-bold text-slate-900">
                                {item.quantitySold}
                                <span className="block text-[10px] font-normal text-slate-400">
                                  {item.orderCount} đơn
                                </span>
                              </td>
                              <td className="px-3 py-3 text-right font-semibold text-sky-700">
                                {money.format(item.netRevenue)}
                              </td>
                              <td
                                className={`px-3 py-3 text-right font-bold ${
                                  item.grossProfit >= 0 ? 'text-emerald-700' : 'text-rose-700'
                                }`}
                              >
                                {money.format(item.grossProfit)}
                              </td>
                              <td className="px-3 py-3 text-right">
                                <span
                                  className={`inline-flex rounded-full px-2 py-0.5 text-[11px] font-bold ${
                                    item.grossMarginPercent >= 40
                                      ? 'bg-emerald-50 text-emerald-700'
                                      : item.grossMarginPercent >= 20
                                        ? 'bg-sky-50 text-sky-700'
                                        : 'bg-amber-50 text-amber-700'
                                  }`}
                                >
                                  {item.grossMarginPercent.toFixed(1)}%
                                </span>
                              </td>
                              <td className="px-4 py-3 text-right">
                                {item.cancelledQuantity + item.removedOutOfStockCount > 0 ? (
                                  <span className="inline-flex flex-col items-end">
                                    <span className="font-bold text-rose-600">
                                      {item.cancelledQuantity} hủy
                                      {item.removedOutOfStockCount > 0
                                        ? ` · ${item.removedOutOfStockCount} hết`
                                        : ''}
                                    </span>
                                    <span className="text-[10px] text-slate-400">
                                      {item.cancellationImpactRatePercent.toFixed(1)}% lượng đặt
                                    </span>
                                  </span>
                                ) : (
                                  <span className="text-slate-400">0</span>
                                )}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </Panel>

                {/* Cancellation Analysis Panel */}
                <Panel
                  title="Phân tích tỷ lệ hủy đơn"
                  subtitle="Theo nguồn hủy và nguyên nhân phổ biến"
                >
                  <div className="space-y-5 p-5">
                    <div className="flex items-center justify-between rounded-2xl border border-rose-100 bg-rose-50/70 p-4">
                      <div>
                        <p className="text-xs font-bold uppercase tracking-wider text-rose-700">
                          Tỷ lệ hủy trong kỳ
                        </p>
                        <p className="mt-1 font-display text-3xl font-extrabold tabular-nums text-rose-700">
                          {dashboard.cancellationBreakdown.cancellationRatePercent.toFixed(2)}%
                        </p>
                        <p className="mt-0.5 text-xs text-rose-800/80">
                          {dashboard.cancellationBreakdown.cancelledOrders} /{' '}
                          {dashboard.cancellationBreakdown.totalOrders} đơn bị hủy
                        </p>
                      </div>
                      <div className="text-right">
                        <p className="text-[11px] font-semibold text-slate-500">Doanh thu ước tính mất</p>
                        <p className="mt-1 font-display text-base font-extrabold tabular-nums text-slate-900">
                          {money.format(dashboard.cancellationBreakdown.estimatedLostRevenue)}
                        </p>
                      </div>
                    </div>

                    {dashboard.cancellationBreakdown.cancelledOrders === 0 ? (
                      <div className="rounded-xl border border-emerald-100 bg-emerald-50/70 p-4 text-center text-xs font-semibold text-emerald-700">
                        Tuyệt vời! Không có đơn hàng nào bị hủy trong khoảng thời gian này.
                      </div>
                    ) : (
                      <>
                        <div>
                          <p className="mb-3 text-xs font-bold uppercase tracking-wider text-slate-500">
                            Phân bố theo nguồn hủy
                          </p>
                          <div className="space-y-3">
                            {dashboard.cancellationBreakdown.byActor.map((actor) => {
                              const barColor =
                                actor.actor === 'Restaurant'
                                  ? 'bg-rose-500'
                                  : actor.actor === 'Customer'
                                    ? 'bg-amber-500'
                                    : actor.actor === 'Shipper'
                                      ? 'bg-violet-500'
                                      : 'bg-slate-500';
                              return (
                                <ProgressBar
                                  key={actor.actor}
                                  label={`${actor.label} (${actor.count} đơn)`}
                                  value={actor.sharePercent}
                                  color={barColor}
                                />
                              );
                            })}
                          </div>
                        </div>

                        <div className="border-t border-slate-100 pt-4">
                          <p className="mb-2.5 text-xs font-bold uppercase tracking-wider text-slate-500">
                            Lý do hủy phổ biến
                          </p>
                          <div className="space-y-2">
                            {dashboard.cancellationBreakdown.topReasons.map((item) => (
                              <div
                                key={item.reason}
                                className="flex items-center justify-between gap-3 rounded-xl border border-slate-100 bg-slate-50/70 px-3 py-2 text-xs"
                              >
                                <span className="truncate font-medium text-slate-700" title={item.reason}>
                                  {item.reason}
                                </span>
                                <span className="shrink-0 font-bold tabular-nums text-slate-900">
                                  {item.count} <span className="font-normal text-slate-400">({item.sharePercent.toFixed(0)}%)</span>
                                </span>
                              </div>
                            ))}
                          </div>
                        </div>
                      </>
                    )}
                  </div>
                </Panel>
              </div>

              {/* Peak Hours & Day-of-Week Panel */}
              <Panel
                title="Khung giờ cao điểm & Lưu lượng theo tuần"
                subtitle="Hỗ trợ chủ quán bố trí nhân sự bếp và chuẩn bị nguyên liệu trước giờ cao điểm"
                action={
                  <button
                    type="button"
                    onClick={() => void handleExport('excel')}
                    disabled={exportingType !== null}
                    className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-600 transition hover:border-sky-300 hover:text-sky-700"
                  >
                    <Download size={13} />
                    Tải bảng giờ (Excel)
                  </button>
                }
              >
                <div className="p-5">
                  <PeakHoursChart
                    peakHours={dashboard.peakHours}
                    dayOfWeekStats={dashboard.dayOfWeekStats}
                    highlight={dashboard.peakHourHighlight}
                  />
                </div>
              </Panel>
            </div>
          )}
        </>
      )}
    </RestaurantLayout>
  );
}

function KpiCard({
  label,
  value,
  subtext,
  icon: Icon,
  tone,
  growth,
  deltaPoints,
  invertTrend = false,
}: {
  label: string;
  value: string;
  subtext: string;
  icon: typeof Wallet;
  tone: 'sky' | 'emerald' | 'violet' | 'rose';
  growth?: number | null;
  deltaPoints?: number;
  invertTrend?: boolean;
}) {
  const iconTone = {
    sky: 'bg-sky-50 text-sky-600 ring-1 ring-sky-100',
    emerald: 'bg-emerald-50 text-emerald-600 ring-1 ring-emerald-100',
    violet: 'bg-violet-50 text-violet-600 ring-1 ring-violet-100',
    rose: 'bg-rose-50 text-rose-600 ring-1 ring-rose-100',
  }[tone];

  const trendVal = deltaPoints !== undefined ? deltaPoints : growth;
  const hasTrend = trendVal !== undefined && trendVal !== null;
  const isPositiveNumber = (trendVal ?? 0) >= 0;
  const isGood = invertTrend ? !isPositiveNumber : isPositiveNumber;

  return (
    <div className="rounded-2xl border border-slate-200/80 bg-white p-5 shadow-sm transition hover:-translate-y-0.5 hover:shadow-md">
      <div className="mb-3 flex items-start justify-between gap-2">
        <span className={`inline-flex h-10 w-10 items-center justify-center rounded-xl ${iconTone}`}>
          <Icon size={19} />
        </span>
        {hasTrend && (
          <span
            className={`inline-flex items-center gap-0.5 rounded-full px-2 py-0.5 text-[11px] font-bold tabular-nums ${
              trendVal === 0
                ? 'bg-slate-100 text-slate-600'
                : isGood
                  ? 'bg-emerald-50 text-emerald-700'
                  : 'bg-rose-50 text-rose-700'
            }`}
          >
            {isPositiveNumber ? <ArrowUpRight size={13} /> : <ArrowDownRight size={13} />}
            {isPositiveNumber ? '+' : ''}
            {trendVal!.toFixed(1)}
            {deltaPoints !== undefined ? ' đ%' : '%'}
          </span>
        )}
      </div>
      <p className="font-display text-2xl font-extrabold tabular-nums tracking-tight text-slate-900">
        {value}
      </p>
      <p className="mt-1 text-xs font-bold text-slate-700">{label}</p>
      <p className="mt-1 text-[11px] leading-relaxed text-slate-500">{subtext}</p>
    </div>
  );
}

function MiniStat({
  label,
  value,
  accent = 'text-slate-900',
  hint,
}: {
  label: string;
  value: string;
  accent?: string;
  hint?: string;
}) {
  return (
    <div className="rounded-xl bg-slate-50/70 px-3.5 py-2.5">
      <p className="flex items-center gap-1 text-[11px] font-semibold text-slate-500">
        <Percent size={11} className="opacity-60" />
        {label}
      </p>
      <p className={`mt-1 font-display text-sm font-extrabold tabular-nums ${accent}`}>{value}</p>
      {hint && <p className="mt-0.5 text-[10px] text-slate-400">{hint}</p>}
    </div>
  );
}
