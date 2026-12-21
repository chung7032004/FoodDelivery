import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Flame,
  Heart,
  LoaderCircle,
  Plus,
  RefreshCw,
  Sparkles,
  Star,
  Store,
  Tag,
  Utensils,
} from 'lucide-react';
import type { Dish } from '@/types';
import { Badge } from '../ui';
import Skeleton from '../ui/Skeleton';
import { getImageUrl } from '@/utils/image';
import { cn } from '@/utils/cn';

function formatPrice(price: number): string {
  return `${price.toLocaleString('vi-VN')}đ`;
}

// ─── DishCard ─────────────────────────────────────────────────────
interface DishCardProps {
  dish: Dish;
  onAddToCart?: (dish: Dish) => void;
  hideRestaurant?: boolean;
}

export function DishCard({ dish, onAddToCart, hideRestaurant = false }: DishCardProps) {
  const [favorite, setFavorite] = useState(dish.isFavorite ?? false);
  const navigate = useNavigate();
  const isAvailable = dish.isAvailable !== false;
  const rating = dish.rating ?? 0;
  const reviewCount = dish.reviewCount ?? 0;

  return (
    <article
      role="link"
      tabIndex={0}
      onClick={() => navigate(`/product/${dish.id}`)}
      onKeyDown={(e) => {
        if (e.key === 'Enter' || e.key === ' ') {
          e.preventDefault();
          navigate(`/product/${dish.id}`);
        }
      }}
      className={cn(
        'group relative flex h-full cursor-pointer flex-col overflow-hidden rounded-2xl border border-slate-200/80 bg-white shadow-sm',
        'transition-all duration-300 hover:-translate-y-1 hover:border-orange-300/80 hover:shadow-[0_18px_36px_-14px_rgba(232,68,26,0.22)]',
        'focus:outline-none focus-visible:ring-2 focus-visible:ring-brand/50',
        !isAvailable && 'opacity-85'
      )}
    >
      {/* Thumbnail */}
      <div
        className="relative aspect-[4/3] w-full overflow-hidden"
        style={{ background: dish.bgGradient ?? 'linear-gradient(135deg,#FFF4ED,#FFE4D3)' }}
      >
        {dish.mainImageUrl ? (
          <img
            src={getImageUrl(dish.mainImageUrl)}
            alt={dish.name}
            loading="lazy"
            className={cn(
              'h-full w-full object-cover transition-transform duration-500 ease-out group-hover:scale-105',
              !isAvailable && 'grayscale-[45%]'
            )}
            onError={(e) => {
              const img = e.currentTarget;
              img.onerror = null;
              img.src = '/placeholder-food.png';
            }}
          />
        ) : (
          <div className="flex h-full w-full items-center justify-center">
            <Utensils size={42} className="text-orange-400/45" />
          </div>
        )}

        {/* Subtle gradient overlay for badge legibility */}
        <div className="pointer-events-none absolute inset-x-0 bottom-0 h-16 bg-gradient-to-t from-slate-950/55 via-slate-950/15 to-transparent" />

        {/* Top-left badges */}
        <div className="absolute left-2.5 top-2.5 flex flex-wrap items-center gap-1.5">
          {dish.isFeatured && isAvailable && (
            <span className="inline-flex items-center gap-1 rounded-full bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-2.5 py-1 text-[11px] font-bold text-white shadow-sm">
              <Flame size={12} className="fill-amber-200 text-amber-200" />
              Nổi bật
            </span>
          )}
          {dish.tag && <Badge label={dish.tag} color={dish.tagColor} />}
        </div>

        {/* Unavailable overlay */}
        {!isAvailable && (
          <div className="absolute inset-0 flex items-center justify-center bg-slate-950/45 backdrop-blur-[1px]">
            <span className="rounded-full bg-white/95 px-3.5 py-1.5 text-xs font-bold text-slate-800 shadow">
              Tạm hết món
            </span>
          </div>
        )}

        {/* Favorite button */}
        <button
          type="button"
          aria-label={favorite ? 'Bỏ yêu thích' : 'Yêu thích'}
          aria-pressed={favorite}
          onClick={(e) => {
            e.stopPropagation();
            setFavorite((v) => !v);
          }}
          className={cn(
            'absolute right-2.5 top-2.5 flex h-8 w-8 items-center justify-center rounded-full bg-white/95 shadow-sm backdrop-blur-sm transition-all duration-200 hover:scale-110 active:scale-95',
            favorite ? 'text-rose-500' : 'text-slate-500 hover:text-rose-500'
          )}
        >
          <Heart size={15} className={favorite ? 'fill-rose-500' : ''} />
        </button>

        {/* Bottom-left rating pill */}
        <div className="absolute bottom-2.5 left-2.5 flex items-center gap-1.5">
          {reviewCount > 0 ? (
            <span className="inline-flex items-center gap-1 rounded-full bg-white/95 px-2.5 py-1 text-[11px] font-bold text-slate-800 shadow-sm backdrop-blur-sm">
              <Star size={12} className="fill-amber-400 text-amber-400" />
              <span>{rating.toFixed(1)}</span>
              <span className="font-medium text-slate-400">({reviewCount})</span>
            </span>
          ) : (
            <span className="inline-flex items-center gap-1 rounded-full bg-slate-900/75 px-2.5 py-1 text-[11px] font-semibold text-white backdrop-blur-sm">
              <Sparkles size={11} className="text-amber-300" />
              Món mới
            </span>
          )}
          {dish.distance && (
            <span className="rounded-full bg-slate-900/70 px-2 py-1 text-[11px] font-medium text-white backdrop-blur-sm">
              {dish.distance}
            </span>
          )}
        </div>
      </div>

      {/* Content */}
      <div className="flex flex-1 flex-col p-3.5 sm:p-4">
        {/* Category & Restaurant */}
        <div className="mb-2 flex flex-wrap items-center gap-1.5 text-[11px]">
          {dish.category && (
            <span className="inline-flex max-w-full items-center gap-1 rounded-md bg-orange-50 px-2 py-0.5 font-semibold text-orange-700">
              <Tag size={10} className="shrink-0" />
              <span className="truncate">{dish.category}</span>
            </span>
          )}
          {!hideRestaurant && dish.restaurant && (
            <button
              type="button"
              onClick={(e) => {
                if (!dish.restaurantId) return;
                e.stopPropagation();
                navigate(`/restaurants/${dish.restaurantId}`);
              }}
              className={cn(
                'inline-flex min-w-0 items-center gap-1 text-slate-500 transition',
                dish.restaurantId ? 'hover:text-brand hover:underline' : 'cursor-default'
              )}
              title={dish.restaurant}
            >
              <Store size={11} className="shrink-0 text-slate-400" />
              <span className="truncate font-medium">{dish.restaurant}</span>
            </button>
          )}
        </div>

        {/* Dish Name */}
        <h3 className="line-clamp-1 font-display text-[15px] font-bold leading-snug text-slate-900 transition-colors group-hover:text-brand">
          {dish.name}
        </h3>

        {/* Description */}
        <p className="mt-1.5 line-clamp-2 min-h-[2.25rem] text-xs leading-relaxed text-slate-500">
          {dish.description?.trim() || 'Chế biến tươi ngon mỗi ngày, đóng gói cẩn thận và giao nhanh tận nơi.'}
        </p>

        {/* Footer: Price & Add to Cart */}
        <div className="mt-auto flex items-center justify-between gap-2 border-t border-slate-100 pt-3">
          <div className="min-w-0">
            <span className="block font-display text-base font-extrabold tracking-tight text-brand sm:text-[17px]">
              {formatPrice(dish.price)}
            </span>
          </div>

          {onAddToCart && (
            <button
              type="button"
              disabled={!isAvailable}
              aria-label={`Thêm ${dish.name} vào giỏ`}
              onClick={(e) => {
                e.stopPropagation();
                if (isAvailable) onAddToCart(dish);
              }}
              className={cn(
                'inline-flex shrink-0 items-center gap-1 rounded-xl px-3 py-2 text-xs font-bold transition-all duration-200',
                isAvailable
                  ? 'bg-brand text-white shadow-sm shadow-orange-500/25 hover:bg-brand-dark hover:shadow-md active:scale-95'
                  : 'cursor-not-allowed bg-slate-100 text-slate-400'
              )}
            >
              {isAvailable ? (
                <>
                  <Plus size={14} strokeWidth={2.6} />
                  <span>Thêm</span>
                </>
              ) : (
                <span>Hết món</span>
              )}
            </button>
          )}
        </div>
      </div>
    </article>
  );
}

