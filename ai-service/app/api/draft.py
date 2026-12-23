from __future__ import annotations

import json

from fastapi import APIRouter, Header, HTTPException, Request

from app.db.repository import ChatHistoryRepository
from app.models.ordering import DraftRecalculateRequest, DraftRecalculateResponse
from app.services.auth_service import BackendAuthService
from app.services.order_tools import AiOrderToolsService

router = APIRouter(prefix="/api/ai", tags=["AI Ordering"])


@router.post("/draft/recalculate", response_model=DraftRecalculateResponse)
async def recalculate_order_draft(
    body: DraftRecalculateRequest,
    request: Request,
    authorization: str | None = Header(default=None),
) -> DraftRecalculateResponse:
    """Recalculates an OrderDraft directly via Backend APIs without consuming any LLM tokens."""
    if not authorization or not authorization.strip().lower().startswith("bearer "):
        raise HTTPException(
            status_code=401,
            detail={"error_code": "UNAUTHORIZED", "message": "Vui lòng đăng nhập để tiếp tục."},
        )

    tools_service: AiOrderToolsService = request.app.state.order_tools
    output = await tools_service.build_order_draft_tool(
        arguments={
            "items": [item.model_dump() for item in body.items],
            "address_id": body.address_id,
            "shipping_service": body.shipping_service,
            "payment_method": body.payment_method,
            "voucher_code": body.voucher_code,
            "auto_best_voucher": body.auto_best_voucher,
            "note": body.note,
        },
        auth_header=authorization,
    )

    if output.order_draft is None:
        parsed = json.loads(output.tool_result_json)
        status_code = int(parsed.get("status_code") or 400)
        raise HTTPException(
            status_code=status_code,
            detail={
                "error_code": parsed.get("error_code", "DRAFT_INVALID"),
                "message": parsed.get("message", "Không thể cập nhật đơn nháp."),
            },
        )

    # Keep persisted session draft synchronized if session_id is supplied
    if body.session_id:
        auth_service: BackendAuthService = request.app.state.auth_service
        history_repo: ChatHistoryRepository = request.app.state.history_repo
        user = await auth_service.authenticate(authorization)
        await history_repo.update_session_draft(user.user_id, body.session_id, output.order_draft)
        analytics_repo = getattr(request.app.state, "analytics_repo", None)
        if analytics_repo is not None:
            await analytics_repo.record_event(
                event_type="draft_recalculated",
                user_id=user.user_id,
                session_id=body.session_id,
                had_draft=True,
            )

    return DraftRecalculateResponse(
        order_draft=output.order_draft,
        warnings=output.warnings,
    )
