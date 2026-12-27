export type AiShippingService = "Standard" | "Express";
export type AiPaymentMethod = "Cash" | "VnPay" | "Wallet";

export interface AiSuggestedProduct {
  id: string;
  name: string;
  description: string;
  price: number;
  main_image_url: string | null;
  is_available: boolean;
  is_featured: boolean;
  category_id: string;
  category_name: string;
  restaurant_id: string;
  restaurant_name: string;
  restaurant_is_open: boolean;
  average_rating: number;
  review_count: number;
  distance_km: number | null;
  has_active_voucher: boolean;
  rank_score: number;
  match_reasons: string[];
}

export interface AiUserAddress {
  id: string;
  label: string;
  full_address: string;
  receiver_name: string;
  phone_number: string;
  latitude: number;
  longitude: number;
  is_default: boolean;
}

export interface AiVoucherOption {
  code: string;
  title: string;
  scope?: string | number | null;
  discount_type?: string | number | null;
  is_eligible: boolean;
  ineligible_reason?: string | null;
  estimated_food_discount: number;
  estimated_shipping_discount: number;
  estimated_total_discount: number;
  min_order_amount: number;
}

export interface AiOrderDraftItem {
  product_id: string;
  product_name: string;
  product_image: string | null;
  quantity: number;
  unit_price: number;
  line_total: number;
}

export interface AiOrderDraft {
  restaurant_id: string;
  restaurant_name: string;
  restaurant_address: string;
  items: AiOrderDraftItem[];
  address: AiUserAddress;
  shipping_service: AiShippingService;
  payment_method: AiPaymentMethod;
  wallet_balance?: number | null;
  voucher_code: string | null;
  voucher_title: string | null;
  note: string;
  subtotal: number;
  shipping_fee: number;
  distance_km: number;
  estimated_minutes: number;
  food_discount_amount: number;
  shipping_discount_amount: number;
  total_discount_amount: number;
  total_amount: number;
  available_vouchers: AiVoucherOption[];
}

export interface AiChatRequest {
  session_id?: string | null;
  message: string;
}

export interface AiChatResponse {
  session_id: string;
  reply_text: string;
  provider_name: string;
  model: string;
  suggested_products: AiSuggestedProduct[];
  order_draft: AiOrderDraft | null;
  warnings: string[];
  quick_replies: string[];
}

export interface AiChatMessage {
  id: string;
  role: "user" | "assistant";
  content: string;
  provider_name?: string | null;
  model_name?: string | null;
  suggested_products: AiSuggestedProduct[];
  order_draft: AiOrderDraft | null;
  warnings: string[];
  created_at: string;
}

export interface AiChatSessionSummary {
  id: string;
  title: string;
  has_active_draft: boolean;
  created_at: string;
  updated_at: string;
}

export interface AiChatSessionDetail {
  id: string;
  user_id: string;
  title: string;
  current_draft: AiOrderDraft | null;
  messages: AiChatMessage[];
  created_at: string;
  updated_at: string;
}

export interface AiDraftRecalculateRequest {
  session_id?: string | null;
  items: { product_id: string; quantity: number }[];
  address_id?: string | null;
  shipping_service: AiShippingService;
  payment_method: AiPaymentMethod;
  voucher_code?: string | null;
  auto_best_voucher?: boolean;
  note?: string;
}

export interface AiDraftRecalculateResponse {
  order_draft: AiOrderDraft;
  warnings: string[];
}

export interface AiProviderHealth {
  name: string;
  kind: string;
  model: string;
  priority: number;
  in_cooldown: boolean;
}

export interface AiServiceHealth {
  status: string;
  service: string;
  storage: string;
  pgvector_enabled: boolean;
  semantic_search_enabled: boolean;
  providers: AiProviderHealth[];
}

export interface AiMetricsSummary {
  total_chat_turns: number;
  total_drafts_created: number;
  total_drafts_recalculated: number;
  total_orders_confirmed: number;
  draft_to_order_conversion_rate: number;
  total_confirmed_gmv: number;
  avg_chat_latency_ms: number;
  provider_usage: Record<string, number>;
}

export interface AiEmbeddingSyncResponse {
  status: string;
  pgvector_enabled: boolean;
  checked: number;
  embedded: number;
  skipped_cached: number;
  deleted_orphans?: number;
}
