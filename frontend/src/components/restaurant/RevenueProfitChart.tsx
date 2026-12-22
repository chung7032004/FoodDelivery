import { useMemo, useState } from 'react';
import { BarChart3, LineChart } from 'lucide-react';
import type { RestaurantRevenuePoint } from '@/types';

const vndFormatter = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

function formatCompactMoney(value: number): string {
  const abs = Math.abs(value);
  const sign = value < 0 ? '-' : '';
  if (abs >= 1_000_000_000) return `${sign}${(abs / 1_000_000_000).toFixed(1)}T`;
  if (abs >= 1_000_000) return `${sign}${(abs / 1_000_000).toFixed(1)}Tr`;
  if (abs >= 1_000) return `${sign}${Math.round(abs / 1_000)}k`;
  return `${sign}${Math.round(abs)}`;
}

interface RevenueProfitChartProps {
  points: RestaurantRevenuePoint[];
}

export function RevenueProfitChart({ points }: RevenueProfitChartProps) {
  const [chartType, setChartType] = useState<'bar' | 'line'>('bar');
  const [showCogs, setShowCogs] = useState(false);
  const [hoveredIndex, setHoveredIndex] = useState<number | null>(null);

  const chartMetrics = useMemo(() => {
    const values = points.flatMap((p) => [
      p.netRevenue,
      p.grossProfit,
      ...(showCogs ? [p.costOfGoodsSold] : []),
    ]);
    const rawMax = Math.max(100_000, ...values, 0);
    const rawMin = Math.min(0, ...values);
    const maxVal = rawMax * 1.12;
    const minVal = rawMin < 0 ? rawMin * 1.12 : 0;
    const range = Math.max(1, maxVal - minVal);
    return { maxVal, minVal, range };
  }, [points, showCogs]);

  const width = 820;
  const height = 290;
  const padLeft = 64;
  const padRight = 20;
  const padTop = 20;
  const padBottom = 42;
  const plotWidth = width - padLeft - padRight;
  const plotHeight = height - padTop - padBottom;

  const yOf = (value: number) =>
    padTop + ((chartMetrics.maxVal - value) / chartMetrics.range) * plotHeight;
  const zeroY = yOf(0);

  const ticks = useMemo(() => {
    const count = 4;
    return Array.from({ length: count + 1 }, (_, i) => {
      const ratio = i / count;
      const val = chartMetrics.maxVal - ratio * chartMetrics.range;
      return { value: val, y: padTop + ratio * plotHeight };
    });
  }, [chartMetrics, plotHeight]);

  const stepX = points.length > 0 ? plotWidth / points.length : plotWidth;
  const xCenter = (index: number) =>
    points.length === 1
      ? padLeft + plotWidth / 2
      : padLeft + stepX * index + stepX / 2;

  const buildPolyline = (getter: (p: RestaurantRevenuePoint) => number) =>
    points.map((p, i) => `${xCenter(i)},${yOf(getter(p))}`).join(' ');

  const buildAreaPath = (getter: (p: RestaurantRevenuePoint) => number) => {
    if (points.length === 0) return '';
    const coords = points.map((p, i) => `${xCenter(i)},${yOf(getter(p))}`);
    const firstX = xCenter(0);
    const lastX = xCenter(points.length - 1);
    return `M ${firstX},${zeroY} L ${coords.join(' L ')} L ${lastX},${zeroY} Z`;
  };

  const activePoint = hoveredIndex !== null ? points[hoveredIndex] : null;
  const labelStride = Math.max(1, Math.ceil(points.length / 8));

  if (points.length === 0) {
    return (
      <div className="flex h-64 items-center justify-center text-sm text-slate-500">
        Chưa có dữ liệu trong khoảng thời gian đã chọn.
      </div>
    );
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-4 text-xs font-semibold text-slate-600">
          <span className="inline-flex items-center gap-2">
            <span className="h-2.5 w-2.5 rounded-full bg-sky-500" />
            Doanh thu ròng
          </span>
          <span className="inline-flex items-center gap-2">
            <span className="h-2.5 w-2.5 rounded-full bg-emerald-500" />
            Lợi nhuận gộp
          </span>
          <label className="inline-flex cursor-pointer items-center gap-1.5 text-slate-500 hover:text-slate-800">
            <input
              type="checkbox"
              checked={showCogs}
              onChange={(e) => setShowCogs(e.target.checked)}
              className="h-3.5 w-3.5 rounded border-slate-300 text-amber-500 focus:ring-amber-400"
            />
            <span className="inline-flex items-center gap-1.5">
              <span className="h-2.5 w-2.5 rounded-full bg-amber-500" />
              Giá vốn (COGS)
            </span>
          </label>
        </div>

        <div className="inline-flex rounded-xl border border-slate-200 bg-slate-50 p-0.5 text-xs font-semibold">
          <button
            type="button"
            onClick={() => setChartType('bar')}
            className={`inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 transition ${
              chartType === 'bar'
                ? 'bg-white text-sky-700 shadow-sm'
                : 'text-slate-500 hover:text-slate-800'
            }`}
          >
            <BarChart3 size={14} />
            Cột
          </button>
          <button
            type="button"
            onClick={() => setChartType('line')}
            className={`inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 transition ${
              chartType === 'line'
                ? 'bg-white text-sky-700 shadow-sm'
                : 'text-slate-500 hover:text-slate-800'
            }`}
          >
            <LineChart size={14} />
            Đường
          </button>
        </div>
      </div>

      <div className="relative overflow-x-auto">
        <svg
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label="Biểu đồ doanh thu ròng và lợi nhuận gộp"
          className="h-72 min-w-[640px] w-full select-none"
          onMouseLeave={() => setHoveredIndex(null)}
        >
          <defs>
            <linearGradient id="revAreaFill" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="#0ea5e9" stopOpacity="0.22" />
              <stop offset="100%" stopColor="#0ea5e9" stopOpacity="0.01" />
            </linearGradient>
            <linearGradient id="profitAreaFill" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="#10b981" stopOpacity="0.22" />
              <stop offset="100%" stopColor="#10b981" stopOpacity="0.01" />
            </linearGradient>
          </defs>

          {/* Grid lines & Y-axis ticks */}
          {ticks.map((tick, idx) => (
            <g key={idx}>
              <line
                x1={padLeft}
                x2={width - padRight}
                y1={tick.y}
                y2={tick.y}
                stroke="#e2e8f0"
                strokeDasharray="4 4"
              />
              <text
                x={padLeft - 8}
                y={tick.y + 4}
                textAnchor="end"
                fill="#64748b"
                fontSize="10.5"
              >
                {formatCompactMoney(tick.value)}
              </text>
            </g>
          ))}

          {/* Baseline */}
          <line
            x1={padLeft}
            x2={width - padRight}
            y1={zeroY}
            y2={zeroY}
            stroke="#cbd5e1"
            strokeWidth="1.2"
          />

          {/* Hover column highlight */}
          {hoveredIndex !== null && (
            <rect
              x={padLeft + hoveredIndex * stepX}
              y={padTop}
              width={stepX}
              height={plotHeight}
              fill="#f1f5f9"
              opacity="0.7"
              rx="6"
            />
          )}

          {chartType === 'bar' ? (
            points.map((point, index) => {
              const seriesCount = showCogs ? 3 : 2;
              const groupWidth = Math.min(44, Math.max(12, stepX * 0.68));
              const gap = 3;
              const barW = Math.max(4, (groupWidth - gap * (seriesCount - 1)) / seriesCount);
              const startX = xCenter(index) - groupWidth / 2;

              const bars = [
                { val: point.netRevenue, color: '#0ea5e9' },
                { val: point.grossProfit, color: point.grossProfit >= 0 ? '#10b981' : '#f43f5e' },
                ...(showCogs ? [{ val: point.costOfGoodsSold, color: '#f59e0b' }] : []),
              ];

              return (
                <g key={point.periodKey}>
                  {bars.map((bar, bIdx) => {
                    const yVal = yOf(bar.val);
                    const topY = Math.min(yVal, zeroY);
                    const barH = Math.max(bar.val === 0 ? 0 : 2, Math.abs(zeroY - yVal));
                    return (
                      <rect
                        key={bIdx}
                        x={startX + bIdx * (barW + gap)}
                        y={topY}
                        width={barW}
                        height={barH}
                        rx="3"
                        fill={bar.color}
                        opacity={hoveredIndex === null || hoveredIndex === index ? 0.95 : 0.45}
                      />
                    );
                  })}
                </g>
              );
            })
          ) : (
            <>
              <path d={buildAreaPath((p) => p.netRevenue)} fill="url(#revAreaFill)" />
              <path d={buildAreaPath((p) => p.grossProfit)} fill="url(#profitAreaFill)" />
              <polyline
                points={buildPolyline((p) => p.netRevenue)}
                fill="none"
                stroke="#0ea5e9"
                strokeWidth="2.8"
                strokeLinejoin="round"
                strokeLinecap="round"
              />
              <polyline
                points={buildPolyline((p) => p.grossProfit)}
                fill="none"
                stroke="#10b981"
                strokeWidth="2.8"
                strokeLinejoin="round"
                strokeLinecap="round"
              />
              {showCogs && (
                <polyline
                  points={buildPolyline((p) => p.costOfGoodsSold)}
                  fill="none"
                  stroke="#f59e0b"
                  strokeWidth="2.2"
                  strokeDasharray="5 4"
                  strokeLinejoin="round"
                  strokeLinecap="round"
                />
              )}
              {points.map((point, index) => {
                const cx = xCenter(index);
                const isHovered = hoveredIndex === index;
                return (
                  <g key={point.periodKey}>
                    <circle
                      cx={cx}
                      cy={yOf(point.netRevenue)}
                      r={isHovered ? 5.5 : 3.5}
                      fill="#0ea5e9"
                      stroke="#fff"
                      strokeWidth="1.5"
                    />
                    <circle
                      cx={cx}
                      cy={yOf(point.grossProfit)}
                      r={isHovered ? 5.5 : 3.5}
                      fill={point.grossProfit >= 0 ? '#10b981' : '#f43f5e'}
                      stroke="#fff"
                      strokeWidth="1.5"
                    />
                  </g>
                );
              })}
            </>
          )}

          {/* X-axis labels & invisible hover targets */}
          {points.map((point, index) => {
            const showLabel =
              index === 0 || index === points.length - 1 || index % labelStride === 0;
            return (
              <g key={`hit-${point.periodKey}`}>
                {showLabel && (
                  <text
                    x={xCenter(index)}
                    y={height - 14}
                    textAnchor="middle"
                    fill={hoveredIndex === index ? '#0f172a' : '#64748b'}
                    fontWeight={hoveredIndex === index ? 700 : 500}
                    fontSize="10.5"
                  >
                    {point.label}
                  </text>
                )}
                <rect
                  x={padLeft + index * stepX}
                  y={padTop}
                  width={stepX}
                  height={plotHeight + padBottom}
                  fill="transparent"
                  className="cursor-pointer"
                  onMouseEnter={() => setHoveredIndex(index)}
                />
              </g>
            );
          })}
        </svg>
      </div>

      {/* Interactive Detail Strip */}
      <div className="rounded-xl border border-slate-200/80 bg-slate-50/70 px-4 py-3 text-xs">
        {activePoint ? (
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <span className="font-bold text-slate-900">Kỳ {activePoint.label}</span>
              <span className="ml-2 text-slate-500">
                ({activePoint.completedOrders} hoàn tất · {activePoint.cancelledOrders} hủy · tỷ lệ hủy{' '}
                {activePoint.cancellationRatePercent.toFixed(1)}%)
              </span>
            </div>
            <div className="flex flex-wrap items-center gap-4 tabular-nums">
              <span className="text-slate-600">
                DT gộp: <strong className="text-slate-900">{vndFormatter.format(activePoint.grossFoodRevenue)}</strong>
              </span>
              {activePoint.restaurantVoucherDiscount > 0 && (
                <span className="text-rose-600">
                  Giảm quán: <strong>-{vndFormatter.format(activePoint.restaurantVoucherDiscount)}</strong>
                </span>
              )}
              <span className="text-sky-700">
                DT ròng: <strong>{vndFormatter.format(activePoint.netRevenue)}</strong>
              </span>
              <span className="text-amber-700">
                Giá vốn: <strong>{vndFormatter.format(activePoint.costOfGoodsSold)}</strong>
              </span>
              <span className={activePoint.grossProfit >= 0 ? 'text-emerald-700' : 'text-rose-700'}>
                Lãi gộp:{' '}
                <strong>
                  {vndFormatter.format(activePoint.grossProfit)} ({activePoint.grossMarginPercent.toFixed(1)}%)
                </strong>
              </span>
            </div>
          </div>
        ) : (
          <p className="text-slate-500">
            Di chuột vào từng mốc trên biểu đồ để xem chi tiết doanh thu gộp, giảm giá quán, giá vốn, lợi nhuận gộp và tỷ lệ hủy đơn.
          </p>
        )}
      </div>
    </div>
  );
}