// ─── DishGrid ─────────────────────────────────────────────────────
interface DishGridProps {
  dishes: Dish[];
  isLoading: boolean;
  isFetchingNextPage: boolean;
  hasNextPage: boolean;
  error: boolean;
  onAddToCart?: (dish: Dish) => void;
  onLoadMore: () => void;
  onRetry: () => void;
}

export function DishGrid({
  dishes,
  isLoading,
  isFetchingNextPage,
  hasNextPage,
  error,
  onAddToCart,
  onLoadMore,
  onRetry,
}: DishGridProps) {
  const sentinelRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const sentinel = sentinelRef.current;
    if (!sentinel || !hasNextPage || isLoading || isFetchingNextPage || error) return;

    const observer = new IntersectionObserver(
      ([entry]) => {
        if (entry.isIntersecting) onLoadMore();
      },
      { rootMargin: '360px 0px' }
    );
    observer.observe(sentinel);
    return () => observer.disconnect();
  }, [error, hasNextPage, isFetchingNextPage, isLoading, onLoadMore]);

  return (
    <section
      id="mon-an"
      aria-labelledby="home-products-heading"
      className="mx-auto max-w-7xl scroll-mt-24 px-4 pb-12 sm:px-6 lg:px-8"
    >
      <div className="mb-6 flex items-end justify-between gap-4 sm:mb-7">
        <div>
          <p className="text-xs font-bold uppercase tracking-[0.16em] text-orange-600">Khám phá thực đơn</p>
          <h2
            id="home-products-heading"
            className="mt-1 font-display text-xl font-extrabold tracking-tight text-slate-950 sm:text-2xl"
          >
            Món ngon dành cho bạn
          </h2>
        </div>
        <p className="hidden text-sm text-slate-500 sm:block">Cuộn xuống để khám phá thêm</p>
      </div>

      {isLoading ? (
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 md:grid-cols-3 lg:grid-cols-4 lg:gap-5">
          {Array.from({ length: 8 }).map((_, i) => (
            <div key={i} className="overflow-hidden rounded-2xl border border-slate-200/70 bg-white p-3 space-y-3">
              <Skeleton shape="rect" height={170} className="w-full rounded-xl" />
              <Skeleton shape="rect" height={16} className="w-1/2 rounded-md" />
              <Skeleton shape="rect" height={20} className="w-4/5 rounded-md" />
              <Skeleton shape="rect" height={28} className="w-full rounded-md" />
              <div className="flex items-center justify-between pt-1">
                <Skeleton shape="rect" height={22} className="w-1/3 rounded-md" />
                <Skeleton shape="rect" height={32} className="w-20 rounded-xl" />
              </div>
            </div>
          ))}
        </div>
      ) : error && dishes.length === 0 ? (
        <div className="rounded-2xl border border-slate-200 bg-white px-5 py-12 text-center shadow-sm">
          <p className="text-sm text-slate-600">Không tải được danh sách món ăn.</p>
          <button
            type="button"
            onClick={onRetry}
            className="mt-4 inline-flex items-center gap-2 rounded-xl bg-brand px-4 py-2 text-sm font-semibold text-white hover:bg-brand-dark"
          >
            <RefreshCw size={15} /> Thử lại
          </button>
        </div>
      ) : dishes.length === 0 ? (
        <div className="rounded-2xl border border-dashed border-slate-300 bg-white px-5 py-12 text-center">
          <Utensils className="mx-auto mb-3 text-slate-300" size={36} />
          <p className="font-semibold text-slate-800">Chưa tìm thấy món phù hợp</p>
          <p className="mt-1 text-sm text-slate-500">Thử chọn danh mục khác hoặc tìm bằng từ khóa khác nhé.</p>
        </div>
      ) : (
        <>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 md:grid-cols-3 lg:grid-cols-4 lg:gap-5">
            {dishes.map((dish) => (
              <DishCard key={dish.id} dish={dish} onAddToCart={onAddToCart} />
            ))}
          </div>

          {error && (
            <div role="alert" className="mt-6 flex flex-wrap items-center justify-center gap-3 text-sm text-slate-600">
              <span>Chưa tải được các món tiếp theo.</span>
              <button type="button" onClick={onRetry} className="font-semibold text-orange-600 hover:underline">
                Thử lại
              </button>
            </div>
          )}

          {hasNextPage && (
            <div ref={sentinelRef} className="flex min-h-20 flex-col items-center justify-center gap-3 pt-6">
              {isFetchingNextPage ? (
                <p role="status" className="inline-flex items-center gap-2 text-sm text-slate-500">
                  <LoaderCircle size={18} className="animate-spin text-orange-500" />
                  Đang tải thêm món...
                </p>
              ) : (
                <button
                  type="button"
                  onClick={onLoadMore}
                  className="rounded-full border border-orange-200 bg-white px-5 py-2.5 text-sm font-semibold text-orange-700 shadow-sm transition hover:border-orange-400 hover:bg-orange-50"
                >
                  Tải thêm món
                </button>
              )}
            </div>
          )}
          {!hasNextPage && dishes.length > 0 && (
            <p className="pt-8 text-center text-sm text-slate-400">Bạn đã xem hết thực đơn hiện có.</p>
          )}
        </>
      )}
    </section>
  );
}
