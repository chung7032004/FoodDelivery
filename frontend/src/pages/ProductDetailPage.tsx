import { useEffect, useState } from "react";
import {
  Star,
  MapPin,
  Minus,
  Plus,
  ShoppingCart,
  Store,
  Tag,
  Check,
  ChevronRight,
  Utensils,
} from "lucide-react";
import { HeaderNav } from "@/components/layout/header/HeaderNav";
import { Footer } from "@/components/layout/Footer";
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { productService } from "@/services/product.service";
import { reviewService } from "@/services/review.service";
import { restaurantService } from "@/services/restaurant.service";
import { addressService } from "@/services/address.service";
import { orderService } from "@/services/order.service";
import { ProductDetailResponseDto } from "@/types/product";
import { ApiResult } from "@/types";
import { Link, useNavigate, useParams } from "react-router-dom";
import { getImageUrl } from "@/utils/image";
import { appToast } from "@/utils/toast";
import { useAuth } from "@/contexts/AuthContext";
import { cartQueryKey, cartService } from "@/services/cart.service";
import "leaflet/dist/leaflet.css";
import { RestaurantLocationModal } from "@/components/modals/RestaurantLocationModal";
import Button from "@/components/ui/Button";

function formatVnd(value: number) {
  return value.toLocaleString("vi-VN") + "đ";
}

function StarRow({ rating = 0, size = 14 }) {
  return (
    <div className="flex items-center gap-0.5">
      {[1, 2, 3, 4, 5].map((i) => (
        <Star
          key={i}
          size={size}
          className={
            i <= Math.round(rating)
              ? "fill-[#ffb648] text-[#ffb648]"
              : "fill-transparent text-slate-300"
          }
        />
      ))}
    </div>
  );
}

function RatingDial({ rating = 0, reviewCount = 0 }) {
  const r = 46;
  const circumference = 2 * Math.PI * r;
  const pct = Math.max(0, Math.min(1, rating / 5));
  const offset = circumference * (1 - pct);

  return (
    <div className="flex items-center gap-4">
      <div className="relative shrink-0 w-[108px] h-[108px]">
        <svg width="108" height="108" viewBox="0 0 108 108" className="-rotate-90">
          <circle
            cx="54"
            cy="54"
            r={r}
            fill="none"
            stroke="#e2e8f0"
            strokeWidth="9"
          />
          <circle
            cx="54"
            cy="54"
            r={r}
            fill="none"
            stroke="#fb6900"
            strokeWidth="9"
            strokeLinecap="round"
            strokeDasharray={circumference}
            strokeDashoffset={offset}
            style={{ transition: "stroke-dashoffset 700ms ease" }}
          />
        </svg>
        <div className="absolute inset-0 flex flex-col items-center justify-center">
          <span className="font-serif text-[26px] leading-none text-slate-900">
            {rating.toFixed(1)}
          </span>
          <span className="mt-1 text-[10px] uppercase tracking-wider text-slate-500">
            trên 5
          </span>
        </div>
      </div>
      <div>
        <StarRow rating={rating} size={16} />
        <p className="mt-1.5 text-sm text-slate-500">
          {reviewCount} lượt đánh giá
        </p>
      </div>
    </div>
  );
}

