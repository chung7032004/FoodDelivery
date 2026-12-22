import { useMemo, useState } from 'react';
import { Calendar, Clock3, Flame, TrendingUp } from 'lucide-react';
import type { DayOfWeekStat, PeakHourHighlight, PeakHourStat } from '@/types';

const vndFormatter = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

interface PeakHoursChartProps {
  peakHours: PeakHourStat[];
  dayOfWeekStats: DayOfWeekStat[];
  highlight: PeakHourHighlight | null;
}

export function PeakHoursChart({
  peakHours,
  dayOfWeekStats,
  highlight,
}: PeakHoursChartProps) {
  const [metric, setMetric] = useState<'orders' | 'revenue'>('orders');
  const [hoveredHour, setHoveredHour] = useState<number | null>(null);

  const maxHourValue = useMemo(() => {
    const vals = peakHours.map((h) => (metric === 'orders' ? h.totalOrders : h.netRevenue));
    return Math.max(1, ...vals);
  }, [peakHours, metric]);

  const maxDayOrders = useMemo(
    () => Math.max(1, ...dayOfWeekStats.map((d) => d.totalOrders)),
    [dayOfWeekStats]
  );

  const activeHour = hoveredHour !== null ? peakHours[hoveredHour] : null;
  const peakThreshold = maxHourValue * 0.72;

  return (
    <div className="space-y-5">
      {/* Highlights */}
      {highlight && (
        <div className="grid gap-3 sm:grid-cols-3">
          <div className="flex items-center gap-3 rounded-xl border border-orange-100 bg-orange-50/70 px-4 py-3">
            <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-orange-500 text-white shadow-sm">
              <Flame size={17} />
            </span>
            <div className="min-w-0">
              <p className="text-[11px] font-bold uppercase tracking-wider text-orange-700">
                Giờ đông đơn nhất
              </p>
              <p className="truncate font-display text-sm font-extrabold text-slate-900">
                {highlight.busiestHourLabel}
              </p>
              <p className="text-xs text-slate-600">{highlight.busiestHourOrders} đơn hàng</p>
            </div>
          </div>

          <div className="flex items-center gap-3 rounded-xl border border-sky-100 bg-sky-50/70 px-4 py-3">
            <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-sky-600 text-white shadow-sm">
              <TrendingUp size={17} />
            </span>
            <div className="min-w-0">
              <p className="text-[11px] font-bold uppercase tracking-wider text-sky-700">
                Giờ doanh thu đỉnh
              </p>
              <p className="truncate font-display text-sm font-extrabold text-slate-900">
                {highlight.topRevenueHourLabel}
              </p>
              <p className="text-xs text-slate-600">
                {vndFormatter.format(highlight.topRevenueHourAmount)}
              </p>
            </div>
          </div>

          <div className="flex items-center gap-3 rounded-xl border border-violet-100 bg-violet-50/70 px-4 py-3">
            <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-violet-600 text-white shadow-sm">
              <Calendar size={17} />
            </span>
            <div className="min-w-0">
              <p className="text-[11px] font-bold uppercase tracking-wider text-violet-700">
                Ngày bận nhất tuần
              </p>
              <p className="truncate font-display text-sm font-extrabold text-slate-900">
                {highlight.busiestDayLabel}
              </p>
              <p className="text-xs text-slate-600">{highlight.busiestDayOrders} đơn hàng</p>
            </div>
          </div>
        </div>
      )}

      {/* Metric Toggle */}
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="flex items-center gap-1.5 text-xs font-semibold text-slate-500">
          <Clock3 size={14} className="text-sky-600" />
          Phân bố đơn hàng theo 24 khung giờ (giờ địa phương)
        </p>
        <div className="inline-flex rounded-xl border border-slate-200 bg-slate-50 p-0.5 text-xs font-semibold">
          <button
            type="button"
            onClick={() => setMetric('orders')}
            className={`rounded-lg px-3 py-1 transition ${
              metric === 'orders'
                ? 'bg-white text-sky-700 shadow-sm'
                : 'text-slate-500 hover:text-slate-800'
            }`}
          >
            Số đơn
          </button>
          <button
            type="button"
            onClick={() => setMetric('revenue')}
            className={`rounded-lg px-3 py-1 transition ${
              metric === 'revenue'
                ? 'bg-white text-sky-700 shadow-sm'
                : 'text-slate-500 hover:text-slate-800'
            }`}
          >
            Doanh thu
          </button>
        </div>
      </div>

      {/* 24-Hour Vertical Bar Chart */}
      <div className="overflow-x-auto pb-1">
        <div
          className="grid min-w-[600px] grid-cols-24 items-end gap-1.5 rounded-xl border border-slate-100 bg-slate-50/60 px-3 pb-3 pt-6"
          style={{ gridTemplateColumns: 'repeat(24, minmax(0, 1fr))' }}
          onMouseLeave={() => setHoveredHour(null)}
        >
          {peakHours.map((slot) => {
            const val = metric === 'orders' ? slot.totalOrders : slot.netRevenue;
            const pct = val > 0 ? Math.max(8, Math.round((val / maxHourValue) * 100)) : 2;
            const isPeak = val > 0 && val >= peakThreshold;
            const isHovered = hoveredHour === slot.hour;

            return (
              <div
                key={slot.hour}
                onMouseEnter={() => setHoveredHour(slot.hour)}
                className="group flex cursor-pointer flex-col items-center"
              >
                <div className="flex h-36 w-full items-end justify-center">
                  <div
                    className={`w-full max-w-[18px] rounded-t-md transition-all duration-200 ${
                      val === 0
                        ? 'bg-slate-200/70'
                        : isPeak
                          ? 'bg-gradient-to-t from-orange-500 to-amber-400 shadow-sm shadow-orange-500/30'
                          : 'bg-gradient-to-t from-sky-600 to-sky-400'
                    } ${isHovered ? 'scale-x-110 brightness-110' : 'opacity-90'}`}
                    style={{ height: `${pct}%` }}
                    title={`${slot.timeSlotLabel}: ${slot.totalOrders} đơn`}
                  />
                </div>
                <span
                  className={`mt-2 text-[10px] tabular-nums ${
                    isHovered
                      ? 'font-bold text-slate-900'
                      : slot.hour % 2 === 0
                        ? 'font-medium text-slate-500'
                        : 'text-slate-400'
                  }`}
                >
                  {String(slot.hour).padStart(2, '0')}h
                </span>
              </div>
            );
          })}
        </div>
      </div>

      {/* Hover Info */}
      <div className="rounded-xl border border-slate-200/80 bg-white px-4 py-2.5 text-xs">
        {activeHour ? (
          <div className="flex flex-wrap items-center justify-between gap-2 tabular-nums">
            <span className="font-bold text-slate-900">
              Khung giờ {activeHour.timeSlotLabel}
            </span>
            <div className="flex flex-wrap items-center gap-4">
              <span className="text-slate-600">
                Tổng đơn: <strong className="text-slate-900">{activeHour.totalOrders}</strong> ({activeHour.shareOfOrdersPercent.toFixed(1)}%)
              </span>
              <span className="text-emerald-700">
                Hoàn tất: <strong>{activeHour.completedOrders}</strong>
              </span>
              <span className="text-rose-600">
                Hủy: <strong>{activeHour.cancelledOrders}</strong>
              </span>
              <span className="text-sky-700">
                DT ròng: <strong>{vndFormatter.format(activeHour.netRevenue)}</strong>
              </span>
              <span className="text-emerald-700">
                Lãi gộp: <strong>{vndFormatter.format(activeHour.grossProfit)}</strong>
              </span>
            </div>
          </div>
        ) : (
          <p className="text-slate-500">
            Cột màu cam đánh dấu khung giờ cao điểm (từ 72% mức đỉnh trở lên). Di chuột vào từng khung giờ để xem chi tiết.
          </p>
        )}
      </div>

      {/* Day of Week Strip */}
      <div className="border-t border-slate-100 pt-4">
        <p className="mb-3 text-xs font-bold uppercase tracking-wider text-slate-500">
          Lưu lượng theo thứ trong tuần
        </p>
        <div className="grid gap-2.5 sm:grid-cols-7">
          {dayOfWeekStats.map((day) => {
            const pct = day.totalOrders > 0 ? Math.max(10, Math.round((day.totalOrders / maxDayOrders) * 100)) : 0;
            const isTop = highlight?.busiestDayLabel === day.label && day.totalOrders > 0;
            return (
              <div
                key={day.dayOfWeek}
                className={`rounded-xl border p-3 transition ${
                  isTop
                    ? 'border-sky-200 bg-sky-50/70'
                    : 'border-slate-200/70 bg-white'
                }`}
              >
                <div className="flex items-center justify-between text-xs">
                  <span className={`font-bold ${isTop ? 'text-sky-800' : 'text-slate-700'}`}>
                    {day.label}
                  </span>
                  <span className="font-bold tabular-nums text-slate-900">
                    {day.totalOrders}
                  </span>
                </div>
                <div className="my-2 h-1.5 overflow-hidden rounded-full bg-slate-100">
                  <div
                    className={`h-full rounded-full ${isTop ? 'bg-sky-600' : 'bg-sky-400'}`}
                    style={{ width: `${pct}%` }}
                  />
                </div>
                <p className="truncate text-[11px] tabular-nums text-slate-500">
                  {vndFormatter.format(day.netRevenue)}
                </p>
              </div>
            );
          })}
        </div>
      </div>
    </div>
  );
}
