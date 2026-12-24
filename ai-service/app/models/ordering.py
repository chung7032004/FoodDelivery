from __future__ import annotations

from typing import Literal

from pydantic import BaseModel, Field


class SuggestedProduct(BaseModel):
    id: str
    name: str
    description: str = ""
    price: float
    main_image_url: str | None = None
    is_available: bool = True
    is_featured: bool = False
    category_id: str = ""
    category_name: str = ""
    restaurant_id: str
    restaurant_name: str
    restaurant_is_open: bool = True
    average_rating: float = 0.0
    review_count: int = 0
    distance_km: float | None = None
    has_active_voucher: bool = False
    rank_score: float = 0.0
    match_reasons: list[str] = Field(default_factory=list)


class UserAddress(BaseModel):
    id: str
    label: str = ""
    full_address: str
    receiver_name: str = ""
    phone_number: str = ""
    latitude: float = 0.0
    longitude: float = 0.0
    is_default: bool = False


class VoucherOption(BaseModel):
    code: str
    title: str = ""
    scope: str | int | None = None
    discount_type: str | int | None = None
    is_eligible: bool = False
    ineligible_reason: str | None = None
    estimated_food_discount: float = 0.0
    estimated_shipping_discount: float = 0.0
    estimated_total_discount: float = 0.0
    min_order_amount: float = 0.0


class OrderDraftItem(BaseModel):
    product_id: str
    product_name: str
    product_image: str | None = None
    quantity: int
    unit_price: float
    line_total: float


class OrderDraft(BaseModel):
    restaurant_id: str
    restaurant_name: str
    restaurant_address: str = ""
    items: list[OrderDraftItem]
    address: UserAddress
    shipping_service: Literal["Standard", "Express"] = "Standard"
    payment_method: Literal["Cash", "VnPay", "Wallet"] = "Cash"
    wallet_balance: float | None = None
    voucher_code: str | None = None
    voucher_title: str | None = None
    note: str = ""
    subtotal: float
    shipping_fee: float
    distance_km: float
    estimated_minutes: int
    food_discount_amount: float = 0.0
    shipping_discount_amount: float = 0.0
    total_discount_amount: float = 0.0
    total_amount: float
    available_vouchers: list[VoucherOption] = Field(default_factory=list)


class DraftRecalculateItemInput(BaseModel):
    product_id: str
    quantity: int = Field(gt=0)


class DraftRecalculateRequest(BaseModel):
    session_id: str | None = None
    items: list[DraftRecalculateItemInput] = Field(min_length=1)
    address_id: str | None = None
    shipping_service: Literal["Standard", "Express"] = "Standard"
    payment_method: Literal["Cash", "VnPay", "Wallet"] = "Cash"
    voucher_code: str | None = None
    auto_best_voucher: bool = False
    note: str = ""


class DraftRecalculateResponse(BaseModel):
    order_draft: OrderDraft
    warnings: list[str] = Field(default_factory=list)
