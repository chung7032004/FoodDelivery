import { MapPin, Plus, Star, Tag } from "lucide-react";
import type { AiSuggestedProduct } from "@/types";
import { getImageUrl } from "@/utils/image";

interface AiProductSuggestionListProps {
  products: AiSuggestedProduct[];
  disabled?: boolean;
  onSelectProduct: (product: AiSuggestedProduct) => void;
}

function formatVnd(amount: number): string {
  return `${Math.round(amount).toLocaleString("vi-VN")}đ`;
}

export function AiProductSuggestionList({
  products,
  disabled = false,
  onSelectProduct,
}: AiProductSuggestionListProps) {
  if (!products.length) return null;

  return (
    <div className="mt-2.5 space-y-2">
      {products.slice(0, 5).map((product) => (
        <div
          key={product.id}
          className="flex gap-2.5 rounded-xl border border-slate-200 bg-white p-2.5 shadow-xs transition hover:border-orange-300"
        >
          <img
            src={getImageUrl(product.main_image_url)}
            alt={product.name}
            className="h-14 w-14 shrink-0 rounded-lg border border-slate-100 object-cover"
            onError={(e) => {
              e.currentTarget.src = "/placeholder-food.png";
            }}
          />

          <div className="min-w-0 flex-1">
            <div className="flex items-start justify-between gap-2">
              <p className="truncate text-[13px] font-semibold text-slate-900">
                {product.name}
              </p>
              <span className="shrink-0 text-[13px] font-bold text-[#E8441A]">
                {formatVnd(product.price)}
              </span>
            </div>

            <p className="mt-0.5 truncate text-[11.5px] text-slate-500">
              {product.restaurant_name}
            </p>

            <div className="mt-1.5 flex flex-wrap items-center gap-1.5 text-[11px] text-slate-600">
              {product.average_rating > 0 && (
                <span className="inline-flex items-center gap-0.5 rounded-md bg-amber-50 px-1.5 py-0.5 font-medium text-amber-700">
                  <Star size={11} className="fill-amber-400 text-amber-400" />
                  {product.average_rating.toFixed(1)}
                </span>
              )}
              {product.distance_km !== null && (
                <span className="inline-flex items-center gap-0.5 rounded-md bg-slate-100 px-1.5 py-0.5">
                  <MapPin size={10} />
                  {product.distance_km.toFixed(1)} km
                </span>
              )}
              {product.has_active_voucher && (
                <span className="inline-flex items-center gap-0.5 rounded-md bg-emerald-50 px-1.5 py-0.5 font-medium text-emerald-700">
                  <Tag size={10} />
                  Có ưu đãi
                </span>
              )}
            </div>

            <button
              type="button"
              disabled={disabled}
              onClick={() => onSelectProduct(product)}
              className="mt-2 inline-flex items-center gap-1 rounded-lg bg-orange-50 px-2.5 py-1 text-[11.5px] font-semibold text-[#E8441A] transition hover:bg-[#E8441A] hover:text-white disabled:opacity-50"
            >
              <Plus size={13} />
              Lên đơn món này
            </button>
          </div>
        </div>
      ))}
    </div>
  );
}
