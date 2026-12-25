import { useEffect, useMemo, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Search,
  SlidersHorizontal,
  Utensils,
  ChevronDown,
  RefreshCw,
  ChevronLeft,
  ChevronRight,
  X,
  Store,
} from 'lucide-react';
import { useNavigate, useSearchParams } from 'react-router-dom';

import { Footer } from '@/components/layout/Footer';
import { HeaderNav } from '@/components/layout/header/HeaderNav';
import { productService } from '@/services/product.service';
import type { Dish } from '@/types';
import type { ProductSortOption } from '@/types/product';
import Skeleton from '@/components/ui/Skeleton';
import { DishCard } from '@/components/sections/DishCard';
import { useAuth } from '@/contexts/AuthContext';
import { cartQueryKey, cartService } from '@/services/cart.service';
import Input from '@/components/ui/Input';
import { mapProductToDish } from '@/utils/mappers';
import { appToast } from '@/utils/toast';

function formatCurrencyVnd(amount: number): string {
  return `${new Intl.NumberFormat('vi-VN').format(amount)}đ`;
}

function parseOptionalPrice(raw: string): number | undefined {
  const cleaned = raw.trim();
  if (!cleaned) return undefined;
  const parsed = Number(cleaned);
  return Number.isFinite(parsed) && parsed >= 0 ? parsed : undefined;
}

