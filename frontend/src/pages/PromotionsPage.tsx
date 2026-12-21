import { useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import {
  Check,
  Clock3,
  Copy,
  Gift,
  Percent,
  Search,
  Sparkles,
  Store,
  Ticket,
  Truck,
} from 'lucide-react';
import { HeaderNav } from '@/components/layout/header/HeaderNav';
import { Footer } from '@/components/layout/Footer';
import Input from '@/components/ui/Input';
import Skeleton from '@/components/ui/Skeleton';
import { voucherService, type VoucherItem } from '@/services/voucher.service';
import { appToast } from '@/utils/toast';

function formatVnd(value: number) {
  return `${value.toLocaleString('vi-VN')}đ`;
}

function formatDiscountHeadline(v: VoucherItem) {
  if (v.discountType === 0) {
    return `Giảm ${v.discountValue}%`;
  }
  if (v.discountType === 2) {
    return v.discountValue > 0 ? `Freeship ${formatVnd(v.discountValue)}` : 'Miễn phí ship';
  }
  return `Giảm ${formatVnd(v.discountValue)}`;
}

function formatDiscountRule(v: VoucherItem) {
  const parts: string[] = [];
  if (v.discountType === 0 && v.maxDiscountAmount) {
    parts.push(`Tối đa ${formatVnd(v.maxDiscountAmount)}`);
  }
  if (v.discountType === 2 && v.maxDiscountAmount) {
    parts.push(`Tối đa ${formatVnd(v.maxDiscountAmount)}`);
  }
  if (v.minOrderAmount > 0) {
    parts.push(`Đơn từ ${formatVnd(v.minOrderAmount)}`);
  } else {
    parts.push('Mọi đơn hàng');
  }
  if (v.firstOrderOnly) {
    parts.push('Chỉ đơn đầu tiên');
  }
  return parts.join(' · ');
}

type FilterKey = 'all' | 'platform' | 'restaurant' | 'freeship' | 'food';

export function PromotionsPage() {
  const [filter, setFilter] = useState<FilterKey>('all');
  const [search, setSearch] = useState('');
  const [copiedCode, setCopiedCode] = useState<string | null>(null);

  const promotionsQuery = useQuery({
    queryKey: ['public-promotions'],
    queryFn: () => voucherService.getPublicPromotions(),
  });

  const vouchers = promotionsQuery.data?.data ?? [];

  const filtered = useMemo(() => {
    const keyword = search.trim().toLowerCase();
    return vouchers.filter((v) => {
      if (filter === 'platform' && v.scope !== 0) return false;
      if (filter === 'restaurant' && v.scope !== 1) return false;
      if (filter === 'freeship' && v.discountType !== 2) return false;
      if (filter === 'food' && v.discountType === 2) return false;
      if (!keyword) return true;
      return (
        v.code.toLowerCase().includes(keyword) ||
        v.title.toLowerCase().includes(keyword) ||
        (v.restaurantName ?? '').toLowerCase().includes(keyword)
      );
    });
  }, [vouchers, filter, search]);

  async function handleCopyCode(code: string) {
    try {
      await navigator.clipboard.writeText(code);
      setCopiedCode(code);
      appToast.success(`Đã sao chép mã ${code}. Dán mã này ở bước thanh toán nhé!`);
      window.setTimeout(() => setCopiedCode((curr) => (curr === code ? null : curr)), 2000);
    } catch {
      appToast.info(`Mã khuyến mãi của bạn: ${code}`);
    }
  }

  return (
    <div className="flex min-h-screen flex-col bg-background text-slate-900">
      <HeaderNav />

      <main className="flex-1 pb-16">
        {/* Hero */}
        <section className="relative overflow-hidden border-b border-orange-100 bg-gradient-to-br from-slate-950 via-slate-900 to-[#3a160c] text-white">
          <div className="pointer-events-none absolute -right-24 -top-24 h-72 w-72 rounded-full bg-[#E8441A]/30 blur-3xl" />
          <div className="pointer-events-none absolute -bottom-24 left-12 h-64 w-64 rounded-full bg-amber-400/20 blur-3xl" />
          <div className="relative mx-auto max-w-7xl px-4 py-12 sm:px-6 lg:px-8 lg:py-16">
            <span className="inline-flex items-center gap-1.5 rounded-full bg-white/10 px-3 py-1 text-xs font-bold uppercase tracking-wider text-orange-300 ring-1 ring-white/15">
              <Sparkles size={13} />
              Kho Ưu Đãi EatRush
            </span>
            <h1 className="mt-4 max-w-2xl font-display text-3xl font-extrabold tracking-tight sm:text-4xl">
              Săn mã giảm giá & Freeship mỗi ngày
            </h1>
            <p className="mt-3 max-w-xl text-sm leading-relaxed text-slate-300">
              Tổng hợp toàn bộ mã ưu đãi từ EatRush và các nhà hàng đối tác. Lưu mã hoặc chọn trực tiếp tại màn hình thanh toán.
            </p>
            <div className="mt-6 flex flex-wrap items-center gap-3">
              <Link
                to="/products"
                className="inline-flex items-center gap-2 rounded-xl bg-brand px-5 py-2.5 text-sm font-bold text-white shadow-lg shadow-orange-600/30 transition hover:bg-brand-dark"
              >
                <Gift size={16} />
                Đặt món dùng mã ngay
              </Link>
              <span className="text-xs font-semibold text-slate-300">
                {vouchers.length} ưu đãi đang mở
              </span>
            </div>
          </div>
        </section>

        {/* Filter & Search */}
        <section className="mx-auto max-w-7xl px-4 pt-8 sm:px-6 lg:px-8">
          <div className="mb-6 flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-slate-200/80 bg-white p-4 shadow-sm">
            <div className="flex flex-wrap gap-2">
              {([
                { key: 'all', label: 'Tất cả' },
                { key: 'freeship', label: 'Miễn phí ship' },
                { key: 'food', label: 'Giảm tiền món' },
                { key: 'platform', label: 'Từ EatRush' },
                { key: 'restaurant', label: 'Từ nhà hàng' },
              ] as const).map((tab) => (
                <button
                  key={tab.key}
                  type="button"
                  onClick={() => setFilter(tab.key)}
                  className={`rounded-full border px-3.5 py-1.5 text-xs font-semibold transition ${
                    filter === tab.key
                      ? 'border-brand bg-brand text-white shadow-xs'
                      : 'border-slate-200 bg-white text-slate-600 hover:border-orange-300 hover:text-orange-700'
                  }`}
                >
                  {tab.label}
                </button>
              ))}
            </div>

            <div className="w-full sm:w-72">
              <Input
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Tìm mã, tiêu đề, tên quán..."
                leftIcon={<Search size={15} />}
                size="sm"
                fullWidth
              />
            </div>
          </div>

          {/* Voucher Grid */}
          {promotionsQuery.isLoading ? (
            <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
              {Array.from({ length: 6 }).map((_, index) => (
                <Skeleton key={index} shape="rect" height={176} className="rounded-2xl" />
              ))}
            </div>
          ) : promotionsQuery.isError ? (
            <div className="rounded-2xl border border-red-200 bg-red-50 p-8 text-center text-sm text-red-700">
              Không thể tải danh sách khuyến mãi lúc này. Vui lòng thử lại sau.
            </div>
          ) : filtered.length === 0 ? (
            <div className="rounded-2xl border border-dashed border-slate-300 bg-white p-14 text-center">
              <Ticket size={38} className="mx-auto mb-3 text-slate-300" />
              <h2 className="font-display text-base font-bold text-slate-800">
                Hiện chưa có mã khuyến mãi phù hợp
              </h2>
              <p className="mt-1 text-sm text-slate-500">
                Hãy thử bộ lọc khác hoặc quay lại sau để săn ưu đãi mới nhất nhé!
              </p>
            </div>
          ) : (
            <div className="grid gap-5 md:grid-cols-2 lg:grid-cols-3">
              {filtered.map((voucher) => {
                const isFreeShip = voucher.discountType === 2;
                const isUpcoming = voucher.status === 'Upcoming';
                const usagePercent =
                  voucher.usageLimit && voucher.usageLimit > 0
                    ? Math.min(100, Math.round((voucher.usedCount / voucher.usageLimit) * 100))
                    : null;

                return (
                  <article
                    key={voucher.id}
                    className="group flex overflow-hidden rounded-2xl border border-slate-200/80 bg-white shadow-sm transition-all duration-200 hover:-translate-y-0.5 hover:border-orange-300 hover:shadow-md"
                  >
                    {/* Left ticket stub */}
                    <div
                      className={`relative flex w-28 shrink-0 flex-col items-center justify-center p-3 text-center text-white ${
                        isFreeShip
                          ? 'bg-gradient-to-b from-emerald-600 to-teal-600'
                          : voucher.scope === 1
                            ? 'bg-gradient-to-b from-sky-600 to-blue-600'
                            : 'bg-gradient-to-b from-[#E8441A] to-[#FF6B35]'
                      }`}
                    >
                      <span className="flex h-10 w-10 items-center justify-center rounded-xl bg-white/15">
                        {isFreeShip ? (
                          <Truck size={20} />
                        ) : voucher.discountType === 0 ? (
                          <Percent size={20} />
                        ) : (
                          <Ticket size={20} />
                        )}
                      </span>
                      <p className="mt-2 font-display text-sm font-extrabold leading-tight">
                        {formatDiscountHeadline(voucher)}
                      </p>
                      <span className="mt-1 rounded-full bg-black/20 px-2 py-0.5 text-[10px] font-bold uppercase tracking-wider">
                        {voucher.scope === 0 ? 'EatRush' : 'Quán'}
                      </span>
                    </div>

                    {/* Right ticket body */}
                    <div className="flex min-w-0 flex-1 flex-col justify-between p-4">
                      <div>
                        <div className="flex items-start justify-between gap-2">
                          <h3 className="line-clamp-1 font-display text-sm font-bold text-slate-900">
                            {voucher.title}
                          </h3>
                          {isUpcoming && (
                            <span className="shrink-0 rounded-full bg-amber-100 px-2 py-0.5 text-[10px] font-bold text-amber-800">
                              Sắp mở
                            </span>
                          )}
                        </div>

                        <p className="mt-1 text-xs font-medium text-slate-500">
                          {formatDiscountRule(voucher)}
                        </p>

                        {voucher.restaurantName && (
                          <Link
                            to={`/restaurants/${voucher.restaurantId}`}
                            className="mt-1.5 inline-flex items-center gap-1 text-xs font-semibold text-sky-700 hover:underline"
                          >
                            <Store size={12} />
                            {voucher.restaurantName}
                          </Link>
                        )}

                        {usagePercent !== null && (
                          <div className="mt-2.5">
                            <div className="mb-1 flex justify-between text-[11px] text-slate-500">
                              <span>Đã dùng {usagePercent}%</span>
                              <span>
                                Còn {Math.max(0, (voucher.usageLimit ?? 0) - voucher.usedCount)} lượt
                              </span>
                            </div>
                            <div className="h-1.5 overflow-hidden rounded-full bg-slate-100">
                              <div
                                className={`h-full rounded-full ${
                                  isFreeShip ? 'bg-emerald-500' : 'bg-brand'
                                }`}
                                style={{ width: `${usagePercent}%` }}
                              />
                            </div>
                          </div>
                        )}
                      </div>

                      <div className="mt-3.5 flex items-center justify-between gap-2 border-t border-dashed border-slate-200 pt-3">
                        <span className="flex items-center gap-1 text-[11px] text-slate-400">
                          <Clock3 size={12} />
                          HSD: {new Date(voucher.endAt).toLocaleDateString('vi-VN')}
                        </span>

                        <button
                          type="button"
                          onClick={() => void handleCopyCode(voucher.code)}
                          className="inline-flex items-center gap-1.5 rounded-lg bg-slate-900 px-2.5 py-1.5 font-mono text-xs font-bold text-white transition hover:bg-brand"
                        >
                          {copiedCode === voucher.code ? <Check size={13} /> : <Copy size={13} />}
                          {voucher.code}
                        </button>
                      </div>
                    </div>
                  </article>
                );
              })}
            </div>
          )}
        </section>
      </main>

      <Footer />
    </div>
  );
}
