from __future__ import annotations

import json
import httpx
import pytest
from fastapi.testclient import TestClient

from app.clients.backend_client import BackendClient
from app.main import create_app
from app.services.order_tools import AiOrderToolsService


def _build_mock_backend_transport() -> httpx.MockTransport:
    rest_1 = "11111111-1111-1111-1111-111111111111"
    rest_2 = "22222222-2222-2222-2222-222222222222"
    rest_closed = "33333333-3333-3333-3333-333333333333"

    prod_near_good = "aaaa1111-1111-1111-1111-111111111111"
    prod_drink = "aaaa2222-2222-2222-2222-222222222222"
    prod_far_low = "bbbb1111-1111-1111-1111-111111111111"
    prod_unavailable = "cccc1111-1111-1111-1111-111111111111"
    prod_closed_rest = "dddd1111-1111-1111-1111-111111111111"

    addr_default = "99991111-1111-1111-1111-111111111111"

    all_products = [
        {
            "id": prod_near_good,
            "name": "Cơm sườn bì chả",
            "description": "Sườn nướng mật ong thơm mềm",
            "price": 50000,
            "mainImageUrl": "https://cdn.test/com-suon.jpg",
            "isAvailable": True,
            "isFeatured": True,
            "categoryId": "cat-1",
            "categoryName": "Cơm tấm",
            "restaurantId": rest_1,
            "restaurantName": "Cơm Tấm Sài Gòn",
            "averageRating": 4.9,
            "reviewCount": 35,
        },
        {
            "id": prod_drink,
            "name": "Trà đào cam sả",
            "description": "Mát lạnh giải khát",
            "price": 25000,
            "mainImageUrl": "https://cdn.test/tra-dao.jpg",
            "isAvailable": True,
            "isFeatured": False,
            "categoryId": "cat-2",
            "categoryName": "Đồ uống",
            "restaurantId": rest_1,
            "restaurantName": "Cơm Tấm Sài Gòn",
            "averageRating": 4.7,
            "reviewCount": 12,
        },
        {
            "id": prod_far_low,
            "name": "Cơm sườn nướng xa",
            "description": "Cơm sườn truyền thống",
            "price": 52000,
            "mainImageUrl": "https://cdn.test/com-suon-xa.jpg",
            "isAvailable": True,
            "isFeatured": False,
            "categoryId": "cat-1",
            "categoryName": "Cơm tấm",
            "restaurantId": rest_2,
            "restaurantName": "Quán Xa Tít",
            "averageRating": 3.5,
            "reviewCount": 2,
        },
        {
            "id": prod_unavailable,
            "name": "Cơm sườn hết hàng",
            "description": "Đang tạm hết",
            "price": 45000,
            "isAvailable": False,
            "categoryId": "cat-1",
            "categoryName": "Cơm tấm",
            "restaurantId": rest_1,
            "restaurantName": "Cơm Tấm Sài Gòn",
            "averageRating": 4.8,
            "reviewCount": 10,
        },
        {
            "id": prod_closed_rest,
            "name": "Cơm sườn quán đóng cửa",
            "description": "Quán đang nghỉ",
            "price": 48000,
            "isAvailable": True,
            "categoryId": "cat-1",
            "categoryName": "Cơm tấm",
            "restaurantId": rest_closed,
            "restaurantName": "Quán Đóng Cửa",
            "averageRating": 4.9,
            "reviewCount": 50,
        },
    ]

    product_details = {
        p["id"]: {
            **p,
            "images": [{"imageUrl": p["mainImageUrl"], "isMain": True, "displayOrder": 1}]
            if p.get("mainImageUrl")
            else [],
        }
        for p in all_products
    }

    restaurants = {
        rest_1: {
            "id": rest_1,
            "name": "Cơm Tấm Sài Gòn",
            "address": "10 Hai Bà Trưng, Q1",
            "isOpen": True,
            "latitude": 10.7780,
            "longitude": 106.7015,
            "averageRating": 4.8,
            "reviewCount": 100,
        },
        rest_2: {
            "id": rest_2,
            "name": "Quán Xa Tít",
            "address": "999 Thủ Đức",
            "isOpen": True,
            "latitude": 10.8500,
            "longitude": 106.7700,
            "averageRating": 3.5,
            "reviewCount": 5,
        },
        rest_closed: {
            "id": rest_closed,
            "name": "Quán Đóng Cửa",
            "address": "30 Đồng Khởi",
            "isOpen": False,
            "closingMessage": "Quán nghỉ trưa tới 14h",
            "latitude": 10.7775,
            "longitude": 106.7010,
            "averageRating": 4.9,
            "reviewCount": 50,
        },
    }

    def handler(request: httpx.Request) -> httpx.Response:
        path = request.url.path
        auth = request.headers.get("authorization")

        if path == "/api/products":
            q = request.url.params.get("q")
            # Simulate Postgres case/diacritic sensitive LIKE returning empty for unaccented query
            items = [p for p in all_products if q in p["name"]] if q else all_products
            return httpx.Response(200, json={"isSuccess": True, "data": {"data": items, "meta": {"totalCount": len(items)}}})

        if path.startswith("/api/products/"):
            pid = path.split("/")[-1]
            detail = product_details.get(pid)
            if detail is None:
                return httpx.Response(404, json={"isSuccess": False, "errorCode": "PRODUCT_NOT_FOUND", "message": "Not found"})
            return httpx.Response(200, json={"isSuccess": True, "data": detail})

        if path.startswith("/api/restaurant/public/"):
            rid = path.split("/")[-1]
            rest = restaurants.get(rid)
            if rest is None:
                return httpx.Response(404, json={"isSuccess": False, "errorCode": "RESTAURANT_NOT_FOUND", "message": "Not found"})
            return httpx.Response(200, json={"isSuccess": True, "data": rest})

        if path == "/api/wallet":
            if auth == "Bearer low-wallet-token":
                return httpx.Response(200, json={"isSuccess": True, "data": {"balance": 30000}})
            return httpx.Response(200, json={"isSuccess": True, "data": {"balance": 200000}})

        if path == "/api/orders/history":
            return httpx.Response(
                200,
                json={
                    "isSuccess": True,
                    "data": {
                        "data": [
                            {
                                "orderId": "ord-active-1",
                                "orderCode": "FD2026ACTIVE",
                                "createdAt": "2026-12-24T07:30:00Z",
                                "subtotal": 100000,
                                "totalAmount": 115000,
                                "shippingFee": 15000,
                                "estimatedDeliveryTime": "2026-12-24T08:00:00Z",
                                "currentStatus": 6,
                            },
                            {
                                "orderId": "ord-done-1",
                                "orderCode": "FD2026DONE",
                                "createdAt": "2026-12-23T05:00:00Z",
                                "subtotal": 75000,
                                "totalAmount": 90000,
                                "shippingFee": 15000,
                                "estimatedDeliveryTime": "2026-12-23T05:30:00Z",
                                "currentStatus": 7,
                            },
                        ],
                        "meta": {"totalCount": 2},
                    },
                },
            )

        if path == "/api/orders/ord-active-1":
            return httpx.Response(
                200,
                json={
                    "isSuccess": True,
                    "data": {
                        "orderId": "ord-active-1",
                        "orderCode": "FD2026ACTIVE",
                        "shippingAddress": "123 Lê Lợi, Q1",
                        "currentStatus": 6,
                        "totalAmount": 115000,
                        "items": [
                            {
                                "productId": prod_near_good,
                                "productName": "Cơm sườn bì chả",
                                "quantity": 2,
                                "unitPrice": 50000,
                                "isRemoved": False,
                            }
                        ],
                    },
                },
            )

        if path == "/api/orders/ord-active-1/tracking":
            return httpx.Response(
                200,
                json={
                    "isSuccess": True,
                    "data": {
                        "orderId": "ord-active-1",
                        "orderCode": "FD2026ACTIVE",
                        "status": 6,
                        "restaurantName": "Cơm Tấm Sài Gòn",
                        "estimatedDeliveryTime": "2026-12-24T08:00:00Z",
                        "shippingLatitude": 10.7769,
                        "shippingLongitude": 106.7009,
                        "shipperName": "Nguyễn Tài Xế",
                        "shipperPhone": "0909999999",
                        "shipperVehicleType": "Xe máy",
                        "shipperVehiclePlate": "59X1-123.45",
                        "shipperLatitude": 10.7790,
                        "shipperLongitude": 106.7015,
                    },
                },
            )

        if path == "/api/orders/ord-done-1":
            return httpx.Response(
                200,
                json={
                    "isSuccess": True,
                    "data": {
                        "orderId": "ord-done-1",
                        "orderCode": "FD2026DONE",
                        "shippingAddress": "123 Lê Lợi, Q1",
                        "currentStatus": 7,
                        "totalAmount": 90000,
                        "voucherCode": "BEST20K",
                        "items": [
                            {
                                "productId": prod_near_good,
                                "productName": "Cơm sườn bì chả",
                                "quantity": 1,
                                "unitPrice": 50000,
                                "isRemoved": False,
                            },
                            {
                                "productId": prod_drink,
                                "productName": "Trà đào cam sả",
                                "quantity": 1,
                                "unitPrice": 25000,
                                "isRemoved": False,
                            },
                        ],
                    },
                },
            )

        if path == "/api/address":
            if auth == "Bearer empty-address-token":
                return httpx.Response(200, json={"isSuccess": True, "data": []})
            return httpx.Response(
                200,
                json={
                    "isSuccess": True,
                    "data": [
                        {
                            "id": addr_default,
                            "label": "Nhà riêng",
                            "fullAddress": "123 Lê Lợi, Q1",
                            "receiverName": "Nguyễn Văn A",
                            "phoneNumber": "0901234567",
                            "latitude": 10.7769,
                            "longitude": 106.7009,
                            "isDefault": True,
                        }
                    ],
                },
            )

        if path == "/api/orders/shipping-fee":
            service_type = request.url.params.get("serviceType", "Standard")
            fee = 25000 if service_type == "Express" else 15000
            return httpx.Response(
                200,
                json={"isSuccess": True, "data": {"shippingFee": fee, "distance": 1.4, "estimatedMinutes": 18}},
            )

        if path == "/api/vouchers/public":
            return httpx.Response(
                200,
                json={"isSuccess": True, "data": [{"code": "REST15K", "restaurantId": rest_1, "isActive": True}]},
            )

        if path == "/api/vouchers/available":
            return httpx.Response(
                200,
                json={
                    "isSuccess": True,
                    "data": [
                        {
                            "code": "SMALL5K",
                            "title": "Giảm 5k",
                            "isEligible": True,
                            "estimatedFoodDiscount": 5000,
                            "estimatedShippingDiscount": 0,
                            "estimatedTotalDiscount": 5000,
                            "minOrderAmount": 50000,
                        },
                        {
                            "code": "BEST20K",
                            "title": "Giảm 20k đơn từ 100k",
                            "isEligible": True,
                            "estimatedFoodDiscount": 20000,
                            "estimatedShippingDiscount": 0,
                            "estimatedTotalDiscount": 20000,
                            "minOrderAmount": 100000,
                        },
                    ],
                },
            )

        if path == "/api/vouchers/preview":
            body = json.loads(request.content.decode("utf-8"))
            subtotal = float(body["subtotal"])
            shipping = float(body["shippingFee"])
            code = body["code"]
            if code == "BEST20K":
                return httpx.Response(
                    200,
                    json={
                        "isSuccess": True,
                        "data": {
                            "voucherId": "v-20k",
                            "code": "BEST20K",
                            "title": "Giảm 20k đơn từ 100k",
                            "foodDiscountAmount": 20000,
                            "shippingDiscountAmount": 0,
                            "totalDiscountAmount": 20000,
                            "finalTotalAmount": subtotal + shipping - 20000,
                        },
                    },
                )
            return httpx.Response(
                400,
                json={"isSuccess": False, "errorCode": "VOUCHER_INVALID", "message": "Mã không hợp lệ"},
            )

        return httpx.Response(404, json={"isSuccess": False, "errorCode": "NOT_FOUND", "message": path})

    return httpx.MockTransport(handler)


