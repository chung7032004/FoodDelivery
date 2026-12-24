import type { PagedResponse } from "./common";
import type { SelectedModifierSnapshot } from "./modifier";

export interface CartItemDto {
  id: string;
  productId: string;
  quantity: number;
  categoryId: string;
  categoryName: string;
  restaurantId: string;
  productName: string;
  basePrice?: number;
  price: number;
  modifierSignature?: string;
  modifiers?: SelectedModifierSnapshot[];
  imageUrl: string | null;
  addedAt: string;
  updatedAt: string;
}

export type CartResponse = PagedResponse<CartItemDto>;

export interface CartItem {
  dishId: number;
  quantity: number;
}