export const ProductListPage = () => {
  const [searchParams, setSearchParams] = useSearchParams();
  const categoryId = searchParams.get('categoryId');
  const initialQuery = searchParams.get('q') ?? '';

  const [searchTerm, setSearchTerm] = useState(initialQuery);
  const [debouncedSearch, setDebouncedSearch] = useState(initialQuery.trim());
  const [isSuggestOpen, setIsSuggestOpen] = useState(false);

  useEffect(() => {
    setSearchTerm((prev) => (prev.trim() === initialQuery.trim() ? prev : initialQuery));
    setDebouncedSearch(initialQuery.trim());
    if (initialQuery.trim()) {
      setSortBy((prev) => (prev === 'popular' || prev === 'newest' ? 'relevance' : prev));
    }
    setPage(1);
  }, [initialQuery]);

  const [minPriceInput, setMinPriceInput] = useState('');
  const [maxPriceInput, setMaxPriceInput] = useState('');
  const [debouncedMinPrice, setDebouncedMinPrice] = useState<number | undefined>(undefined);
  const [debouncedMaxPrice, setDebouncedMaxPrice] = useState<number | undefined>(undefined);
  const [onlyAvailable, setOnlyAvailable] = useState(false);
  const [sortBy, setSortBy] = useState<ProductSortOption>(initialQuery.trim() ? 'relevance' : 'popular');
  const [page, setPage] = useState(1);

  const pageSize = 12;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { isAuthenticated } = useAuth();
  const searchBoxRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      const trimmed = searchTerm.trim();
      setDebouncedSearch(trimmed);
      setPage(1);
      if (trimmed) {
        setSortBy((prev) => (prev === 'popular' || prev === 'newest' ? 'relevance' : prev));
      }
      setSearchParams(
        (prev) => {
          const next = new URLSearchParams(prev);
          if (trimmed) {
            next.set('q', trimmed);
          } else {
            next.delete('q');
          }
          return next;
        },
        { replace: true }
      );
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchTerm, setSearchParams]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedMinPrice(parseOptionalPrice(minPriceInput));
      setDebouncedMaxPrice(parseOptionalPrice(maxPriceInput));
      setPage(1);
    }, 350);
    return () => window.clearTimeout(timer);
  }, [minPriceInput, maxPriceInput]);

  useEffect(() => {
    setPage(1);
  }, [categoryId, onlyAvailable, sortBy]);

  useEffect(() => {
    const handleClickOutside = (event: MouseEvent) => {
      if (searchBoxRef.current && !searchBoxRef.current.contains(event.target as Node)) {
        setIsSuggestOpen(false);
      }
    };
    document.addEventListener('mousedown', handleClickOutside);
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, []);

  const addToCartMutation = useMutation({
    mutationFn: (dish: Dish) => cartService.addItem(dish.id, 1),
    onSuccess: async (_data, dish) => {
      await queryClient.invalidateQueries({ queryKey: cartQueryKey });
      appToast.success(`Đã thêm "${dish.name}" vào giỏ hàng.`);
    },
  });

  const { data: suggestionsData } = useQuery({
    queryKey: ['product-suggestions', debouncedSearch],
    enabled: debouncedSearch.length >= 2 && isSuggestOpen,
    staleTime: 30_000,
    queryFn: async () => {
      const res = await productService.getSuggestions(debouncedSearch, 6);
      return res.data ?? [];
    },
  });

  const { data: productsData, isLoading, error, refetch } = useQuery({
    queryKey: [
      'products',
      {
        categoryId,
        searchQuery: debouncedSearch,
        minPrice: debouncedMinPrice,
        maxPrice: debouncedMaxPrice,
        onlyAvailable,
        sortBy,
        page,
        pageSize,
      },
    ],
    queryFn: async () => {
      const res = await productService.getAll({
        page,
        pageSize,
        categoryId: categoryId || undefined,
        searchQuery: debouncedSearch || undefined,
        minPrice: debouncedMinPrice,
        maxPrice: debouncedMaxPrice,
        onlyAvailable,
        sortBy,
      });
      return res.data;
    },
  });

  const dishes = useMemo(
    () => (productsData?.data ?? []).map(mapProductToDish),
    [productsData?.data]
  );

  const totalPages = Math.max(1, productsData?.meta?.totalPages ?? 1);
  const totalCount = productsData?.meta?.totalCount ?? 0;
  const hasActiveFilters = Boolean(
    debouncedSearch || debouncedMinPrice !== undefined || debouncedMaxPrice !== undefined || onlyAvailable
  );

  const handleResetFilters = () => {
    setSearchTerm('');
    setDebouncedSearch('');
    setMinPriceInput('');
    setMaxPriceInput('');
    setDebouncedMinPrice(undefined);
    setDebouncedMaxPrice(undefined);
    setOnlyAvailable(false);
    setSortBy('popular');
    setPage(1);
    setIsSuggestOpen(false);
  };

  const handleAddToCart = (dish: Dish) => {
    if (!isAuthenticated) {
      navigate('/login');
      return;
    }
    addToCartMutation.mutate(dish);
  };

  const suggestions = suggestionsData ?? [];

  return (
    <div className="flex min-h-screen flex-col justify-between bg-background font-sans text-slate-900">
      <HeaderNav />

      <main className="flex-1 pb-16 pt-6">
        <div className="mx-auto max-w-7xl px-4 sm:px-6 lg:px-8">
          {/* Banner & Filter Bar */}
          <div className="mb-8 space-y-5">
            <div className="flex flex-col justify-between gap-4 md:flex-row md:items-center">
              <div>
                <p className="text-xs font-bold uppercase tracking-[0.16em] text-orange-600">
                  Thực đơn đa dạng
                </p>
                <h1 className="mt-1 font-display text-3xl font-extrabold tracking-tight text-slate-900">
                  Khám Phá Món Ăn
                </h1>
                <p className="mt-1 text-sm text-slate-500">
                  {totalCount > 0
                    ? `${totalCount} món ngon sẵn sàng giao tận nơi`
                    : 'Hỗ trợ tìm không dấu, tìm theo tên quán, danh mục và tự sửa lỗi gõ'}
                </p>
              </div>

              <div ref={searchBoxRef} className="relative w-full md:w-96">
                <Input
                  type="text"
                  placeholder="Tìm món ăn, tên quán, danh mục (VD: ca nuc, bun bo)..."
                  value={searchTerm}
                  onFocus={() => setIsSuggestOpen(true)}
                  onChange={(e) => {
                    setSearchTerm(e.target.value);
                    setIsSuggestOpen(true);
                  }}
                  leftIcon={<Search size={17} />}
                  fullWidth
                />
                {searchTerm && (
                  <button
                    type="button"
                    aria-label="Xóa từ khóa"
                    onClick={() => {
                      setSearchTerm('');
                      setDebouncedSearch('');
                      setIsSuggestOpen(false);
                    }}
                    className="absolute right-3 top-1/2 -translate-y-1/2 rounded-full p-1 text-slate-400 transition hover:bg-slate-100 hover:text-slate-600"
                  >
                    <X size={15} />
                  </button>
                )}

                {isSuggestOpen && debouncedSearch.length >= 2 && suggestions.length > 0 && (
                  <div className="absolute left-0 right-0 top-full z-30 mt-2 overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-xl">
                    <div className="border-b border-slate-100 px-3.5 py-2 text-[11px] font-semibold uppercase tracking-wider text-slate-400">
                      Gợi ý nhanh
                    </div>
                    <ul className="divide-y divide-slate-100">
                      {suggestions.map((item) => (
                        <li key={item.id}>
                          <button
                            type="button"
                            onClick={() => {
                              setIsSuggestOpen(false);
                              navigate(`/product/${item.id}`);
                            }}
                            className="flex w-full items-center gap-3 px-3.5 py-2.5 text-left transition hover:bg-orange-50/70"
                          >
                            {item.mainImageUrl ? (
                              <img
                                src={item.mainImageUrl}
                                alt={item.name}
                                className="h-10 w-10 shrink-0 rounded-lg object-cover"
                              />
                            ) : (
                              <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-400">
                                <Utensils size={16} />
                              </div>
                            )}
                            <div className="min-w-0 flex-1">
                              <p className="truncate text-sm font-semibold text-slate-800">{item.name}</p>
                              <p className="flex items-center gap-1 truncate text-xs text-slate-500">
                                <Store size={12} className="shrink-0" />
                                <span className="truncate">{item.restaurantName}</span>
                                <span>•</span>
                                <span className="truncate">{item.categoryName}</span>
                              </p>
                            </div>
                            <span className="shrink-0 text-xs font-bold text-orange-600">
                              {formatCurrencyVnd(item.price)}
                            </span>
                          </button>
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
              </div>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-4 border-t border-slate-200/80 pt-4">
              <div className="flex flex-wrap items-center gap-3">
                <p className="text-xs font-medium text-slate-500">
                  Hiển thị <strong className="text-slate-800">{dishes.length}</strong> / {totalCount} món
                </p>

                <div className="flex items-center gap-1.5">
                  <input
                    type="number"
                    min={0}
                    step={5000}
                    placeholder="Giá từ (đ)"
                    value={minPriceInput}
                    onChange={(e) => setMinPriceInput(e.target.value)}
                    className="w-28 rounded-xl border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 shadow-sm focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-brand/15"
                  />
                  <span className="text-xs text-slate-400">-</span>
                  <input
                    type="number"
                    min={0}
                    step={5000}
                    placeholder="Đến (đ)"
                    value={maxPriceInput}
                    onChange={(e) => setMaxPriceInput(e.target.value)}
                    className="w-28 rounded-xl border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 shadow-sm focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-brand/15"
                  />
                </div>

                <label className="inline-flex cursor-pointer items-center gap-2 rounded-xl border border-slate-200 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 shadow-sm hover:bg-slate-50">
                  <input
                    type="checkbox"
                    checked={onlyAvailable}
                    onChange={(e) => setOnlyAvailable(e.target.checked)}
                    className="h-3.5 w-3.5 rounded border-slate-300 text-orange-600 focus:ring-orange-500"
                  />
                  Chỉ món còn hàng
                </label>

                {hasActiveFilters && (
                  <button
                    type="button"
                    onClick={handleResetFilters}
                    className="inline-flex items-center gap-1 rounded-xl border border-orange-200 bg-orange-50 px-2.5 py-1.5 text-xs font-semibold text-orange-700 transition hover:bg-orange-100"
                  >
                    <X size={13} /> Xóa bộ lọc
                  </button>
                )}
              </div>

              <div className="flex items-center gap-2">
                <SlidersHorizontal size={15} className="text-slate-500" />
                <span className="text-xs font-semibold uppercase tracking-wider text-slate-500">Sắp xếp:</span>
                <div className="relative">
                  <select
                    value={sortBy}
                    onChange={(e) => setSortBy(e.target.value as ProductSortOption)}
                    className="cursor-pointer appearance-none rounded-xl border border-slate-200 bg-white py-2 pl-3 pr-8 text-sm font-medium text-slate-700 shadow-sm focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-brand/15"
                  >
                    <option value="relevance">Liên quan nhất</option>
                    <option value="popular">Nổi bật nhất</option>
                    <option value="price_asc">Giá: Thấp đến Cao</option>
                    <option value="price_desc">Giá: Cao đến Thấp</option>
                    <option value="rating">Đánh giá cao</option>
                    <option value="newest">Mới nhất</option>
                  </select>
                  <ChevronDown size={14} className="pointer-events-none absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400" />
                </div>
              </div>
            </div>
          </div>

          {/* Grid Content */}
          {isLoading ? (
            <div className="grid grid-cols-1 gap-5 sm:grid-cols-2 md:grid-cols-3 lg:grid-cols-4">
              {Array.from({ length: 8 }).map((_, i) => (
                <div key={i} className="space-y-3 rounded-2xl border border-slate-200/70 bg-white p-3">
                  <Skeleton shape="rect" height={170} className="w-full rounded-xl" />
                  <Skeleton shape="rect" height={18} className="w-3/4 rounded-md" />
                  <Skeleton shape="rect" height={28} className="w-full rounded-md" />
                  <div className="flex items-center justify-between pt-2">
                    <Skeleton shape="rect" height={22} className="w-1/3 rounded-md" />
                    <Skeleton shape="rect" height={32} className="w-20 rounded-xl" />
                  </div>
                </div>
              ))}
            </div>
          ) : error ? (
            <div className="rounded-2xl border border-slate-200 bg-white py-16 text-center shadow-sm">
              <p className="mb-4 font-medium text-slate-600">Không thể tải danh sách sản phẩm lúc này.</p>
              <button
                onClick={() => void refetch()}
                className="inline-flex items-center gap-2 rounded-xl bg-brand px-4 py-2 text-sm font-semibold text-white transition-colors hover:bg-brand-dark"
              >
                <RefreshCw size={16} /> Thử lại
              </button>
            </div>
          ) : dishes.length === 0 ? (
            <div className="rounded-2xl border border-dashed border-slate-300 bg-white py-16 text-center">
              <Utensils className="mx-auto mb-3 text-slate-300" size={44} />
              <h3 className="text-base font-semibold text-slate-800">Không tìm thấy món ăn phù hợp</h3>
              <p className="mt-1 text-sm text-slate-500">Vui lòng thử tìm kiếm lại với từ khóa hoặc bộ lọc khác.</p>
            </div>
          ) : (
            <>
              <div className="grid grid-cols-1 gap-5 sm:grid-cols-2 md:grid-cols-3 lg:grid-cols-4">
                {dishes.map((dish) => (
                  <DishCard key={dish.id} dish={dish} onAddToCart={handleAddToCart} />
                ))}
              </div>

              {totalPages > 1 && (
                <div className="mt-8 flex items-center justify-between border-t border-slate-200 pt-5 text-sm text-slate-500">
                  <span>
                    Trang <strong className="text-slate-900">{page}</strong> / {totalPages}
                  </span>
                  <div className="flex gap-2">
                    <button
                      type="button"
                      disabled={page <= 1}
                      onClick={() => setPage((p) => p - 1)}
                      className="inline-flex items-center gap-1 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-semibold text-slate-700 transition hover:bg-slate-50 disabled:opacity-40"
                    >
                      <ChevronLeft size={15} /> Trước
                    </button>
                    <button
                      type="button"
                      disabled={page >= totalPages}
                      onClick={() => setPage((p) => p + 1)}
                      className="inline-flex items-center gap-1 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-semibold text-slate-700 transition hover:bg-slate-50 disabled:opacity-40"
                    >
                      Sau <ChevronRight size={15} />
                    </button>
                  </div>
                </div>
              )}
            </>
          )}
        </div>
      </main>

      <Footer />
    </div>
  );
};
