import { api } from "./api";
import type {
  ApiResult,
  MyReviewItem,
  OrderItemReviewRequest,
  PagedResponse,
  ProductReview,
  UpdateReviewRequest,
} from "@/types";

export type {
  MyReviewItem,
  OrderItemReviewRequest,
  ProductReview,
  UpdateReviewRequest,
};

export const reviewService = {
  getProductReviews: async (
    productId: string,
    page = 1,
    pageSize = 10,
  ): Promise<ApiResult<PagedResponse<ProductReview>>> => {
    const { data } = await api.get<ApiResult<PagedResponse<ProductReview>>>(
      `/products/${productId}/reviews`,
      { params: { page, pageSize } },
    );
    return data;
  },

  createOrderReviews: async (
    orderId: string,
    items: OrderItemReviewRequest[],
  ): Promise<ApiResult<null>> => {
    const { data } = await api.post<ApiResult<null>>(`/review/orders/${orderId}`, { items });
    return data;
  },

  getMyReviews: async (
    page = 1,
    pageSize = 10,
  ): Promise<ApiResult<PagedResponse<MyReviewItem>>> => {
    const { data } = await api.get<ApiResult<PagedResponse<MyReviewItem>>>(
      "/review/me/reviews",
      { params: { page, pageSize } },
    );
    return data;
  },

  updateReview: async (
    reviewId: string,
    request: UpdateReviewRequest,
  ): Promise<ApiResult<null>> => {
    const { data } = await api.put<ApiResult<null>>(`/review/${reviewId}`, request);
    return data;
  },
};
