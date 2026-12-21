import type { Dish } from '@/types';
import type { ProductResponseDto } from '@/types/product';

export function mapProductToDish(p: ProductResponseDto): Dish {
  return {
    id: p.id,
    name: p.name,
    description: p.description,
    price: p.price,
    mainImageUrl: p.mainImageUrl,
    category: p.categoryName,
    restaurant: p.restaurantName,
    restaurantId: p.restaurantId,
    rating: p.averageRating ?? 0,
    reviewCount: p.reviewCount ?? 0,
    isAvailable: p.isAvailable,
    isFeatured: p.isFeatured,
  };
}
