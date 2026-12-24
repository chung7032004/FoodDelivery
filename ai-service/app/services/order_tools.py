from __future__ import annotations

import asyncio
import difflib
import json
import math
import re
import unicodedata
from dataclasses import dataclass, field
from typing import Any

from app.clients.backend_client import BackendApiError, BackendClient
from app.db.vector_store import SemanticSearchService
from app.models.llm import LlmToolDefinition
from app.models.ordering import (
    OrderDraft,
    OrderDraftItem,
    SuggestedProduct,
    UserAddress,
    VoucherOption,
)


def normalize_vi_text(text: str | None) -> str:
    """Lowercase and strip Vietnamese diacritics for accent-insensitive search."""
    if not text:
        return ""
    replaced = text.replace("đ", "d").replace("Đ", "D")
    decomposed = unicodedata.normalize("NFKD", replaced)
    stripped = "".join(ch for ch in decomposed if not unicodedata.combining(ch))
    cleaned = re.sub(r"[^a-zA-Z0-9\s]", " ", stripped.lower())
    return re.sub(r"\s+", " ", cleaned).strip()


def haversine_km(lat1: float, lon1: float, lat2: float, lon2: float) -> float | None:
    if (lat1 == 0.0 and lon1 == 0.0) or (lat2 == 0.0 and lon2 == 0.0):
        return None
    r = 6371.0
    d_lat = math.radians(lat2 - lat1)
    d_lon = math.radians(lon2 - lon1)
    a = (
        math.sin(d_lat / 2) ** 2
        + math.cos(math.radians(lat1)) * math.cos(math.radians(lat2)) * math.sin(d_lon / 2) ** 2
    )
    c = 2 * math.atan2(math.sqrt(a), math.sqrt(max(0.0, 1.0 - a)))
    return round(r * c * 1.25, 2)  # road factor approximation


@dataclass
class ToolExecutionOutput:
    tool_result_json: str
    suggested_products: list[SuggestedProduct] = field(default_factory=list)
    order_draft: OrderDraft | None = None
    warnings: list[str] = field(default_factory=list)


