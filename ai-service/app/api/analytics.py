from __future__ import annotations

from fastapi import APIRouter, Header, HTTPException, Query, Request
from pydantic import BaseModel, Field

from app.clients.backend_client import BackendClient
from app.db.analytics import AiAnalyticsRepository, AiMetricsSummaryDto
from app.db.vector_store import SemanticSearchService
from app.services.auth_service import BackendAuthService

router = APIRouter(prefix="/api/ai", tags=["AI Analytics & Search"])


class OrderConfirmedEventRequest(BaseModel):
    session_id: str | None = None
    order_id: str = Field(min_length=1)
    total_amount: float = Field(ge=0)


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
    max_items: int = Query(default=100, ge=1, le=500),
    authorization: str | None = Header(default=None),
) -> dict[str, object]:
    """Batch-syncs product catalog embeddings into PostgreSQL/pgvector for Hybrid Semantic Search."""
    auth_service: BackendAuthService = request.app.state.auth_service
    backend_client: BackendClient = request.app.state.backend_client
    semantic_search: SemanticSearchService = request.app.state.semantic_search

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

    products = await backend_client.search_products(page=1, page_size=min(max_items, 100))
    stats = await semantic_search.sync_products(products, max_new_embeddings=max_items)
    return {
        "status": "ok",
        "pgvector_enabled": bool(getattr(request.app.state, "pgvector_enabled", False)),
        **stats,
    }
