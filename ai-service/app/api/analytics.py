from __future__ import annotations

import hmac
from typing import Any

from fastapi import APIRouter, BackgroundTasks, Header, HTTPException, Query, Request
from pydantic import BaseModel, Field

from app.clients.backend_client import BackendClient
from app.core.config import Settings
from app.db.analytics import AiAnalyticsRepository, AiMetricsSummaryDto
from app.db.vector_store import SemanticSearchService
from app.services.auth_service import BackendAuthService
from app.services.embedding_sync import EmbeddingSyncCoordinator

router = APIRouter(prefix="/api/ai", tags=["AI Analytics & Search"])


class OrderConfirmedEventRequest(BaseModel):
    session_id: str | None = None
    order_id: str = Field(min_length=1)
    total_amount: float = Field(ge=0)


class ProductWebhookUpsertRequest(BaseModel):
    id: str = Field(min_length=1)
    name: str | None = None
    description: str | None = None
    categoryName: str | None = None
    restaurantName: str | None = None
    price: float | None = None
    isAvailable: bool | None = None


class ProductWebhookBulkSyncRequest(BaseModel):
    restaurant_id: str | None = None
    imported_count: int | None = None


def _verify_webhook_secret(settings: Settings, provided_secret: str | None) -> None:
    expected = (settings.ai_webhook_secret or "").strip()
    if not expected:
        raise HTTPException(
            status_code=503,
            detail={
                "error_code": "WEBHOOK_SECRET_NOT_CONFIGURED",
                "message": "AI_WEBHOOK_SECRET chưa được cấu hình trên ai-service.",
            },
        )
    if not provided_secret or not hmac.compare_digest(provided_secret.strip(), expected):
        raise HTTPException(
            status_code=401,
            detail={
                "error_code": "INVALID_WEBHOOK_SECRET",
                "message": "Webhook secret không hợp lệ.",
            },
        )


@router.post("/events/order-confirmed")
async def record_order_confirmed(
    body: OrderConfirmedEventRequest,
    request: Request,
    authorization: str | None = Header(default=None),
) -> dict[str, object]:
    """Tracks successful Chat-to-Order conversions when a customer confirms an AI draft."""
    auth_service: BackendAuthService = request.app.state.auth_service
    analytics_repo: AiAnalyticsRepository = request.app.state.analytics_repo

    user = await auth_service.authenticate(authorization)
    await analytics_repo.record_event(
        event_type="order_confirmed",
        user_id=user.user_id,
        session_id=body.session_id,
        order_id=body.order_id,
        order_total_amount=body.total_amount,
    )
    return {"recorded": True}


@router.get("/metrics", response_model=AiMetricsSummaryDto)
async def get_ai_metrics(
    request: Request,
    authorization: str | None = Header(default=None),
) -> AiMetricsSummaryDto:
    """Returns AI usage, latency, provider distribution, and draft-to-order conversion metrics."""
    auth_service: BackendAuthService = request.app.state.auth_service
    analytics_repo: AiAnalyticsRepository = request.app.state.analytics_repo

    user = await auth_service.authenticate(authorization)
    if not any(r.lower() == "admin" for r in user.roles):
        raise HTTPException(
            status_code=403,
            detail={"error_code": "FORBIDDEN", "message": "Chỉ quản trị viên mới có quyền xem thống kê AI."},
        )
    return await analytics_repo.get_summary()