class AiOrderToolsService:
    """Implements the 4 grounded EatRush ordering tools with smart ranking & real backend pricing."""

    def __init__(
        self,
        backend_client: BackendClient,
        semantic_search: SemanticSearchService | None = None,
    ) -> None:
        self._backend = backend_client
        self._semantic_search = semantic_search

    @staticmethod
    def get_tool_definitions() -> list[LlmToolDefinition]:
        return [
            LlmToolDefinition(
                name="search_products",
                description=(
                    "Tìm và xếp hạng các món ăn đang mở bán trong hệ thống EatRush theo từ khóa, "
                    "danh mục, khoảng giá, nhà hàng. Tự động ưu tiên quán đang mở, đánh giá cao, gần khách và có voucher."
                ),
                parameters_schema={
                    "type": "object",
                    "properties": {
                        "keyword": {
                            "type": "string",
                            "description": "Từ khóa món ăn, nguyên liệu hoặc tên quán (vd: 'cơm sườn', 'trà đào', 'phở').",
                        },
                        "category": {
                            "type": "string",
                            "description": "Tên danh mục mong muốn (vd: 'Cơm', 'Đồ uống', 'Bún Phở').",
                        },
                        "restaurant_id": {
                            "type": "string",
                            "description": "UUID của nhà hàng nếu muốn tìm thêm món trong cùng 1 quán.",
                        },
                        "min_price": {
                            "type": "number",
                            "description": "Giá tối thiểu (VND).",
                        },
                        "max_price": {
                            "type": "number",
                            "description": "Giá tối đa mỗi món (VND).",
                        },
                        "only_open": {
                            "type": "boolean",
                            "description": "Chỉ lấy món từ quán đang mở cửa (mặc định true).",
                        },
                        "limit": {
                            "type": "integer",
                            "description": "Số món tối đa trả về (1-10, mặc định 6).",
                        },
                    },
                },
            ),
            LlmToolDefinition(
                name="get_user_addresses",
                description="Lấy danh sách sổ địa chỉ giao hàng của khách hàng hiện tại (bao gồm địa chỉ mặc định).",
                parameters_schema={
                    "type": "object",
                    "properties": {},
                },
            ),
            LlmToolDefinition(
                name="get_available_vouchers",
                description="Lấy danh sách mã giảm giá (voucher) khả dụng cho 1 nhà hàng với tạm tính và phí ship ước tính.",
                parameters_schema={
                    "type": "object",
                    "properties": {
                        "restaurant_id": {"type": "string", "description": "UUID nhà hàng."},
                        "subtotal": {"type": "number", "description": "Tổng tiền món trước giảm giá (VND)."},
                        "shipping_fee": {"type": "number", "description": "Phí ship ước tính (VND)."},
                    },
                    "required": ["restaurant_id", "subtotal"],
                },
            ),
            LlmToolDefinition(
                name="build_order_draft",
                description=(
                    "Tạo bản nháp đơn hàng (OrderDraft) với giá món, phí ship thực tế theo GPS và voucher do Backend tính. "
                    "KHÔNG đặt đơn thật; chỉ tạo bản nháp để khách xác nhận trên UI. Tất cả món phải cùng 1 nhà hàng."
                ),
                parameters_schema={
                    "type": "object",
                    "properties": {
                        "items": {
                            "type": "array",
                            "description": "Danh sách món ăn cần lên đơn nháp.",
                            "items": {
                                "type": "object",
                                "properties": {
                                    "product_id": {"type": "string", "description": "UUID thật của sản phẩm từ search_products."},
                                    "quantity": {"type": "integer", "description": "Số lượng (> 0)."},
                                },
                                "required": ["product_id", "quantity"],
                            },
                        },
                        "address_id": {
                            "type": "string",
                            "description": "UUID địa chỉ giao hàng (bỏ trống sẽ dùng địa chỉ mặc định của khách).",
                        },
                        "shipping_service": {
                            "type": "string",
                            "enum": ["Standard", "Express"],
                            "description": "Loại giao hàng: Standard (tiêu chuẩn) hoặc Express (hỏa tốc).",
                        },
                        "payment_method": {
                            "type": "string",
                            "enum": ["Cash", "VnPay", "Wallet"],
                            "description": "Hình thức thanh toán: Cash (COD), VnPay, hoặc Wallet (ví nội bộ EatRush).",
                        },
                        "voucher_code": {
                            "type": "string",
                            "description": "Mã giảm giá cụ thể khách muốn dùng (tùy chọn).",
                        },
                        "auto_best_voucher": {
                            "type": "boolean",
                            "description": "Tự động chọn mã giảm giá nhiều tiền nhất nếu không truyền voucher_code (mặc định true).",
                        },
                        "note": {
                            "type": "string",
                            "description": "Ghi chú cho quán/tài xế (vd: 'ít cơm', 'không hành').",
                        },
                    },
                    "required": ["items"],
                },
            ),
            LlmToolDefinition(
                name="get_my_order_history",
                description=(
                    "Lấy lịch sử các đơn hàng gần đây của khách (kèm danh sách món, product_id thật, số lượng và các món hay ăn nhất). "
                    "Dùng khi khách muốn đặt lại đơn cũ (vd: 'đặt lại đơn hôm qua', 'đặt lại đơn gần nhất') hoặc gợi ý món theo khẩu vị đã từng đặt."
                ),
                parameters_schema={
                    "type": "object",
                    "properties": {
                        "limit": {
                            "type": "integer",
                            "description": "Số đơn gần nhất cần xem (1-10, mặc định 5).",
                        },
                    },
                },
            ),
            LlmToolDefinition(
                name="get_my_active_orders",
                description=(
                    "Kiểm tra các đơn hàng đang xử lý / đang giao của khách (trạng thái, thời gian dự kiến, quán, thông tin tài xế và khoảng cách). "
                    "Dùng khi khách hỏi 'đơn của mình tới đâu rồi?', 'shipper sắp tới chưa?', 'trạng thái đơn hàng hiện tại'."
                ),
                parameters_schema={
                    "type": "object",
                    "properties": {},
                },
            ),
        ]

    async def execute_tool(
        self,
        name: str,
        arguments: dict[str, Any],
        auth_header: str,
    ) -> ToolExecutionOutput:
        try:
            if name == "search_products":
                return await self.search_products_tool(arguments, auth_header)
            if name == "get_user_addresses":
                return await self.get_user_addresses_tool(auth_header)
            if name == "get_available_vouchers":
                return await self.get_available_vouchers_tool(arguments, auth_header)
            if name == "build_order_draft":
                return await self.build_order_draft_tool(arguments, auth_header)
            if name == "get_my_order_history":
                return await self.get_my_order_history_tool(arguments, auth_header)
            if name == "get_my_active_orders":
                return await self.get_my_active_orders_tool(auth_header)
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {"ok": False, "error_code": "UNKNOWN_TOOL", "message": f"Tool '{name}' không tồn tại."},
                    ensure_ascii=False,
                )
            )
        except BackendApiError as exc:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": False,
                        "error_code": exc.error_code,
                        "message": exc.message,
                        "status_code": exc.status_code,
                    },
                    ensure_ascii=False,
                )
            )

    async def search_products_tool(
        self,
        arguments: dict[str, Any],
        auth_header: str | None = None,
    ) -> ToolExecutionOutput:
        keyword = str(arguments.get("keyword") or "").strip()
        category = str(arguments.get("category") or "").strip()
        restaurant_id = str(arguments.get("restaurant_id") or "").strip() or None
        min_price = _to_float(arguments.get("min_price"))
        max_price = _to_float(arguments.get("max_price"))
        only_open = bool(arguments.get("only_open", True))
        limit = min(max(_to_int(arguments.get("limit"), default=6), 1), 10)

        # Fetch candidate products (try direct backend query first, then broad catalog for Vietnamese fuzzy search).
        raw_products = await self._backend.search_products(
            query=keyword or None,
            page=1,
            page_size=50,
            restaurant_id=restaurant_id,
        )
        if (keyword or category) and len(raw_products) < limit:
            broad = await self._backend.search_products(
                query=None,
                page=1,
                page_size=100,
                restaurant_id=restaurant_id,
            )
            seen = {str(p.get("id")) for p in raw_products}
            for item in broad:
                pid = str(item.get("id"))
                if pid not in seen:
                    raw_products.append(item)
                    seen.add(pid)

        # Hard-filter availability and price range early.
        available_products = [
            p
            for p in raw_products
            if p.get("isAvailable", True) is True
            and (min_price is None or float(p.get("price") or 0) >= min_price)
            and (max_price is None or float(p.get("price") or 0) <= max_price)
        ]

        if not available_products:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {"ok": True, "count": 0, "products": [], "message": "Không tìm thấy món phù hợp."},
                    ensure_ascii=False,
                )
            )

        # Fetch user's default address (for GPS distance), restaurant open/GPS info,
        # public vouchers, and optional semantic similarity scores in parallel.
        unique_restaurant_ids = list({str(p.get("restaurantId")) for p in available_products if p.get("restaurantId")})[:15]
        default_address_task = self._try_get_default_address(auth_header)
        public_vouchers_task = self._backend.get_public_vouchers()
        semantic_query = " ".join(part for part in [keyword, category] if part).strip()
        semantic_scores_task = (
            self._semantic_search.score_candidates(semantic_query, available_products)
            if (self._semantic_search is not None and self._semantic_search.is_enabled and semantic_query)
            else _empty_scores()
        )
        restaurant_tasks = [self._backend.get_public_restaurant(rid) for rid in unique_restaurant_ids]

        default_address, public_vouchers, semantic_scores, *restaurant_profiles = await asyncio.gather(
            default_address_task,
            public_vouchers_task,
            semantic_scores_task,
            *restaurant_tasks,
        )
        restaurant_map: dict[str, dict[str, Any]] = {
            rid: prof
            for rid, prof in zip(unique_restaurant_ids, restaurant_profiles)
            if isinstance(prof, dict)
        }

        has_platform_voucher = any(
            v.get("isActive", True) and not v.get("restaurantId")
            for v in public_vouchers
        )
        voucher_restaurant_ids = {
            str(v.get("restaurantId"))
            for v in public_vouchers
            if v.get("isActive", True) and v.get("restaurantId")
        }

        norm_keyword = normalize_vi_text(keyword)
        keyword_tokens = [t for t in norm_keyword.split(" ") if t]
        norm_category = normalize_vi_text(category)

        ranked: list[SuggestedProduct] = []
        for p in available_products:
            rid = str(p.get("restaurantId") or "")
            rest_profile = restaurant_map.get(rid)
            is_open = bool(rest_profile.get("isOpen", True)) if rest_profile else True
            if only_open and not is_open:
                continue

            name = str(p.get("name") or "")
            desc = str(p.get("description") or "")
            cat_name = str(p.get("categoryName") or "")
            rest_name = str(p.get("restaurantName") or (rest_profile.get("name") if rest_profile else "") or "")

            norm_name = normalize_vi_text(name)
            norm_cat = normalize_vi_text(cat_name)
            norm_desc = normalize_vi_text(desc)
            norm_rest = normalize_vi_text(rest_name)

            # Hybrid relevance scoring: lexical (Vietnamese accent-folded) + semantic vector similarity
            pid_str = str(p.get("id") or "")
            semantic_sim = float(semantic_scores.get(pid_str, 0.0))
            semantic_score = round(semantic_sim * 35.0, 2) if semantic_sim > 0.0 else 0.0

            text_score = 0.0
            if norm_keyword:
                if norm_keyword in norm_name:
                    text_score += 45.0
                elif norm_keyword in norm_cat:
                    text_score += 30.0
                elif norm_keyword in norm_desc:
                    text_score += 22.0
                elif norm_keyword in norm_rest:
                    text_score += 20.0
                else:
                    # Partial + typo-tolerant token matching on product name/category/description
                    # (e.g. "ca nup hap" matches "Ca Nuc Hap Da Nang") without false-matching drinks by restaurant name.
                    product_tokens = (norm_name + " " + norm_cat + " " + norm_desc).split()
                    matched_tokens = sum(
                        1
                        for tok in keyword_tokens
                        if _token_matches(tok, norm_name, norm_cat, norm_desc, product_tokens)
                    )
                    if matched_tokens > 0:
                        text_score += 30.0 * (matched_tokens / len(keyword_tokens))
                    elif semantic_score <= 0.0:
                        continue

            if norm_category:
                if norm_category in norm_cat or norm_cat in norm_category:
                    text_score += 20.0
                elif norm_category in norm_name:
                    text_score += 12.0
                elif semantic_score <= 0.0:
                    continue

            rating = float(p.get("averageRating") or 0.0)
            review_count = int(p.get("reviewCount") or 0)
            # Confidence-weighted rating score (0..20)
            rating_score = (rating / 5.0) * 16.0 + min(review_count, 20) * 0.2

            distance_km: float | None = None
            distance_score = 0.0
            if default_address and rest_profile:
                distance_km = haversine_km(
                    default_address.latitude,
                    default_address.longitude,
                    float(rest_profile.get("latitude") or 0.0),
                    float(rest_profile.get("longitude") or 0.0),
                )
                if distance_km is not None:
                    distance_score = max(0.0, 15.0 - distance_km * 1.5)

            has_voucher = (rid in voucher_restaurant_ids) or has_platform_voucher
            voucher_score = 6.0 if (rid in voucher_restaurant_ids) else (2.5 if has_platform_voucher else 0.0)
            featured_score = 4.0 if bool(p.get("isFeatured", False)) else 0.0

            total_score = round(
                text_score + semantic_score + rating_score + distance_score + voucher_score + featured_score,
                2,
            )

            reasons: list[str] = []
            if semantic_sim > 0.0 and text_score == 0.0:
                reasons.append("Phù hợp nhu cầu tìm kiếm")
            if rating >= 4.0 and review_count > 0:
                reasons.append(f"Đánh giá {rating:.1f}★ ({review_count} lượt)")
            if distance_km is not None and distance_km <= 5.0:
                reasons.append(f"Gần bạn (~{distance_km:.1f} km)")
            if rid in voucher_restaurant_ids:
                reasons.append("Quán đang có mã giảm giá")
            elif has_platform_voucher:
                reasons.append("Có mã ưu đãi sàn")
            if bool(p.get("isFeatured", False)):
                reasons.append("Món nổi bật")

            ranked.append(
                SuggestedProduct(
                    id=str(p.get("id")),
                    name=name,
                    description=desc,
                    price=float(p.get("price") or 0.0),
                    main_image_url=p.get("mainImageUrl"),
                    is_available=True,
                    is_featured=bool(p.get("isFeatured", False)),
                    category_id=str(p.get("categoryId") or ""),
                    category_name=cat_name,
                    restaurant_id=rid,
                    restaurant_name=rest_name,
                    restaurant_is_open=is_open,
                    average_rating=rating,
                    review_count=review_count,
                    distance_km=distance_km,
                    has_active_voucher=has_voucher,
                    rank_score=total_score,
                    match_reasons=reasons,
                )
            )

        ranked.sort(key=lambda item: (-item.rank_score, item.price))
        top_products = ranked[:limit]

        payload = {
            "ok": True,
            "count": len(top_products),
            "products": [item.model_dump() for item in top_products],
        }
        return ToolExecutionOutput(
            tool_result_json=json.dumps(payload, ensure_ascii=False),
            suggested_products=top_products,
        )

    async def get_user_addresses_tool(self, auth_header: str) -> ToolExecutionOutput:
        addresses = await self._backend.get_my_addresses(auth_header)
        default_addr = next((a for a in addresses if a.is_default), addresses[0] if addresses else None)
        payload = {
            "ok": True,
            "count": len(addresses),
            "default_address_id": default_addr.id if default_addr else None,
            "addresses": [a.model_dump() for a in addresses],
        }
        return ToolExecutionOutput(tool_result_json=json.dumps(payload, ensure_ascii=False))

    async def get_available_vouchers_tool(
        self,
        arguments: dict[str, Any],
        auth_header: str,
    ) -> ToolExecutionOutput:
        restaurant_id = str(arguments.get("restaurant_id") or "").strip()
        subtotal = _to_float(arguments.get("subtotal")) or 0.0
        shipping_fee = _to_float(arguments.get("shipping_fee")) or 0.0
        if not restaurant_id:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {"ok": False, "error_code": "RESTAURANT_REQUIRED", "message": "Thiếu restaurant_id."},
                    ensure_ascii=False,
                )
            )

        vouchers = await self._backend.get_available_vouchers(
            auth_header=auth_header,
            restaurant_id=restaurant_id,
            subtotal=subtotal,
            shipping_fee=shipping_fee,
        )
        eligible = sorted(
            [v for v in vouchers if v.is_eligible],
            key=lambda v: -v.estimated_total_discount,
        )
        payload = {
            "ok": True,
            "best_voucher_code": eligible[0].code if eligible and eligible[0].estimated_total_discount > 0 else None,
            "vouchers": [v.model_dump() for v in vouchers],
        }
        return ToolExecutionOutput(tool_result_json=json.dumps(payload, ensure_ascii=False))

    async def build_order_draft_tool(
        self,
        arguments: dict[str, Any],
        auth_header: str,
    ) -> ToolExecutionOutput:
        raw_items = arguments.get("items")
        if not isinstance(raw_items, list) or len(raw_items) == 0:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": False,
                        "error_code": "ORDER_ITEMS_REQUIRED",
                        "message": "Đơn nháp phải có ít nhất một món ăn.",
                    },
                    ensure_ascii=False,
                )
            )

        merged_qty: dict[str, int] = {}
        ordered_ids: list[str] = []
        for entry in raw_items:
            if not isinstance(entry, dict):
                continue
            pid = str(entry.get("product_id") or "").strip()
            qty = _to_int(entry.get("quantity"), default=0)
            if not pid or qty <= 0:
                return ToolExecutionOutput(
                    tool_result_json=json.dumps(
                        {
                            "ok": False,
                            "error_code": "INVALID_QUANTITY",
                            "message": "Mã sản phẩm hoặc số lượng không hợp lệ.",
                        },
                        ensure_ascii=False,
                    )
                )
            if pid not in merged_qty:
                ordered_ids.append(pid)
                merged_qty[pid] = qty
            else:
                merged_qty[pid] += qty

        # Fetch authoritative product details, user addresses, and wallet balance in parallel.
        addresses_task = self._backend.get_my_addresses(auth_header)
        wallet_balance_task = self._backend.get_wallet_balance(auth_header)
        product_tasks = [self._backend.get_product_by_id(pid) for pid in ordered_ids]
        addresses, wallet_balance, *product_details = await asyncio.gather(
            addresses_task,
            wallet_balance_task,
            *product_tasks,
        )

        missing_ids = [pid for pid, detail in zip(ordered_ids, product_details) if detail is None]
        if missing_ids:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": False,
                        "error_code": "PRODUCT_NOT_FOUND",
                        "message": "Một hoặc nhiều món ăn không tồn tại trong hệ thống.",
                        "missing_product_ids": missing_ids,
                    },
                    ensure_ascii=False,
                )
            )

        products_by_id: dict[str, dict[str, Any]] = {
            pid: detail for pid, detail in zip(ordered_ids, product_details) if detail is not None
        }

        for pid in ordered_ids:
            p = products_by_id[pid]
            if not bool(p.get("isAvailable", False)):
                return ToolExecutionOutput(
                    tool_result_json=json.dumps(
                        {
                            "ok": False,
                            "error_code": "PRODUCT_UNAVAILABLE",
                            "message": f"Món '{p.get('name')}' hiện đang ngừng bán.",
                        },
                        ensure_ascii=False,
                    )
                )

        restaurant_groups: dict[str, dict[str, Any]] = {}
        for pid in ordered_ids:
            p = products_by_id[pid]
            rid = str(p.get("restaurantId") or "")
            if rid not in restaurant_groups:
                restaurant_groups[rid] = {
                    "restaurant_id": rid,
                    "restaurant_name": str(p.get("restaurantName") or ""),
                    "products": [],
                }
            restaurant_groups[rid]["products"].append(str(p.get("name") or ""))

        if len(restaurant_groups) > 1:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": False,
                        "error_code": "MIXED_RESTAURANTS",
                        "message": "Không thể đặt món từ nhiều quán trong cùng 1 đơn. Vui lòng chọn 1 quán hoặc tách đơn.",
                        "restaurants": list(restaurant_groups.values()),
                    },
                    ensure_ascii=False,
                )
            )

        restaurant_id = next(iter(restaurant_groups.keys()))
        restaurant = await self._backend.get_public_restaurant(restaurant_id)
        if restaurant is None:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": False,
                        "error_code": "RESTAURANT_NOT_CONFIGURED",
                        "message": "Không tìm thấy thông tin cửa hàng.",
                    },
                    ensure_ascii=False,
                )
            )

        if not bool(restaurant.get("isOpen", False)):
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": False,
                        "error_code": "RESTAURANT_CLOSE",
                        "message": str(restaurant.get("closingMessage") or "Quán tạm nghỉ."),
                    },
                    ensure_ascii=False,
                )
            )

        if not addresses:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": False,
                        "error_code": "ADDRESS_REQUIRED",
                        "message": "Bạn chưa có địa chỉ giao hàng nào. Vui lòng thêm địa chỉ trong Sổ địa chỉ trước khi đặt đơn.",
                    },
                    ensure_ascii=False,
                )
            )

        requested_address_id = str(arguments.get("address_id") or "").strip()
        selected_address: UserAddress | None = None
        if requested_address_id:
            selected_address = next((a for a in addresses if a.id == requested_address_id), None)
            if selected_address is None:
                return ToolExecutionOutput(
                    tool_result_json=json.dumps(
                        {
                            "ok": False,
                            "error_code": "ADDRESS_NOT_FOUND",
                            "message": "Địa chỉ giao hàng không thuộc tài khoản của bạn.",
                        },
                        ensure_ascii=False,
                    )
                )
        else:
            selected_address = next((a for a in addresses if a.is_default), addresses[0])

        shipping_service_raw = str(arguments.get("shipping_service") or "Standard").strip()
        shipping_service = "Express" if shipping_service_raw.lower() == "express" else "Standard"

        payment_raw = str(arguments.get("payment_method") or "Cash").strip().lower()
        if payment_raw in {"vnpay", "vn_pay", "online"}:
            payment_method = "VnPay"
        elif payment_raw in {"wallet", "vi", "ví", "vi noi bo", "ví nội bộ"}:
            payment_method = "Wallet"
        else:
            payment_method = "Cash"

        draft_items: list[OrderDraftItem] = []
        subtotal = 0.0
        for pid in ordered_ids:
            p = products_by_id[pid]
            qty = merged_qty[pid]
            unit_price = float(p.get("price") or 0.0)
            line_total = round(unit_price * qty, 2)
            subtotal += line_total

            images = p.get("images") or []
            main_image = None
            if isinstance(images, list) and images:
                first_img = images[0]
                if isinstance(first_img, dict):
                    main_image = first_img.get("imageUrl")

            draft_items.append(
                OrderDraftItem(
                    product_id=pid,
                    product_name=str(p.get("name") or ""),
                    product_image=main_image,
                    quantity=qty,
                    unit_price=unit_price,
                    line_total=line_total,
                )
            )

        shipping_data = await self._backend.calculate_shipping_fee(
            auth_header=auth_header,
            address_id=selected_address.id,
            restaurant_id=restaurant_id,
            subtotal=subtotal,
            service_type=shipping_service,
        )
        shipping_fee = float(shipping_data.get("shippingFee") or 0.0)
        distance_km = float(shipping_data.get("distance") or 0.0)
        estimated_minutes = int(shipping_data.get("estimatedMinutes") or 20)

        available_vouchers = await self._backend.get_available_vouchers(
            auth_header=auth_header,
            restaurant_id=restaurant_id,
            subtotal=subtotal,
            shipping_fee=shipping_fee,
        )

        warnings: list[str] = []
        requested_voucher = str(arguments.get("voucher_code") or "").strip()
        auto_best_voucher = bool(arguments.get("auto_best_voucher", True))

        chosen_code: str | None = None
        if requested_voucher:
            chosen_code = requested_voucher
        elif auto_best_voucher:
            eligible = sorted(
                [v for v in available_vouchers if v.is_eligible and v.estimated_total_discount > 0],
                key=lambda v: -v.estimated_total_discount,
            )
            if eligible:
                chosen_code = eligible[0].code

        applied_voucher_code: str | None = None
        applied_voucher_title: str | None = None
        food_discount = 0.0
        shipping_discount = 0.0
        total_discount = 0.0
        total_amount = round(subtotal + shipping_fee, 2)

        if chosen_code:
            try:
                preview = await self._backend.preview_voucher(
                    auth_header=auth_header,
                    code=chosen_code,
                    restaurant_id=restaurant_id,
                    subtotal=subtotal,
                    shipping_fee=shipping_fee,
                )
                applied_voucher_code = str(preview.get("code") or chosen_code)
                applied_voucher_title = str(preview.get("title") or "") or None
                food_discount = float(preview.get("foodDiscountAmount") or 0.0)
                shipping_discount = float(preview.get("shippingDiscountAmount") or 0.0)
                total_discount = float(preview.get("totalDiscountAmount") or (food_discount + shipping_discount))
                total_amount = float(
                    preview.get("finalTotalAmount")
                    if preview.get("finalTotalAmount") is not None
                    else max(0.0, (subtotal - food_discount) + (shipping_fee - shipping_discount))
                )
            except BackendApiError as exc:
                warnings.append(f"Không áp dụng được mã '{chosen_code}': {exc.message}")

        if payment_method == "Wallet" and wallet_balance is not None and wallet_balance < total_amount:
            warnings.append(
                f"Số dư ví hiện tại ({wallet_balance:,.0f}đ) chưa đủ để thanh toán đơn này ({total_amount:,.0f}đ). "
                "Bạn có thể đổi sang COD hoặc VNPay trên thẻ đơn hàng."
            )

        draft = OrderDraft(
            restaurant_id=restaurant_id,
            restaurant_name=str(restaurant.get("name") or restaurant_groups[restaurant_id]["restaurant_name"]),
            restaurant_address=str(restaurant.get("address") or ""),
            items=draft_items,
            address=selected_address,
            shipping_service=shipping_service,
            payment_method=payment_method,
            wallet_balance=round(wallet_balance, 2) if wallet_balance is not None else None,
            voucher_code=applied_voucher_code,
            voucher_title=applied_voucher_title,
            note=str(arguments.get("note") or "").strip(),
            subtotal=round(subtotal, 2),
            shipping_fee=round(shipping_fee, 2),
            distance_km=round(distance_km, 2),
            estimated_minutes=estimated_minutes,
            food_discount_amount=round(food_discount, 2),
            shipping_discount_amount=round(shipping_discount, 2),
            total_discount_amount=round(total_discount, 2),
            total_amount=round(total_amount, 2),
            available_vouchers=available_vouchers,
        )

        payload = {
            "ok": True,
            "order_draft": draft.model_dump(),
            "warnings": warnings,
        }
        return ToolExecutionOutput(
            tool_result_json=json.dumps(payload, ensure_ascii=False),
            order_draft=draft,
            warnings=warnings,
        )

    async def get_my_order_history_tool(
        self,
        arguments: dict[str, Any],
        auth_header: str,
    ) -> ToolExecutionOutput:
        limit = min(max(_to_int(arguments.get("limit"), default=5), 1), 10)
        history = await self._backend.get_my_order_history(auth_header, page=1, page_size=limit)
        if not history:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": True,
                        "count": 0,
                        "orders": [],
                        "favorite_dishes": [],
                        "message": "Khách hàng chưa có đơn hàng nào trước đây.",
                    },
                    ensure_ascii=False,
                )
            )

        order_ids = [str(o.get("orderId") or "") for o in history if o.get("orderId")]
        details = await asyncio.gather(
            *(self._backend.get_order_detail(auth_header, oid) for oid in order_ids)
        )

        orders_out: list[dict[str, Any]] = []
        dish_counts: dict[str, dict[str, Any]] = {}

        for summary, detail in zip(history, details):
            oid = str(summary.get("orderId") or "")
            raw_items = (detail.get("items") if isinstance(detail, dict) else None) or []
            active_items: list[dict[str, Any]] = []
            for item in raw_items:
                if not isinstance(item, dict) or bool(item.get("isRemoved", False)):
                    continue
                pid = str(item.get("productId") or "")
                pname = str(item.get("productName") or "")
                qty = int(item.get("quantity") or 0)
                unit_price = float(item.get("unitPrice") or 0.0)
                if not pid or qty <= 0:
                    continue
                active_items.append(
                    {
                        "product_id": pid,
                        "product_name": pname,
                        "quantity": qty,
                        "unit_price": unit_price,
                    }
                )
                if pid not in dish_counts:
                    dish_counts[pid] = {
                        "product_id": pid,
                        "product_name": pname,
                        "times_ordered": 0,
                        "total_quantity": 0,
                        "last_price": unit_price,
                    }
                dish_counts[pid]["times_ordered"] += 1
                dish_counts[pid]["total_quantity"] += qty

            status_val = detail.get("currentStatus") if isinstance(detail, dict) else summary.get("currentStatus")
            orders_out.append(
                {
                    "order_id": oid,
                    "order_code": str(summary.get("orderCode") or ""),
                    "created_at": str(summary.get("createdAt") or ""),
                    "status": _format_order_status(status_val),
                    "total_amount": float(summary.get("totalAmount") or 0.0),
                    "voucher_code": detail.get("voucherCode") if isinstance(detail, dict) else None,
                    "items": active_items,
                }
            )

        favorites = sorted(
            dish_counts.values(),
            key=lambda d: (-int(d["times_ordered"]), -int(d["total_quantity"])),
        )[:6]

        payload = {
            "ok": True,
            "count": len(orders_out),
            "orders": orders_out,
            "favorite_dishes": favorites,
        }
        return ToolExecutionOutput(tool_result_json=json.dumps(payload, ensure_ascii=False))

    async def get_my_active_orders_tool(self, auth_header: str) -> ToolExecutionOutput:
        history = await self._backend.get_my_order_history(auth_header, page=1, page_size=15)
        active_summaries = [
            o for o in history if not _is_terminal_order_status(o.get("currentStatus"))
        ][:5]

        if not active_summaries:
            return ToolExecutionOutput(
                tool_result_json=json.dumps(
                    {
                        "ok": True,
                        "count": 0,
                        "active_orders": [],
                        "message": "Hiện tại bạn không có đơn hàng nào đang xử lý hoặc đang giao.",
                    },
                    ensure_ascii=False,
                )
            )

        order_ids = [str(o.get("orderId") or "") for o in active_summaries if o.get("orderId")]
        details_and_tracking = await asyncio.gather(
            *(
                asyncio.gather(
                    self._backend.get_order_detail(auth_header, oid),
                    self._backend.get_order_tracking(auth_header, oid),
                )
                for oid in order_ids
            )
        )

        active_out: list[dict[str, Any]] = []
        for summary, (detail, tracking) in zip(active_summaries, details_and_tracking):
            oid = str(summary.get("orderId") or "")
            status_raw = (
                tracking.get("status")
                if isinstance(tracking, dict) and tracking.get("status") is not None
                else (detail.get("currentStatus") if isinstance(detail, dict) else summary.get("currentStatus"))
            )
            items = [
                {
                    "product_name": str(i.get("productName") or ""),
                    "quantity": int(i.get("quantity") or 0),
                }
                for i in ((detail.get("items") if isinstance(detail, dict) else None) or [])
                if isinstance(i, dict) and not bool(i.get("isRemoved", False))
            ]

            shipper_distance_km: float | None = None
            shipper_info: dict[str, Any] | None = None
            if isinstance(tracking, dict) and tracking.get("shipperName"):
                s_lat = _to_float(tracking.get("shipperLatitude"))
                s_lon = _to_float(tracking.get("shipperLongitude"))
                c_lat = _to_float(tracking.get("shippingLatitude"))
                c_lon = _to_float(tracking.get("shippingLongitude"))
                if s_lat is not None and s_lon is not None and c_lat is not None and c_lon is not None:
                    shipper_distance_km = haversine_km(s_lat, s_lon, c_lat, c_lon)
                shipper_info = {
                    "name": tracking.get("shipperName"),
                    "phone": tracking.get("shipperPhone"),
                    "vehicle_type": tracking.get("shipperVehicleType"),
                    "vehicle_plate": tracking.get("shipperVehiclePlate"),
                    "distance_to_customer_km": shipper_distance_km,
                }

            active_out.append(
                {
                    "order_id": oid,
                    "order_code": str(summary.get("orderCode") or ""),
                    "status": _format_order_status(status_raw),
                    "restaurant_name": tracking.get("restaurantName") if isinstance(tracking, dict) else None,
                    "shipping_address": detail.get("shippingAddress") if isinstance(detail, dict) else None,
                    "estimated_delivery_time": (
                        tracking.get("estimatedDeliveryTime")
                        if isinstance(tracking, dict)
                        else summary.get("estimatedDeliveryTime")
                    ),
                    "total_amount": float(summary.get("totalAmount") or 0.0),
                    "items": items,
                    "shipper": shipper_info,
                }
            )

        payload = {
            "ok": True,
            "count": len(active_out),
            "active_orders": active_out,
        }
        return ToolExecutionOutput(tool_result_json=json.dumps(payload, ensure_ascii=False))

    async def _try_get_default_address(self, auth_header: str | None) -> UserAddress | None:
        if not auth_header:
            return None
        try:
            addresses = await self._backend.get_my_addresses(auth_header)
        except BackendApiError:
            return None
        if not addresses:
            return None
        return next((a for a in addresses if a.is_default), addresses[0])