export default function ProductDetailPage() {
  const [selectedImage, setSelectedImage] = useState(0);
  const [quantity, setQuantity] = useState(1);
  const [activeTab, setActiveTab] = useState("desc");
  const [showRestaurantLocation, setShowRestaurantLocation] = useState(false);
  const [selectedByGroup, setSelectedByGroup] = useState<Record<string, string[]>>({});
  const { productId } = useParams<{ productId: string }>();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { isAuthenticated } = useAuth();
  const { data: productDetail } = useQuery({
      queryKey: ['product-detail', productId],
      queryFn: async (): Promise<ApiResult<ProductDetailResponseDto>> => {
        const res = await productService.getDetailById(productId!); // hoặc productId ?? ""
        return res;
      },
      enabled: !!productId,       //không chạy query khi chưa có productId
      staleTime: 5 * 60 * 1000,
  });
  const productReviewsQuery = useInfiniteQuery({
    queryKey: ["product-reviews", productId],
    initialPageParam: 1,
    queryFn: async ({ pageParam }) => {
      const result = await reviewService.getProductReviews(productId!, pageParam, 10);
      if (!result.isSuccess || !result.data) {
        throw new Error(result.message ?? "Không tải được đánh giá.");
      }
      return result.data;
    },
    getNextPageParam: (lastPage) =>
      lastPage.meta.page < lastPage.meta.totalPages ? lastPage.meta.page + 1 : undefined,
    enabled: Boolean(productId && activeTab === "reviews"),
  });
  const productReviews = productReviewsQuery.data?.pages.flatMap((page) => page.data) ?? [];
  const { data: relatedProducts, isLoading: isRelatedLoading } = useQuery({
    queryKey: ["related-products", productDetail?.data?.categoryId, productId],
    queryFn: async () => {
      const result = await productService.getAll({
        categoryId: productDetail?.data?.categoryId,
        page: 1,
        pageSize: 8,
      });
      return result.data?.data.filter((product) => product.id !== productId && product.isAvailable).slice(0, 4) ?? [];
    },
    enabled: !!productDetail?.data?.categoryId,
  });
  const restaurantId = productDetail?.data?.restaurantId;
  const restaurantQuery = useQuery({
    queryKey: ["public-restaurant", restaurantId],
    queryFn: () => restaurantService.getPublicProfile(restaurantId!),
    enabled: Boolean(restaurantId && showRestaurantLocation),
  });
  const customerAddressQuery = useQuery({
    queryKey: ["my-addresses"],
    queryFn: addressService.getMine,
    enabled: isAuthenticated,
  });
  const customerAddresses = customerAddressQuery.data?.data ?? [];
  const defaultAddress = customerAddresses.find((address) => address.isDefault) ?? customerAddresses[0];

  const shippingDistanceQuery = useQuery({
    queryKey: ["restaurant-distance", restaurantId, defaultAddress?.id],
    queryFn: () => {
      if (!defaultAddress || !restaurantId) {
        throw new Error("Không tìm thấy địa chỉ mặc định hoặc nhà hàng.");
      }
      return orderService.calculateShippingFee(defaultAddress.id, restaurantId, 0);
    },
    enabled: showRestaurantLocation && Boolean(defaultAddress && restaurantId),
  });
  const modifierGroups = productDetail?.data?.modifierGroups ?? [];
  const selectedOptionIds = Object.values(selectedByGroup).flat();
  const modifierPriceDelta = modifierGroups
    .flatMap((g) => g.options)
    .filter((o) => selectedOptionIds.includes(o.id))
    .reduce((sum, o) => sum + o.priceDelta, 0);
  const effectiveUnitPrice = (productDetail?.data?.price ?? 0) + modifierPriceDelta;

  const missingRequiredGroup = modifierGroups.find((g) => {
    const picked = (selectedByGroup[g.id] ?? []).length;
    const minNeeded = g.isRequired ? Math.max(1, g.minSelect) : Math.max(0, g.minSelect);
    return picked < minNeeded;
  });

  // Auto-select first available option for required single-select groups (e.g. Size M)
  useEffect(() => {
    const groups = productDetail?.data?.modifierGroups ?? [];
    if (groups.length === 0) {
      setSelectedByGroup({});
      return;
    }
    const defaults: Record<string, string[]> = {};
    for (const g of groups) {
      if (g.selectionType === 0 && g.isRequired) {
        const firstAvailable = g.options.find((o) => o.isAvailable);
        if (firstAvailable) {
          defaults[g.id] = [firstAvailable.id];
        }
      }
    }
    setSelectedByGroup(defaults);
  }, [productDetail?.data?.id]);

  const handleToggleOption = (groupId: string, optionId: string, selectionType: 0 | 1, maxSelect: number) => {
    setSelectedByGroup((prev) => {
      const current = prev[groupId] ?? [];
      if (selectionType === 0) {
        return { ...prev, [groupId]: [optionId] };
      }
      if (current.includes(optionId)) {
        return { ...prev, [groupId]: current.filter((id) => id !== optionId) };
      }
      if (maxSelect > 0 && current.length >= maxSelect) {
        appToast.warning(`Nhóm này chỉ được chọn tối đa ${maxSelect} mục.`);
        return prev;
      }
      return { ...prev, [groupId]: [...current, optionId] };
    });
  };

  const addToCartMutation = useMutation({
    mutationFn: () => cartService.addItem(productId!, quantity, selectedOptionIds),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: cartQueryKey });
      appToast.success("Đã thêm món vào giỏ hàng.");
    },
    onError: (err: unknown) => {
      const msg =
        typeof err === "object" && err !== null && "message" in err && typeof err.message === "string"
          ? err.message
          : "Không thể thêm món vào giỏ hàng.";
      appToast.error(msg);
    },
  });
  useEffect(() => setSelectedImage(0), [productId]);

  return (
    <div className="min-h-screen bg-white font-sans text-slate-900">
      <HeaderNav />
      <style>{`
        @import url('https://fonts.googleapis.com/css2?family=Fraunces:opsz,wght@9..144,500;9..144,600&family=Inter:wght@400;500;600;700&display=swap');
        .font-serif { font-family: 'Fraunces', serif; }
        .font-sans { font-family: 'Inter', sans-serif; }
      `}</style>

      {/* Top bar */}
      <div className="max-w-6xl mx-auto px-5 lg:px-8 h-10 flex items-center justify-between">
        <Link to={`/restaurants/${productDetail?.data?.restaurantId ?? ""}`} className="flex items-center gap-1.5 text-l font-medium text-[#fb6900] hover:underline">
          <Store size={20} className="text-[#fb6900]" />
          {productDetail?.data?.restaurantName}
          <ChevronRight size={16} className="text-[#fb6900]" />
        </Link>
      </div>

      <section className="max-w-6xl mx-auto px-5 lg:px-8 py-8 lg:py-12">
        <div className="grid grid-cols-1 lg:grid-cols-[1.1fr_0.9fr] gap-10">
          {/* ---------------- Gallery ---------------- */}
          <div>
            <div className="relative rounded-2xl overflow-hidden bg-slate-100 aspect-square">
              <img
                src={getImageUrl(productDetail?.data?.images[selectedImage]?.imageUrl ?? productDetail?.data?.images[0]?.imageUrl)}
                alt={productDetail?.data?.name}
                className="w-full h-full object-cover"
              />
              {productDetail?.data?.isFeatured && (
                <span className="absolute top-4 left-4 inline-flex items-center gap-1 rounded-full bg-[#fb6900] px-3 py-1 text-xs font-semibold text-white">
                  Nổi bật
                </span>
              )}
            </div>
            <div className="mt-3 grid grid-cols-4 gap-3">
              {productDetail?.data?.images.map((img, i) => (
                <button
                  key={img.id}
                  onClick={() => setSelectedImage(i)}
                  className={`rounded-xl overflow-hidden aspect-square border-2 transition-colors ${
                    i === selectedImage
                      ? "border-[#fb6900]"
                      : "border-transparent hover:border-slate-300"
                  }`}
                >
                  <img
                    src={getImageUrl(img.imageUrl)}
                    alt=""
                    className="w-full h-full object-cover"
                  />
                </button>
              ))}
            </div>
          </div>

          {/* ---------------- Info panel ---------------- */}
          <div className="lg:sticky lg:top-24 self-start">
            <div className="flex items-center gap-2 text-xs">
              <span className="inline-flex items-center gap-1 rounded-full bg-[#fb6900]/10 text-[#fb6900] px-2.5 py-1 font-medium">
                <Tag size={12} />
                {productDetail?.data?.categoryName}
              </span>
              {productDetail?.data?.isAvailable ? (
                <span className="inline-flex items-center gap-1 rounded-full bg-emerald-50 text-emerald-600 px-2.5 py-1 font-medium">
                  <Check size={12} />
                  Còn hàng
                </span>
              ) : (
                <span className="rounded-full bg-slate-100 text-slate-500 px-2.5 py-1 font-medium">
                  Hết hàng
                </span>
              )}
            </div>

            <h1 className="font-serif text-3xl mt-4 leading-tight text-slate-900">
              {productDetail?.data?.name}
            </h1>

            <div className="mt-4 flex flex-wrap gap-2">
              <Link
                to={`/restaurants/${productDetail?.data?.restaurantId ?? ""}`}
                className="inline-flex h-10 items-center gap-2 rounded-lg border border-orange-200 px-3 text-sm font-semibold text-[#fb6900] hover:bg-orange-50"
              >
                <Store size={16} />
                Trang nhà hàng
              </Link>
              <Button
                type="button"
                onClick={() => setShowRestaurantLocation(true)}
                variant="outline"
              >
                <MapPin size={16} />
                Địa chỉ & khoảng cách
              </Button>
            </div>

            <div className="mt-3 flex items-center gap-2">
              <StarRow rating={productDetail?.data?.averageRating ?? 0} />
              <span className="text-sm text-slate-500">
                {(productDetail?.data?.averageRating ?? 0).toFixed(1)} · {productDetail?.data?.reviewCount ?? 0} đánh giá
              </span>
            </div>

            <p className="font-serif text-3xl text-[#fb6900] mt-5">
              {formatVnd(effectiveUnitPrice)}
              {modifierPriceDelta > 0 && (
                <span className="ml-2 font-sans text-sm font-normal text-slate-400">
                  (Gốc {formatVnd(productDetail?.data?.price ?? 0)} + {formatVnd(modifierPriceDelta)})
                </span>
              )}
            </p>

            <p className="mt-4 text-sm leading-relaxed text-slate-600">
              {productDetail?.data?.description}
            </p>

            {/* Product Modifiers / Toppings */}
            {modifierGroups.length > 0 && (
              <div className="mt-6 space-y-4">
                {modifierGroups.map((group) => {
                  const picked = selectedByGroup[group.id] ?? [];
                  return (
                    <div
                      key={group.id}
                      className="rounded-2xl border border-slate-200 bg-slate-50/60 p-4"
                    >
                      <div className="mb-2.5 flex items-center justify-between gap-2">
                        <div>
                          <h3 className="text-sm font-bold text-slate-900">{group.name}</h3>
                          {group.description && (
                            <p className="text-xs text-slate-500">{group.description}</p>
                          )}
                        </div>
                        <span
                          className={`rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
                            group.isRequired
                              ? "bg-orange-100 text-[#E8441A]"
                              : "bg-slate-200/80 text-slate-600"
                          }`}
                        >
                          {group.isRequired ? "Bắt buộc" : "Tùy chọn"}
                          {group.selectionType === 1 ? ` · Tối đa ${group.maxSelect}` : " · Chọn 1"}
                        </span>
                      </div>

                      <div className="space-y-1.5">
                        {group.options.map((opt) => {
                          const isChecked = picked.includes(opt.id);
                          return (
                            <label
                              key={opt.id}
                              className={`flex cursor-pointer items-center justify-between gap-3 rounded-xl border px-3 py-2 text-sm transition ${
                                !opt.isAvailable
                                  ? "cursor-not-allowed border-slate-100 bg-slate-100/70 text-slate-400"
                                  : isChecked
                                    ? "border-[#fb6900] bg-orange-50/70 text-slate-900"
                                    : "border-slate-200 bg-white text-slate-700 hover:border-orange-200"
                              }`}
                            >
                              <span className="flex items-center gap-2.5">
                                <input
                                  type={group.selectionType === 0 ? "radio" : "checkbox"}
                                  name={`modifier-group-${group.id}`}
                                  disabled={!opt.isAvailable}
                                  checked={isChecked}
                                  onChange={() =>
                                    handleToggleOption(
                                      group.id,
                                      opt.id,
                                      group.selectionType,
                                      group.maxSelect,
                                    )
                                  }
                                  className="h-4 w-4 accent-[#fb6900]"
                                />
                                <span className={!opt.isAvailable ? "line-through" : "font-medium"}>
                                  {opt.name}
                                </span>
                                {!opt.isAvailable && (
                                  <span className="rounded bg-slate-200 px-1.5 py-0.5 text-[10px] font-semibold text-slate-500">
                                    Tạm hết
                                  </span>
                                )}
                              </span>
                              <span className="text-xs font-semibold text-[#fb6900]">
                                {opt.priceDelta > 0 ? `+${formatVnd(opt.priceDelta)}` : "Miễn phí"}
                              </span>
                            </label>
                          );
                        })}
                      </div>
                    </div>
                  );
                })}
              </div>
            )}

            <div className="mt-6 flex items-center gap-4">
              <div className="flex items-center border border-slate-300 rounded-xl overflow-hidden">
                <button
                  onClick={() => setQuantity((q) => Math.max(1, q - 1))}
                  className="w-10 h-11 flex items-center justify-center text-slate-500 hover:text-slate-900 hover:bg-slate-100 transition-colors"
                >
                  <Minus size={16} />
                </button>
                <span className="w-10 text-center text-sm font-medium text-slate-900">
                  {quantity}
                </span>
                <button
                  onClick={() => setQuantity((q) => Math.min(20, q + 1))}
                  className="w-10 h-11 flex items-center justify-center text-slate-500 hover:text-slate-900 hover:bg-slate-100 transition-colors"
                >
                  <Plus size={16} />
                </button>
              </div>

              <button
                onClick={() => {
                  if (!isAuthenticated) {
                    navigate("/login", { state: { returnTo: `/product/${productId}` } });
                    return;
                  }
                  if (missingRequiredGroup) {
                    appToast.warning(`Vui lòng chọn mục bắt buộc cho "${missingRequiredGroup.name}".`);
                    return;
                  }
                  addToCartMutation.mutate();
                }}
                disabled={!productDetail?.data?.isAvailable || addToCartMutation.isPending}
                className="flex-1 h-11 rounded-xl bg-[#fb6900] text-white font-semibold text-sm flex items-center justify-center gap-2 hover:bg-[#e35f00] transition-colors disabled:cursor-not-allowed disabled:opacity-50"
              >
                <ShoppingCart size={17} />
                {addToCartMutation.isPending ? "Đang thêm..." : `Thêm vào giỏ · ${formatVnd(effectiveUnitPrice * quantity)}`}
              </button>
            </div>

            <div className="mt-4 space-y-3">
              <button
                type="button"
                onClick={() => {
                  if (!isAuthenticated) {
                    navigate("/login");
                    return;
                  }
                  if (missingRequiredGroup) {
                    appToast.warning(`Vui lòng chọn mục bắt buộc cho "${missingRequiredGroup.name}".`);
                    return;
                  }
                  const modQuery =
                    selectedOptionIds.length > 0
                      ? `&modifierOptionIds=${selectedOptionIds.join(",")}`
                      : "";
                  navigate(`/checkout?productId=${productId}&quantity=${quantity}${modQuery}`);
                }}
                disabled={!productDetail?.data?.isAvailable}
                className="flex h-11 w-full items-center justify-center gap-2 rounded-xl border border-[#fb6900] font-semibold text-sm text-[#fb6900] transition-colors hover:bg-orange-50 disabled:cursor-not-allowed disabled:opacity-50"
              >
                {!isAuthenticated
                  ? "Đăng nhập để đặt hàng"
                  : `Tiến hành đặt hàng · ${formatVnd(effectiveUnitPrice * quantity)}`}
              </button>
            </div>
          </div>
        </div>

        {/* ---------------- Tabs ---------------- */}
        <div className="mt-12 border-b border-slate-200 flex gap-6">
          {[
            { key: "desc", label: "Mô tả" },
            { key: "reviews", label: `Đánh giá (${productDetail?.data?.reviewCount ?? 0})` },
          ].map((tab) => (
            <button
              key={tab.key}
              onClick={() => setActiveTab(tab.key)}
              className={`pb-3 text-sm font-medium border-b-2 transition-colors ${
                activeTab === tab.key
                  ? "border-[#fb6900] text-slate-900"
                  : "border-transparent text-slate-500 hover:text-slate-900"
              }`}
            >
              {tab.label}
            </button>
          ))}
        </div>

        {activeTab === "desc" ? (
          <div className="mt-6 max-w-2xl text-sm leading-relaxed text-slate-600">
            <p>{productDetail?.data?.description || "Chưa có mô tả chi tiết cho món ăn này."}</p>
          </div>
        ) : (
          <div className="mt-6 grid grid-cols-1 lg:grid-cols-[0.8fr_1.2fr] gap-10">
            <div className="rounded-xl border border-slate-200 p-5">
              <RatingDial
                rating={productDetail?.data?.averageRating ?? 0}
                reviewCount={productDetail?.data?.reviewCount ?? 0}
              />
              <div className="mt-5 border-t border-slate-100 pt-4 text-sm text-slate-500">
                Điểm đánh giá được tính từ nhận xét của khách hàng đã mua món này.
              </div>
            </div>

            <div className="space-y-5">
              {productReviewsQuery.isLoading ? (
                <p className="py-6 text-sm text-slate-500">Đang tải đánh giá...</p>
              ) : productReviewsQuery.isError ? (
                <p role="alert" className="py-6 text-sm text-red-600">
                  {productReviewsQuery.error instanceof Error
                    ? productReviewsQuery.error.message
                    : "Không tải được đánh giá."}
                </p>
              ) : productReviews.length === 0 ? (
                <p className="rounded-xl border border-slate-200 p-5 text-sm text-slate-500">
                  Món ăn chưa có đánh giá nào.
                </p>
              ) : productReviews.map((r, index) => (
                <div
                  key={`${r.createdAt}-${index}`}
                  className="rounded-xl border border-slate-200 p-4"
                >
                  <div className="flex items-center justify-between">
                    <div className="flex items-center gap-2.5">
                      <div className="w-8 h-8 rounded-full bg-[#fb6900]/15 text-[#fb6900] text-xs font-semibold flex items-center justify-center">
                        {r.avatarUrl ? (
                          <img src={getImageUrl(r.avatarUrl)} alt="" className="h-8 w-8 rounded-full object-cover" />
                        ) : (
                          r.customerName.charAt(0)
                        )}
                      </div>
                      <span className="text-sm font-medium text-slate-900">
                        {r.customerName}
                      </span>
                    </div>
                    <span className="text-xs text-slate-500">
                      {new Intl.DateTimeFormat("vi-VN", { dateStyle: "medium" }).format(new Date(r.createdAt))}
                    </span>
                  </div>
                  <div className="mt-2.5">
                    <StarRow rating={r.rating} size={13} />
                  </div>
                  {r.comment && <p className="mt-2 text-sm leading-relaxed text-slate-600">{r.comment}</p>}
                </div>
              ))}

              {productReviewsQuery.hasNextPage && (
                <button
                  type="button"
                  onClick={() => void productReviewsQuery.fetchNextPage()}
                  disabled={productReviewsQuery.isFetchingNextPage}
                  className="w-full h-10 rounded-xl border border-slate-300 text-sm text-slate-600 hover:text-slate-900 hover:border-slate-400 transition-colors disabled:opacity-50"
                >
                  {productReviewsQuery.isFetchingNextPage ? "Đang tải..." : "Xem thêm đánh giá"}
                </button>
              )}
            </div>
          </div>
        )}

        <section className="mt-14 border-t border-slate-200 pt-8">
          <div className="flex items-end justify-between gap-4 mb-5">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wider text-[#fb6900]">Có thể bạn thích</p>
              <h2 className="mt-1 font-serif text-2xl text-slate-900">Món cùng danh mục</h2>
            </div>
            <Link to={`/products?categoryId=${productDetail?.data?.categoryId ?? ""}`} className="text-sm font-medium text-[#fb6900] hover:underline">
              Xem tất cả
            </Link>
          </div>
          {isRelatedLoading ? (
            <p className="py-8 text-sm text-slate-500">Đang tải món gợi ý...</p>
          ) : relatedProducts?.length ? (
            <div className="grid grid-cols-2 gap-4 sm:grid-cols-4">
              {relatedProducts.map((product) => (
                <Link key={product.id} to={`/product/${product.id}`} className="group min-w-0">
                  <div className="aspect-square overflow-hidden rounded-lg bg-slate-100">
                    {product.mainImageUrl ? (
                      <img src={getImageUrl(product.mainImageUrl)} alt={product.name} className="h-full w-full object-cover transition-transform group-hover:scale-105" />
                    ) : (
                      <div className="flex h-full items-center justify-center text-slate-300"><Utensils size={32} /></div>
                    )}
                  </div>
                  <h3 className="mt-2 line-clamp-2 text-sm font-semibold text-slate-800 group-hover:text-[#fb6900]">{product.name}</h3>
                  <p className="mt-1 text-sm font-semibold text-[#fb6900]">{formatVnd(product.price)}</p>
                </Link>
              ))}
            </div>
          ) : (
            <p className="py-8 text-sm text-slate-500">Chưa có món gợi ý trong danh mục này.</p>
          )}
        </section>
      </section>
      <Footer />
      <RestaurantLocationModal
        isOpen={showRestaurantLocation}
        onClose={() => setShowRestaurantLocation(false)}
        restaurant={restaurantQuery.data?.data ?? null}
        defaultAddress={defaultAddress ?? null}
        isAuthenticated={isAuthenticated}
        isLoadingRestaurant={restaurantQuery.isPending}
        isLoadingAddress={customerAddressQuery.isPending}
        restaurantError={restaurantQuery.error ? "Không thể tải địa chỉ nhà hàng." : null}
        shippingDistance={shippingDistanceQuery.data?.data ?? null}
        shippingLoading={shippingDistanceQuery.isPending}
        distanceError={shippingDistanceQuery.data && !shippingDistanceQuery.data.isSuccess ? shippingDistanceQuery.data.message : null}
      />
    </div>
  );
}