@pytest.mark.asyncio
async def test_search_products_handles_unaccented_vietnamese_and_smart_ranking():
    async with httpx.AsyncClient(transport=_build_mock_backend_transport()) as client:
        tools = AiOrderToolsService(BackendClient(client, "http://backend.test/api"))
        output = await tools.search_products_tool(
            {"keyword": "com suon", "max_price": 60000, "only_open": True},
            auth_header="Bearer valid-token",
        )

    # Should filter out unavailable and closed restaurant products, leaving 2 open available matches
    assert len(output.suggested_products) == 2
    top = output.suggested_products[0]
    assert top.name == "Cơm sườn bì chả"
    assert top.has_active_voucher is True
    assert top.distance_km is not None and top.distance_km < 2.0
    assert top.rank_score > output.suggested_products[1].rank_score
    assert any("Đánh giá" in r for r in top.match_reasons)


@pytest.mark.asyncio
async def test_build_order_draft_merges_duplicates_and_applies_best_voucher():
    async with httpx.AsyncClient(transport=_build_mock_backend_transport()) as client:
        tools = AiOrderToolsService(BackendClient(client, "http://backend.test/api"))
        output = await tools.build_order_draft_tool(
            {
                "items": [
                    {"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 1},
                    {"product_id": "aaaa2222-2222-2222-2222-222222222222", "quantity": 1},
                    {"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 1},
                ],
                "shipping_service": "Express",
                "payment_method": "VnPay",
                "auto_best_voucher": True,
                "note": "Ít cơm",
            },
            auth_header="Bearer valid-token",
        )

    assert output.order_draft is not None
    draft = output.order_draft
    assert len(draft.items) == 2
    assert draft.items[0].quantity == 2
    assert draft.subtotal == 125000.0
    assert draft.shipping_fee == 25000.0
    assert draft.voucher_code == "BEST20K"
    assert draft.total_discount_amount == 20000.0
    assert draft.total_amount == 130000.0
    assert draft.payment_method == "VnPay"
    assert draft.address.is_default is True


@pytest.mark.asyncio
async def test_build_order_draft_enforces_single_restaurant_availability_open_and_address():
    async with httpx.AsyncClient(transport=_build_mock_backend_transport()) as client:
        tools = AiOrderToolsService(BackendClient(client, "http://backend.test/api"))

        mixed = await tools.build_order_draft_tool(
            {
                "items": [
                    {"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 1},
                    {"product_id": "bbbb1111-1111-1111-1111-111111111111", "quantity": 1},
                ]
            },
            auth_header="Bearer valid-token",
        )
        assert mixed.order_draft is None
        assert json.loads(mixed.tool_result_json)["error_code"] == "MIXED_RESTAURANTS"

        unavailable = await tools.build_order_draft_tool(
            {"items": [{"product_id": "cccc1111-1111-1111-1111-111111111111", "quantity": 1}]},
            auth_header="Bearer valid-token",
        )
        assert unavailable.order_draft is None
        assert json.loads(unavailable.tool_result_json)["error_code"] == "PRODUCT_UNAVAILABLE"

        closed = await tools.build_order_draft_tool(
            {"items": [{"product_id": "dddd1111-1111-1111-1111-111111111111", "quantity": 1}]},
            auth_header="Bearer valid-token",
        )
        assert closed.order_draft is None
        assert json.loads(closed.tool_result_json)["error_code"] == "RESTAURANT_CLOSE"

        no_addr = await tools.build_order_draft_tool(
            {"items": [{"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 1}]},
            auth_header="Bearer empty-address-token",
        )
        assert no_addr.order_draft is None
        assert json.loads(no_addr.tool_result_json)["error_code"] == "ADDRESS_REQUIRED"


def test_draft_recalculate_endpoint_requires_auth_and_recalculates_without_llm():
    app = create_app()
    with TestClient(app) as client:
        # Swap backend client with mocked transport
        mock_http = httpx.AsyncClient(transport=_build_mock_backend_transport())
        app.state.order_tools = AiOrderToolsService(BackendClient(mock_http, "http://backend.test/api"))

        unauth = client.post(
            "/api/ai/draft/recalculate",
            json={
                "items": [{"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 2}],
                "shipping_service": "Standard",
                "payment_method": "Cash",
            },
        )
        assert unauth.status_code == 401

        ok = client.post(
            "/api/ai/draft/recalculate",
            headers={"Authorization": "Bearer valid-token"},
            json={
                "items": [{"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 2}],
                "shipping_service": "Standard",
                "payment_method": "Cash",
                "auto_best_voucher": True,
            },
        )
        assert ok.status_code == 200
        body = ok.json()
        assert body["order_draft"]["subtotal"] == 100000.0
        assert body["order_draft"]["shipping_fee"] == 15000.0
        assert body["order_draft"]["voucher_code"] == "BEST20K"
        assert body["order_draft"]["total_amount"] == 95000.0


@pytest.mark.asyncio
async def test_build_order_draft_with_wallet_reports_balance_and_warns_when_insufficient():
    async with httpx.AsyncClient(transport=_build_mock_backend_transport()) as client:
        tools = AiOrderToolsService(BackendClient(client, "http://backend.test/api"))

        enough = await tools.build_order_draft_tool(
            {
                "items": [{"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 2}],
                "payment_method": "ví nội bộ",
            },
            auth_header="Bearer valid-token",
        )
        assert enough.order_draft is not None
        assert enough.order_draft.payment_method == "Wallet"
        assert enough.order_draft.wallet_balance == 200000.0
        assert enough.warnings == []

        low = await tools.build_order_draft_tool(
            {
                "items": [{"product_id": "aaaa1111-1111-1111-1111-111111111111", "quantity": 2}],
                "payment_method": "Wallet",
            },
            auth_header="Bearer low-wallet-token",
        )
        assert low.order_draft is not None
        assert low.order_draft.payment_method == "Wallet"
        assert low.order_draft.wallet_balance == 30000.0
        assert any("Số dư ví hiện tại" in w for w in low.warnings)


@pytest.mark.asyncio
async def test_get_my_order_history_and_active_orders_tools():
    async with httpx.AsyncClient(transport=_build_mock_backend_transport()) as client:
        tools = AiOrderToolsService(BackendClient(client, "http://backend.test/api"))

        history_out = await tools.execute_tool("get_my_order_history", {"limit": 5}, "Bearer valid-token")
        history_data = json.loads(history_out.tool_result_json)
        assert history_data["ok"] is True
        assert history_data["count"] == 2
        assert history_data["favorite_dishes"][0]["product_name"] == "Cơm sườn bì chả"
        assert history_data["favorite_dishes"][0]["times_ordered"] == 2
        assert history_data["orders"][1]["items"][0]["product_id"] == "aaaa1111-1111-1111-1111-111111111111"

        active_out = await tools.execute_tool("get_my_active_orders", {}, "Bearer valid-token")
        active_data = json.loads(active_out.tool_result_json)
        assert active_data["ok"] is True
        # Completed order (status 7) must be excluded, leaving only the shipping order (status 6)
        assert active_data["count"] == 1
        active_order = active_data["active_orders"][0]
        assert active_order["order_code"] == "FD2026ACTIVE"
        assert active_order["status"] == "Tài xế đang giao hàng"
        assert active_order["shipper"]["name"] == "Nguyễn Tài Xế"
        assert active_order["shipper"]["distance_to_customer_km"] is not None