async def _empty_scores() -> dict[str, float]:
    return {}


def _token_matches(
    tok: str,
    norm_name: str,
    norm_cat: str,
    norm_desc: str,
    product_tokens: list[str],
) -> bool:
    if tok in norm_name or tok in norm_cat or tok in norm_desc:
        return True
    if len(tok) < 4:
        return False
    return any(
        len(pt) >= 4
        and abs(len(pt) - len(tok)) <= 1
        and pt[0] == tok[0]
        and difflib.SequenceMatcher(None, tok, pt).ratio() >= 0.75
        for pt in product_tokens
    )


def _is_terminal_order_status(status: Any) -> bool:
    if isinstance(status, int):
        return status in (7, 8)
    s = str(status or "").strip().lower()
    return s in {"7", "8", "completed", "cancelled", "canceled"}


def _format_order_status(status: Any) -> str:
    mapping = {
        "1": "Chờ nhà hàng xác nhận",
        "pending": "Chờ nhà hàng xác nhận",
        "2": "Quán báo hết món - chờ khách xác nhận",
        "waitingcustomerdecision": "Quán báo hết món - chờ khách xác nhận",
        "3": "Đã xác nhận - đang tìm tài xế",
        "confirmed": "Đã xác nhận - đang tìm tài xế",
        "4": "Nhà hàng đang chuẩn bị món",
        "preparing": "Nhà hàng đang chuẩn bị món",
        "5": "Món đã sẵn sàng - chờ tài xế lấy",
        "readyforpickup": "Món đã sẵn sàng - chờ tài xế lấy",
        "6": "Tài xế đang giao hàng",
        "shipping": "Tài xế đang giao hàng",
        "7": "Đã hoàn tất",
        "completed": "Đã hoàn tất",
        "8": "Đã hủy",
        "cancelled": "Đã hủy",
    }
    key = str(status or "").strip().lower()
    return mapping.get(key, str(status or "Không rõ"))


def _to_float(value: Any) -> float | None:
    if value is None or value == "":
        return None
    try:
        return float(value)
    except (TypeError, ValueError):
        return None


def _to_int(value: Any, default: int = 0) -> int:
    if value is None or value == "":
        return default
    try:
        return int(value)
    except (TypeError, ValueError):
        return default
