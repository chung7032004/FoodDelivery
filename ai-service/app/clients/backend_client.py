from __future__ import annotations

from typing import Any

import httpx

from app.models.ordering import UserAddress, VoucherOption


class BackendApiError(Exception):
    def __init__(self, error_code: str, message: str, status_code: int = 400) -> None:
        super().__init__(message)
        self.error_code = error_code
        self.message = message
        self.status_code = status_code


class BackendClient:
    """Async HTTP client calling EatRush ASP.NET Core 8 Backend APIs."""

    def __init__(self, http_client: httpx.AsyncClient, base_url: str, timeout: float = 20.0) -> None:
        self._http_client = http_client
        self._base_url = base_url.rstrip("/")
        self._timeout = timeout

    async def get_me(self, auth_header: str) -> dict[str, Any]:
        payload = await self._get_json("/accounts/me", auth_header=auth_header)
        data = self._unwrap_result_data(payload)
        if not isinstance(data, dict) or not data.get("id"):
            raise BackendApiError("UNAUTHORIZED", "Phiên đăng nhập không hợp lệ.", 401)
        return data

    async def search_products(
        self,
        query: str | None = None,
        page: int = 1,
        page_size: int = 50,
        restaurant_id: str | None = None,
        category_id: str | None = None,
    ) -> list[dict[str, Any]]:
        params: dict[str, Any] = {"page": page, "pageSize": min(max(page_size, 1), 100)}
        if query and query.strip():
            params["q"] = query.strip()
        if restaurant_id:
            params["restaurantId"] = restaurant_id
        if category_id:
            params["categoryId"] = category_id

        payload = await self._get_json("/products", params=params)
        data = self._unwrap_result_data(payload)
        if isinstance(data, dict) and isinstance(data.get("data"), list):
            return data["data"]
        if isinstance(data, list):
            return data
        return []

    async def list_all_products(
        self,
        page_size: int = 100,
        max_pages: int = 100,
        restaurant_id: str | None = None,
    ) -> list[dict[str, Any]]:
        """Fetches the entire product catalog across all pages for full embedding sync & orphan cleanup."""
        clamped_size = min(max(page_size, 1), 100)
        all_products: list[dict[str, Any]] = []
        seen_ids: set[str] = set()

        for page in range(1, max(1, max_pages) + 1):
            params: dict[str, Any] = {"page": page, "pageSize": clamped_size}
            if restaurant_id:
                params["restaurantId"] = restaurant_id

            payload = await self._get_json("/products", params=params)
            data = self._unwrap_result_data(payload)

            items: list[dict[str, Any]] = []
            total_pages: int | None = None
            if isinstance(data, dict) and isinstance(data.get("data"), list):
                items = data["data"]
                meta = data.get("meta")
                if isinstance(meta, dict) and meta.get("totalPages") is not None:
                    try:
                        total_pages = int(meta["totalPages"])
                    except (TypeError, ValueError):
                        total_pages = None
            elif isinstance(data, list):
                items = data

            if not items:
                break

            added_in_page = 0
            for item in items:
                if not isinstance(item, dict):
                    continue
                pid = str(item.get("id") or "").strip()
                if not pid or pid in seen_ids:
                    continue
                seen_ids.add(pid)
                all_products.append(item)
                added_in_page += 1

            if total_pages is not None:
                if page >= total_pages:
                    break
            elif len(items) < clamped_size or added_in_page == 0:
                break

        return all_products

    async def get_product_by_id(self, product_id: str) -> dict[str, Any] | None:
        try:
            payload = await self._get_json(f"/products/{product_id}")
        except BackendApiError as exc:
            if exc.status_code == 404:
                return None
            raise
        data = self._unwrap_result_data(payload)
        return data if isinstance(data, dict) else None

    async def get_public_restaurant(self, restaurant_id: str) -> dict[str, Any] | None:
        try:
            payload = await self._get_json(f"/restaurant/public/{restaurant_id}")
        except BackendApiError as exc:
            if exc.status_code == 404:
                return None
            raise
        data = self._unwrap_result_data(payload)
        return data if isinstance(data, dict) else None

    async def get_wallet_balance(self, auth_header: str) -> float | None:
        try:
            payload = await self._get_json("/wallet", auth_header=auth_header)
        except BackendApiError:
            return None
        data = self._unwrap_result_data(payload)
        if isinstance(data, dict) and data.get("balance") is not None:
            return float(data["balance"])
        return None

    async def get_my_order_history(
        self,
        auth_header: str,
        page: int = 1,
        page_size: int = 10,
    ) -> list[dict[str, Any]]:
        payload = await self._get_json(
            "/orders/history",
            params={"page": max(1, page), "pageSize": min(max(page_size, 1), 20)},
            auth_header=auth_header,
        )
        data = self._unwrap_result_data(payload)
        if isinstance(data, dict) and isinstance(data.get("data"), list):
            return data["data"]
        if isinstance(data, list):
            return data
        return []

    async def get_order_detail(self, auth_header: str, order_id: str) -> dict[str, Any] | None:
        try:
            payload = await self._get_json(f"/orders/{order_id}", auth_header=auth_header)
        except BackendApiError as exc:
            if exc.status_code in (403, 404):
                return None
            raise
        data = self._unwrap_result_data(payload)
        return data if isinstance(data, dict) else None

    async def get_order_tracking(self, auth_header: str, order_id: str) -> dict[str, Any] | None:
        try:
            payload = await self._get_json(f"/orders/{order_id}/tracking", auth_header=auth_header)
        except BackendApiError:
            return None
        data = self._unwrap_result_data(payload)
        return data if isinstance(data, dict) else None

    async def get_my_addresses(self, auth_header: str) -> list[UserAddress]:
        payload = await self._get_json("/address", auth_header=auth_header)
        data = self._unwrap_result_data(payload)
        if not isinstance(data, list):
            return []
        return [
            UserAddress(
                id=str(item.get("id", "")),
                label=str(item.get("label") or ""),
                full_address=str(item.get("fullAddress") or ""),
                receiver_name=str(item.get("receiverName") or ""),
                phone_number=str(item.get("phoneNumber") or ""),
                latitude=float(item.get("latitude") or 0.0),
                longitude=float(item.get("longitude") or 0.0),
                is_default=bool(item.get("isDefault", False)),
            )
            for item in data
            if isinstance(item, dict) and item.get("id")
        ]

    async def calculate_shipping_fee(
        self,
        auth_header: str,
        address_id: str,
        restaurant_id: str,
        subtotal: float,
        service_type: str = "Standard",
    ) -> dict[str, Any]:
        payload = await self._get_json(
            "/orders/shipping-fee",
            params={
                "addressId": address_id,
                "restaurantId": restaurant_id,
                "subtotal": subtotal,
                "serviceType": service_type,
            },
            auth_header=auth_header,
        )
        data = self._unwrap_result_data(payload)
        if not isinstance(data, dict):
            raise BackendApiError("SHIPPING_FEE_ERROR", "Không lấy được phí giao hàng.", 502)
        return data

    async def get_public_vouchers(self, restaurant_id: str | None = None) -> list[dict[str, Any]]:
        params: dict[str, Any] = {}
        if restaurant_id:
            params["restaurantId"] = restaurant_id
        try:
            payload = await self._get_json("/vouchers/public", params=params)
        except BackendApiError:
            return []
        data = self._unwrap_result_data(payload)
        return data if isinstance(data, list) else []

    async def get_available_vouchers(
        self,
        auth_header: str,
        restaurant_id: str,
        subtotal: float,
        shipping_fee: float = 0.0,
    ) -> list[VoucherOption]:
        payload = await self._get_json(
            "/vouchers/available",
            params={
                "restaurantId": restaurant_id,
                "subtotal": subtotal,
                "shippingFee": shipping_fee,
            },
            auth_header=auth_header,
        )
        data = self._unwrap_result_data(payload)
        if not isinstance(data, list):
            return []
        return [
            VoucherOption(
                code=str(item.get("code") or ""),
                title=str(item.get("title") or ""),
                scope=item.get("scope"),
                discount_type=item.get("discountType"),
                is_eligible=bool(item.get("isEligible", False)),
                ineligible_reason=item.get("ineligibleReason"),
                estimated_food_discount=float(item.get("estimatedFoodDiscount") or 0.0),
                estimated_shipping_discount=float(item.get("estimatedShippingDiscount") or 0.0),
                estimated_total_discount=float(item.get("estimatedTotalDiscount") or 0.0),
                min_order_amount=float(item.get("minOrderAmount") or 0.0),
            )
            for item in data
            if isinstance(item, dict) and item.get("code")
        ]

    async def preview_voucher(
        self,
        auth_header: str,
        code: str,
        restaurant_id: str,
        subtotal: float,
        shipping_fee: float,
    ) -> dict[str, Any]:
        payload = await self._post_json(
            "/vouchers/preview",
            body={
                "code": code,
                "restaurantId": restaurant_id,
                "subtotal": subtotal,
                "shippingFee": shipping_fee,
            },
            auth_header=auth_header,
        )
        data = self._unwrap_result_data(payload)
        if not isinstance(data, dict):
            raise BackendApiError("VOUCHER_INVALID", "Không thể áp dụng mã khuyến mãi.", 400)
        return data

    async def _get_json(
        self,
        path: str,
        params: dict[str, Any] | None = None,
        auth_header: str | None = None,
    ) -> Any:
        headers: dict[str, str] = {}
        if auth_header:
            headers["Authorization"] = auth_header

        try:
            response = await self._http_client.get(
                f"{self._base_url}{path}",
                params=params,
                headers=headers,
                timeout=self._timeout,
            )
        except httpx.TimeoutException as exc:
            raise BackendApiError(
                "BACKEND_TIMEOUT",
                "Kết nối đến máy chủ EatRush quá thời gian chờ.",
                504,
            ) from exc
        except httpx.HTTPError as exc:
            raise BackendApiError(
                "BACKEND_UNAVAILABLE",
                f"Không thể kết nối đến máy chủ EatRush: {exc}",
                503,
            ) from exc

        return self._handle_response(response)

    async def _post_json(
        self,
        path: str,
        body: dict[str, Any],
        auth_header: str | None = None,
    ) -> Any:
        headers: dict[str, str] = {}
        if auth_header:
            headers["Authorization"] = auth_header

        try:
            response = await self._http_client.post(
                f"{self._base_url}{path}",
                json=body,
                headers=headers,
                timeout=self._timeout,
            )
        except httpx.TimeoutException as exc:
            raise BackendApiError(
                "BACKEND_TIMEOUT",
                "Kết nối đến máy chủ EatRush quá thời gian chờ.",
                504,
            ) from exc
        except httpx.HTTPError as exc:
            raise BackendApiError(
                "BACKEND_UNAVAILABLE",
                f"Không thể kết nối đến máy chủ EatRush: {exc}",
                503,
            ) from exc

        return self._handle_response(response)

    @staticmethod
    def _handle_response(response: httpx.Response) -> Any:
        try:
            payload = response.json()
        except ValueError:
            payload = None

        if response.status_code >= 400:
            if isinstance(payload, dict):
                error_code = str(payload.get("errorCode") or payload.get("ErrorCode") or f"HTTP_{response.status_code}")
                message = str(payload.get("message") or payload.get("Message") or response.reason_phrase or "Backend error")
                raise BackendApiError(error_code, message, response.status_code)
            raise BackendApiError(
                f"HTTP_{response.status_code}",
                response.text[:250] or "Backend request failed.",
                response.status_code,
            )

        if isinstance(payload, dict) and payload.get("isSuccess") is False:
            error_code = str(payload.get("errorCode") or "BACKEND_ERROR")
            message = str(payload.get("message") or "Yêu cầu đến hệ thống thất bại.")
            status_code = int(payload.get("statusCode") or 400)
            raise BackendApiError(error_code, message, status_code)

        return payload

    @staticmethod
    def _unwrap_result_data(payload: Any) -> Any:
        if isinstance(payload, dict) and "isSuccess" in payload and "data" in payload:
            return payload["data"]
        return payload
