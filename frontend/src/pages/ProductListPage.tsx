import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Search, SlidersHorizontal, Utensils, ChevronDown, RefreshCw, ChevronLeft, ChevronRight } from 'lucide-react';
import { useNavigate, useSearchParams } from 'react-router-dom';

import { Footer } from '@/components/layout/Footer';
import { HeaderNav } from '@/components/layout/header/HeaderNav';
import { productService } from '@/services/product.service';
import type { Dish } from '@/types';
import Skeleton from '@/components/ui/Skeleton';
import { DishCard } from '@/components/sections/DishCard';
import { useAuth } from '@/contexts/AuthContext';
import { cartQueryKey, cartService } from '@/services/cart.service';
import Input from '@/components/ui/Input';
import { mapProductToDish } from '@/utils/mappers';
import { appToast } from '@/utils/toast';

export const ProductListPage = () => {
  const [searchTerm, setSearchTerm] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [sortBy, setSortBy] = useState<string>('popular');
  const [page, setPage] = useState(1);
  const pageSize = 12;
  const [searchParams] = useSearchParams();
  const categoryId = searchParams.get('categoryId');
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { isAuthenticated } = useAuth();

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchTerm.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchTerm]);

  useEffect(() => {
    setPage(1);
  }, [categoryId]);

  const addToCartMutation = useMutation({
    mutationFn: (dish: Dish) => cartService.addItem(dish.id, 1),
    onSuccess: async (_data, dish) => {
      await queryClient.invalidateQueries({ queryKey: cartQueryKey });
      appToast.success(`Đã thêm "${dish.name}" vào giỏ hàng.`);
    },
  });

  const { data: productsData, isLoading, error, refetch } = useQuery({
    queryKey: ['products', { categoryId, searchQuery: debouncedSearch, page, pageSize }],
    queryFn: async () => {
      const res = await productService.getAll({
        page,
        pageSize,
        categoryId: categoryId || undefined,
        searchQuery: debouncedSearch || undefined,
      });
      return res.data;
    },
  });

  const dishes = useMemo(() => {
    const mapped = (productsData?.data ?? []).map(mapProductToDish);
    if (sortBy === 'price-asc') return [...mapped].sort((a, b) => a.price - b.price);
    if (sortBy === 'price-desc') return [...mapped].sort((a, b) => b.price - a.price);
    if (sortBy === 'rating') return [...mapped].sort((a, b) => (b.rating ?? 0) - (a.rating ?? 0));
    return [...mapped].sort((a, b) => Number(Boolean(b.isFeatured)) - Number(Boolean(a.isFeatured)));
  }, [productsData?.data, sortBy]);

  const totalPages = Math.max(1, productsData?.meta?.totalPages ?? 1);
  const totalCount = productsData?.meta?.totalCount ?? 0;

  const handleAddToCart = (dish: Dish) => {
    if (!isAuthenticated) {
      navigate('/login');
      return;
    }
    addToCartMutation.mutate(dish);
  };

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
                  {totalCount > 0 ? `${totalCount} món ngon sẵn sàng giao tận nơi` : 'Thưởng thức hàng ngàn món ăn ngon giao tận nơi'}
                </p>
              </div>

              <div className="w-full md:w-80">
                <Input
                  type="text"
                  placeholder="Tìm kiếm món ăn, danh mục..."
                  value={searchTerm}
                  onChange={(e) => setSearchTerm(e.target.value)}
                  leftIcon={<Search size={17} />}
                  fullWidth
                />
              </div>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-4 border-t border-slate-200/80 pt-4">
              <p className="text-xs font-medium text-slate-500">
                Hiển thị <strong className="text-slate-800">{dishes.length}</strong> / {totalCount} món
              </p>

              <div className="flex items-center gap-2">
                <SlidersHorizontal size={15} className="text-slate-500" />
                <span className="text-xs font-semibold uppercase tracking-wider text-slate-500">Sắp xếp:</span>
                <div className="relative">
                  <select
                    value={sortBy}
                    onChange={(e) => setSortBy(e.target.value)}
                    className="cursor-pointer appearance-none rounded-xl border border-slate-200 bg-white py-2 pl-3 pr-8 text-sm font-medium text-slate-700 shadow-sm focus:border-orange-500 focus:outline-none focus:ring-2 focus:ring-brand/15"
                  >
                    <option value="popular">Nổi bật nhất</option>
                    <option value="price-asc">Giá: Thấp đến Cao</option>
                    <option value="price-desc">Giá: Cao đến Thấp</option>
                    <option value="rating">Đánh giá cao</option>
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