@router.post("/embeddings/sync")
async def sync_product_embeddings(
    request: Request,
    max_items: int = Query(default=500, ge=1, le=2000),
    prune_orphans: bool = Query(default=True),
    authorization: str | None = Header(default=None),
) -> dict[str, object]:
    """Full paginated catalog sync into PostgreSQL/pgvector + cleanup of deleted products."""
    auth_service: BackendAuthService = request.app.state.auth_service
    semantic_search: SemanticSearchService = request.app.state.semantic_search
    sync_coordinator: EmbeddingSyncCoordinator = request.app.state.embedding_sync

    user = await auth_service.authenticate(authorization)
    if not any(r.lower() in {"admin", "restaurantowner"} for r in user.roles):
        raise HTTPException(
            status_code=403,
            detail={"error_code": "FORBIDDEN", "message": "Bạn không có quyền đồng bộ dữ liệu tìm kiếm AI."},
        )

    if not semantic_search.is_enabled:
        raise HTTPException(
            status_code=503,
            detail={
                "error_code": "EMBEDDING_NOT_CONFIGURED",
                "message": "Chưa cấu hình provider embedding (Gemini hoặc OpenAI API key).",
            },
        )

    stats = await sync_coordinator.run_full_sync(
        max_new_embeddings=max_items,
        prune_orphans=prune_orphans,
    )
    return {
        "status": "ok",
        "pgvector_enabled": bool(getattr(request.app.state, "pgvector_enabled", False)),
        **stats,
    }


@router.post("/webhooks/products/upsert")
async def webhook_upsert_product_embedding(
    body: ProductWebhookUpsertRequest,
    request: Request,
    x_ai_webhook_secret: str | None = Header(default=None, alias="X-AI-Webhook-Secret"),
) -> dict[str, object]:
    """Real-time webhook invoked by .NET Backend when a product is created or updated."""
    settings: Settings = request.app.state.settings
    _verify_webhook_secret(settings, x_ai_webhook_secret)

    semantic_search: SemanticSearchService = request.app.state.semantic_search
    backend_client: BackendClient = request.app.state.backend_client

    if not semantic_search.is_enabled:
        return {"status": "skipped", "reason": "embedding_disabled", "product_id": body.id}

    product_payload: dict[str, Any]
    if body.name:
        product_payload = body.model_dump(exclude_none=True)
    else:
        fetched = await backend_client.get_product_by_id(body.id)
        if fetched is None:
            deleted = await semantic_search.delete_product(body.id)
            return {
                "status": "deleted_missing",
                "product_id": body.id,
                "deleted": deleted,
            }
        product_payload = fetched

    outcome = await semantic_search.upsert_product(product_payload)
    return {
        "status": "ok",
        "action": outcome,
        "product_id": body.id,
        "pgvector_enabled": bool(getattr(request.app.state, "pgvector_enabled", False)),
    }


@router.delete("/webhooks/products/{product_id}")
async def webhook_delete_product_embedding(
    product_id: str,
    request: Request,
    x_ai_webhook_secret: str | None = Header(default=None, alias="X-AI-Webhook-Secret"),
) -> dict[str, object]:
    """Real-time webhook invoked by .NET Backend when a product is deleted."""
    settings: Settings = request.app.state.settings
    _verify_webhook_secret(settings, x_ai_webhook_secret)

    semantic_search: SemanticSearchService = request.app.state.semantic_search
    deleted = await semantic_search.delete_product(product_id)
    return {
        "status": "ok",
        "product_id": product_id,
        "deleted": deleted,
    }


@router.post("/webhooks/products/bulk-sync", status_code=202)
async def webhook_bulk_sync_embeddings(
    body: ProductWebhookBulkSyncRequest,
    background_tasks: BackgroundTasks,
    request: Request,
    x_ai_webhook_secret: str | None = Header(default=None, alias="X-AI-Webhook-Secret"),
) -> dict[str, object]:
    """Triggered by .NET Backend after bulk Excel import to sync embeddings asynchronously."""
    settings: Settings = request.app.state.settings
    _verify_webhook_secret(settings, x_ai_webhook_secret)

    semantic_search: SemanticSearchService = request.app.state.semantic_search
    sync_coordinator: EmbeddingSyncCoordinator = request.app.state.embedding_sync

    if not semantic_search.is_enabled:
        return {"status": "skipped", "reason": "embedding_disabled"}

    async def _run_sync() -> None:
        try:
            await sync_coordinator.run_full_sync(
                prune_orphans=body.restaurant_id is None,
                restaurant_id=body.restaurant_id,
            )
        except Exception:
            # Already logged in EmbeddingSyncCoordinator
            pass

    background_tasks.add_task(_run_sync)
    return {
        "status": "accepted",
        "restaurant_id": body.restaurant_id,
        "imported_count": body.imported_count,
    }
