from __future__ import annotations

from fastapi import APIRouter, Header, HTTPException, Query, Request

from app.db.repository import ChatHistoryRepository
from app.llm.router import LlmRouterError
from app.models.chat import (
    AiChatRequest,
    AiChatResponse,
    ChatSessionDetailDto,
    ChatSessionSummaryDto,
)
from app.services.auth_service import BackendAuthService
from app.services.ordering_agent import AiOrderingAgentService
from app.services.rate_limiter import SlidingWindowRateLimiter

router = APIRouter(prefix="/api/ai", tags=["AI Ordering"])


@router.post("/chat", response_model=AiChatResponse)
async def chat_with_assistant(
    body: AiChatRequest,
    request: Request,
    authorization: str | None = Header(default=None),
) -> AiChatResponse:
    auth_service: BackendAuthService = request.app.state.auth_service
    rate_limiter: SlidingWindowRateLimiter = request.app.state.rate_limiter
    agent: AiOrderingAgentService = request.app.state.ordering_agent

    user = await auth_service.authenticate(authorization)

    allowed, retry_after = rate_limiter.allow(user.user_id)
    if not allowed:
        raise HTTPException(
            status_code=429,
            detail={
                "error_code": "AI_USER_RATE_LIMITED",
                "message": f"Bạn đang gửi tin nhắn quá nhanh. Vui lòng thử lại sau {retry_after} giây.",
                "retry_after_seconds": retry_after,
            },
        )

    try:
        return await agent.chat(
            user=user,
            message=body.message,
            session_id=body.session_id,
        )
    except LlmRouterError as exc:
        raise HTTPException(
            status_code=exc.status_code,
            detail={"error_code": exc.error_code, "message": exc.message},
        ) from exc


@router.get("/sessions", response_model=list[ChatSessionSummaryDto])
async def list_chat_sessions(
    request: Request,
    limit: int = Query(default=20, ge=1, le=50),
    authorization: str | None = Header(default=None),
) -> list[ChatSessionSummaryDto]:
    auth_service: BackendAuthService = request.app.state.auth_service
    history_repo: ChatHistoryRepository = request.app.state.history_repo
    user = await auth_service.authenticate(authorization)
    return await history_repo.list_sessions(user.user_id, limit=limit)


@router.get("/sessions/latest", response_model=ChatSessionDetailDto | None)
async def get_latest_chat_session(
    request: Request,
    message_limit: int = Query(default=40, ge=1, le=100),
    authorization: str | None = Header(default=None),
) -> ChatSessionDetailDto | None:
    auth_service: BackendAuthService = request.app.state.auth_service
    history_repo: ChatHistoryRepository = request.app.state.history_repo
    user = await auth_service.authenticate(authorization)
    return await history_repo.get_latest_session(user.user_id, message_limit=message_limit)


@router.get("/sessions/{session_id}", response_model=ChatSessionDetailDto)
async def get_chat_session(
    session_id: str,
    request: Request,
    message_limit: int = Query(default=50, ge=1, le=100),
    authorization: str | None = Header(default=None),
) -> ChatSessionDetailDto:
    auth_service: BackendAuthService = request.app.state.auth_service
    history_repo: ChatHistoryRepository = request.app.state.history_repo
    user = await auth_service.authenticate(authorization)
    session = await history_repo.get_session(user.user_id, session_id, message_limit=message_limit)
    if session is None:
        raise HTTPException(
            status_code=404,
            detail={"error_code": "SESSION_NOT_FOUND", "message": "Không tìm thấy phiên trò chuyện."},
        )
    return session


@router.delete("/sessions/{session_id}")
async def delete_chat_session(
    session_id: str,
    request: Request,
    authorization: str | None = Header(default=None),
) -> dict[str, object]:
    auth_service: BackendAuthService = request.app.state.auth_service
    history_repo: ChatHistoryRepository = request.app.state.history_repo
    user = await auth_service.authenticate(authorization)
    deleted = await history_repo.delete_session(user.user_id, session_id)
    if not deleted:
        raise HTTPException(
            status_code=404,
            detail={"error_code": "SESSION_NOT_FOUND", "message": "Không tìm thấy phiên trò chuyện."},
        )
    return {"deleted": True, "session_id": session_id}
