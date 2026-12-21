import { useEffect, useState } from 'react';
import { Bike, Check, Clock3, MapPin, Navigation, Store, X } from 'lucide-react';
import type { ShipperOrderOffer } from '@/types';

interface ShipperOfferModalProps {
  offer: ShipperOrderOffer | null;
  isSubmitting: boolean;
  onAccept: (orderId: string) => void;
  onReject: (orderId: string, reason?: string) => void;
  onExpired: () => void;
}

const QUICK_REJECT_REASONS = [
  'Quá xa vị trí hiện tại',
  'Đang kẹt xe / thời tiết xấu',
  'Đang tạm nghỉ',
];

const money = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

export function ShipperOfferModal({
  offer,
  isSubmitting,
  onAccept,
  onReject,
  onExpired,
}: ShipperOfferModalProps) {
  const [secondsLeft, setSecondsLeft] = useState(0);
  const [totalSeconds, setTotalSeconds] = useState(30);
  const [rejectReason, setRejectReason] = useState('');

  useEffect(() => {
    if (!offer) return;
    const expiresMs = new Date(offer.expiresAt).getTime();
    const initialRemaining = Math.max(
      0,
      Math.ceil((expiresMs - Date.now()) / 1000) || offer.remainingSeconds
    );
    setSecondsLeft(initialRemaining);
    setTotalSeconds(Math.max(30, initialRemaining));
    setRejectReason('');

    const timer = window.setInterval(() => {
      const next = Math.max(0, Math.ceil((expiresMs - Date.now()) / 1000));
      setSecondsLeft(next);
      if (next <= 0) {
        window.clearInterval(timer);
        onExpired();
      }
    }, 250);

    return () => window.clearInterval(timer);
  }, [offer, onExpired]);

  if (!offer) return null;

  const pct = totalSeconds > 0 ? Math.max(0, Math.min(1, secondsLeft / totalSeconds)) : 0;
  const radius = 28;
  const circumference = 2 * Math.PI * radius;
  const strokeOffset = circumference * (1 - pct);
  const isUrgent = secondsLeft <= 10;
  const isCritical = secondsLeft <= 5;

  return (
    <div
      className="fixed inset-0 z-[140] flex items-center justify-center p-4"
      role="presentation"
    >
      <div className="fixed inset-0 bg-slate-950/65 backdrop-blur-sm" aria-hidden="true" />
      <section
        role="dialog"
        aria-modal="true"
        aria-labelledby="shipper-offer-title"
        className="relative z-10 w-full max-w-md overflow-hidden rounded-3xl border border-emerald-500/30 bg-white shadow-2xl"
      >
        {/* Top Countdown Banner */}
        <div className="relative bg-gradient-to-r from-slate-950 via-slate-900 to-emerald-950 px-5 py-4 text-white">
          <div className="flex items-center justify-between gap-4">
            <div className="min-w-0">
              <span className="inline-flex items-center gap-1.5 rounded-full bg-emerald-500/20 px-2.5 py-0.5 text-[11px] font-bold uppercase tracking-wider text-emerald-300 ring-1 ring-emerald-400/30">
                <Bike size={12} />
                Lời mời nhận đơn mới
              </span>
              <h2 id="shipper-offer-title" className="mt-1.5 font-display text-lg font-extrabold">
                Đơn #{offer.orderCode}
              </h2>
              {offer.distanceToRestaurantKm != null && (
                <p className="mt-0.5 inline-flex items-center gap-1 text-xs font-semibold text-emerald-300">
                  <Navigation size={12} />
                  Cách quán khoảng {offer.distanceToRestaurantKm.toFixed(1)} km
                </p>
              )}
            </div>

            {/* Circular 30s Countdown Ring */}
            <div className="relative flex h-16 w-16 shrink-0 items-center justify-center">
              <svg className="h-16 w-16 -rotate-90" viewBox="0 0 68 68">
                <circle
                  cx="34"
                  cy="34"
                  r={radius}
                  fill="none"
                  stroke="rgba(255,255,255,0.15)"
                  strokeWidth="5"
                />
                <circle
                  cx="34"
                  cy="34"
                  r={radius}
                  fill="none"
                  stroke={isCritical ? '#ef4444' : isUrgent ? '#f59e0b' : '#10b981'}
                  strokeWidth="5"
                  strokeLinecap="round"
                  strokeDasharray={circumference}
                  strokeDashoffset={strokeOffset}
                  style={{ transition: 'stroke-dashoffset 250ms linear' }}
                />
              </svg>
              <span
                className={`absolute font-display text-base font-extrabold tabular-nums ${
                  isCritical ? 'animate-pulse text-red-400' : isUrgent ? 'text-amber-300' : 'text-white'
                }`}
              >
                {secondsLeft}s
              </span>
            </div>
          </div>

          {/* Bottom progress strip */}
          <div className="absolute bottom-0 left-0 h-1 w-full bg-white/10">
            <div
              className={`h-full transition-all duration-200 ${
                isCritical ? 'bg-red-500' : isUrgent ? 'bg-amber-400' : 'bg-emerald-400'
              }`}
              style={{ width: `${pct * 100}%` }}
            />
          </div>
        </div>

        {/* Body */}
        <div className="space-y-4 p-5">
          {/* Earnings Highlight */}
          <div className="grid grid-cols-2 gap-3 rounded-2xl bg-emerald-50/80 p-3.5 ring-1 ring-emerald-200/70">
            <div>
              <p className="text-[11px] font-bold uppercase tracking-wider text-emerald-700">
                Tiền công của bạn
              </p>
              <p className="mt-0.5 font-display text-xl font-extrabold tabular-nums text-emerald-700">
                +{money.format(offer.shippingFee)}
              </p>
            </div>
            <div className="border-l border-emerald-200 pl-3">
              <p className="text-[11px] font-bold uppercase tracking-wider text-slate-500">
                Giá trị đơn
              </p>
              <p className="mt-0.5 font-display text-base font-bold tabular-nums text-slate-900">
                {money.format(offer.totalAmount)}
              </p>
              {offer.prepMinutes != null && (
                <p className="mt-0.5 flex items-center gap-1 text-[11px] font-medium text-amber-700">
                  <Clock3 size={11} /> Bếp nấu ~{offer.prepMinutes} phút
                </p>
              )}
            </div>
          </div>

          {/* Pickup & Dropoff */}
          <div className="space-y-3 rounded-2xl border border-slate-100 bg-slate-50/70 p-3.5 text-xs">
            <div className="flex items-start gap-2.5">
              <span className="mt-0.5 flex h-6 w-6 shrink-0 items-center justify-center rounded-lg bg-orange-100 text-orange-600">
                <Store size={13} />
              </span>
              <div className="min-w-0">
                <p className="font-bold text-slate-900">{offer.restaurantName}</p>
                <p className="mt-0.5 text-slate-500">{offer.restaurantAddress}</p>
              </div>
            </div>
            <div className="border-t border-dashed border-slate-200 pt-2.5 flex items-start gap-2.5">
              <span className="mt-0.5 flex h-6 w-6 shrink-0 items-center justify-center rounded-lg bg-sky-100 text-sky-600">
                <MapPin size={13} />
              </span>
              <div className="min-w-0">
                <p className="font-bold text-slate-900">Giao tới: {offer.customerName}</p>
                <p className="mt-0.5 text-slate-500">{offer.shippingAddress}</p>
              </div>
            </div>
          </div>

          {/* Quick Reject Reasons */}
          <div>
            <p className="mb-1.5 text-[11px] font-semibold text-slate-500">
              Lý do từ chối nhanh (tùy chọn):
            </p>
            <div className="flex flex-wrap gap-1.5">
              {QUICK_REJECT_REASONS.map((reason) => (
                <button
                  key={reason}
                  type="button"
                  onClick={() =>
                    setRejectReason((prev) => (prev === reason ? '' : reason))
                  }
                  className={`rounded-full border px-2.5 py-1 text-[11px] font-semibold transition ${
                    rejectReason === reason
                      ? 'border-red-400 bg-red-50 text-red-700'
                      : 'border-slate-200 bg-white text-slate-600 hover:border-slate-300'
                  }`}
                >
                  {reason}
                </button>
              ))}
            </div>
          </div>

          {/* Action Buttons */}
          <div className="grid grid-cols-[1fr_1.5fr] gap-2.5 pt-1">
            <button
              type="button"
              disabled={isSubmitting || secondsLeft <= 0}
              onClick={() => onReject(offer.orderId, rejectReason || undefined)}
              className="inline-flex items-center justify-center gap-1.5 rounded-2xl border border-red-200 bg-white px-4 py-3 text-sm font-bold text-red-600 transition hover:bg-red-50 disabled:opacity-50"
            >
              <X size={16} />
              Từ chối
            </button>
            <button
              type="button"
              disabled={isSubmitting || secondsLeft <= 0}
              onClick={() => onAccept(offer.orderId)}
              className="inline-flex items-center justify-center gap-1.5 rounded-2xl bg-emerald-600 px-4 py-3 text-sm font-bold text-white shadow-lg shadow-emerald-600/25 transition hover:bg-emerald-700 disabled:opacity-50"
            >
              <Check size={17} strokeWidth={2.5} />
              {isSubmitting ? 'Đang nhận...' : `Chấp nhận (${secondsLeft}s)`}
            </button>
          </div>
        </div>
      </section>
    </div>
  );
}
