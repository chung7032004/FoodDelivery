export interface ProductReview {
  customerName: string;
  avatarUrl: string;
  rating: number;
  comment: string | null;
  createdAt: string;
}

export interface OrderItemReviewRequest {
  orderItemId: string;
  rating: number;
  comment: string;
}

export interface MyReviewItem {
  id: string;
  productId: string;
  productName: string;
  productImageUrl: string | null;
  rating: number;
  comment: string | null;
  createdAt: string;
  isHidden: boolean;
}

export interface UpdateReviewRequest {
  rating: number;
  comment: string;
}
