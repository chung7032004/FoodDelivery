from __future__ import annotations

import json
import httpx
import pytest
from fastapi.testclient import TestClient

from app.clients.backend_client import BackendClient
from app.core.config import Settings
from app.db.database import normalize_async_database_url
from app.db.repository import InMemoryChatHistoryRepository
from app.llm.gemini_provider import GeminiLlmProvider
from app.llm.router import LlmRouterService
from app.main import create_app
from app.services.auth_service import AuthenticatedUser, BackendAuthService
from app.services.order_tools import AiOrderToolsService
from app.services.ordering_agent import AiOrderingAgentService
from app.services.rate_limiter import SlidingWindowRateLimiter
from tests.test_order_tools import _build_mock_backend_transport


def _build_backend_transport_with_auth() -> httpx.MockTransport:
    base = _build_mock_backend_transport()

    def handler(request: httpx.Request) -> httpx.Response:
        if request.url.path == "/api/accounts/me":
            auth = request.headers.get("authorization")
            if auth == "Bearer user-1-token":
                return httpx.Response(
                    200,
                    json={
                        "isSuccess": True,
                        "data": {
                            "id": "user-1",
                            "fullName": "Minh Anh",
                            "email": "minhanh@test.local",
                            "roles": ["Customer"],
                        },
                    },
                )
            return httpx.Response(
                401,
                json={"isSuccess": False, "errorCode": "UNAUTHORIZED", "message": "Invalid token"},
            )
        return base.handle_request(request)

    return httpx.MockTransport(handler)


def test_normalize_async_database_url_for_neon_postgresql():
    url, connect_args = normalize_async_database_url(
        "postgresql://user:pass@ep-cool.ap-southeast-1.aws.neon.tech/eatrush?sslmode=require&channel_binding=require"
    )
    assert url == "postgresql+asyncpg://user:pass@ep-cool.ap-southeast-1.aws.neon.tech/eatrush"
    assert connect_args == {"ssl": "require"}


@pytest.mark.asyncio
async def test_ordering_agent_runs_multi_round_tool_loop_and_persists_session_draft():
    llm_call_count = 0
    captured_system_prompts: list[str] = []

    def llm_handler(request: httpx.Request) -> httpx.Response:
        nonlocal llm_call_count
        llm_call_count += 1
        body = json.loads(request.content.decode("utf-8"))
        sys_text = body.get("system_instruction", {}).get("parts", [{}])[0].get("text", "")
        captured_system_prompts.append(sys_text)

        # Turn 1, Round 1: AI calls search_products
        if llm_call_count == 1:
            return httpx.Response(
                200,
                json={
                    "candidates": [
                        {
                            "content": {
                                "role": "model",
                                "parts": [
                                    {
                                        "functionCall": {
                                            "name": "search_products",
                                            "args": {"keyword": "com suon"},
                                        }
                                    }
                                ],
                            }
                        }
                    ]
                },
            )
        # Turn 1, Round 2: AI calls build_order_draft
        if llm_call_count == 2:
            return httpx.Response(
                200,
                json={
                    "candidates": [
                        {
                            "content": {
                                "role": "model",
                                "parts": [
                                    {
                                        "functionCall": {
                                            "name": "build_order_draft",
                                            "args": {
                                                "items": [
                                                    {
                                                        "product_id": "aaaa1111-1111-1111-1111-111111111111",
                                                        "quantity": 2,
                                                    }
                                                ],
                                                "shipping_service": "Express",
                                                "payment_method": "VnPay",
                                                "auto_best_voucher": True,
                                            },
                                        }
                                    }
                                ],
                            }
                        }
                    ]
                },
            )
        # Turn 1, Round 3: AI writes final confirmation message
        if llm_call_count == 3:
            return httpx.Response(
                200,
                json={
                    "candidates": [
                        {
                            "content": {
                                "role": "model",
                                "parts": [
                                    {
                                        "text": "Mình đã lên đơn 2 phần Cơm sườn bì chả tại Cơm Tấm Sài Gòn, áp mã BEST20K còn 105.000đ. Bạn bấm Xác nhận để thanh toán VNPay nhé!"
                                    }
                                ],
                            }
                        }
                    ]
                },
            )
        # Turn 2: AI sees current_draft in system prompt and replies
        return httpx.Response(
            200,
            json={
                "candidates": [
                    {
                        "content": {
                            "role": "model",
                            "parts": [{"text": "Mình đã cập nhật ghi chú cho đơn hiện tại của bạn."}],
                        }
                    }
                ]
            },
        )

    settings = Settings(
        _env_file=None,
        gemini_api_key="test-key",
        groq_enabled=False,
        openai_enabled=False,
    )
    history_repo = InMemoryChatHistoryRepository()
    user = AuthenticatedUser(
        user_id="user-1",
        full_name="Minh Anh",
        email="minhanh@test.local",
        roles=["Customer"],
        auth_header="Bearer user-1-token",
    )

    async with (
        httpx.AsyncClient(transport=httpx.MockTransport(llm_handler)) as llm_http,
        httpx.AsyncClient(transport=_build_backend_transport_with_auth()) as backend_http,
    ):
        router = LlmRouterService(settings=settings, providers=[GeminiLlmProvider(llm_http)])
        tools = AiOrderToolsService(BackendClient(backend_http, "http://backend.test/api"))
        agent = AiOrderingAgentService(
            settings=settings,
            llm_router=router,
            order_tools=tools,
            history_repo=history_repo,
        )

        resp1 = await agent.chat(user=user, message="Đặt 2 cơm sườn giao nhanh trả VNPay")
        assert resp1.order_draft is not None
        assert resp1.order_draft.total_amount == 105000.0
        assert resp1.order_draft.voucher_code == "BEST20K"
        assert len(resp1.suggested_products) == 2
        assert resp1.provider_name == "GeminiPrimary"

        # Turn 2 should inject saved current_draft into system prompt
        resp2 = await agent.chat(user=user, message="Nhớ ít hành nha", session_id=resp1.session_id)
        assert resp2.session_id == resp1.session_id
        assert "ĐƠN NHÁP HIỆN TẠI" in captured_system_prompts[-1]
        assert "aaaa1111-1111-1111-1111-111111111111" in captured_system_prompts[-1]

        saved_session = await history_repo.get_session("user-1", resp1.session_id)
        assert saved_session is not None
        assert len(saved_session.messages) == 4
        assert saved_session.current_draft is not None


def test_chat_and_session_endpoints_with_auth_and_rate_limit():
    def llm_handler(_: httpx.Request) -> httpx.Response:
        return httpx.Response(
            200,
            json={
                "candidates": [
                    {
                        "content": {
                            "role": "model",
                            "parts": [{"text": "Chào bạn! Bạn muốn ăn món gì hôm nay?"}],
                        }
                    }
                ]
            },
        )

    app = create_app()
    with TestClient(app) as client:
        mock_backend = BackendClient(
            httpx.AsyncClient(transport=_build_backend_transport_with_auth()),
            "http://backend.test/api",
        )
        mock_settings = Settings(
            _env_file=None,
            gemini_api_key="test-key",
            groq_enabled=False,
            openai_enabled=False,
            ai_rate_limit_per_minute=2,
        )
        mock_llm_http = httpx.AsyncClient(transport=httpx.MockTransport(llm_handler))
        mock_router = LlmRouterService(settings=mock_settings, providers=[GeminiLlmProvider(mock_llm_http)])
        mock_tools = AiOrderToolsService(mock_backend)
        mock_repo = InMemoryChatHistoryRepository()

        app.state.backend_client = mock_backend
        app.state.auth_service = BackendAuthService(mock_backend)
        app.state.rate_limiter = SlidingWindowRateLimiter(max_requests=2, window_seconds=60.0)
        app.state.history_repo = mock_repo
        app.state.order_tools = mock_tools
        app.state.ordering_agent = AiOrderingAgentService(
            settings=mock_settings,
            llm_router=mock_router,
            order_tools=mock_tools,
            history_repo=mock_repo,
        )

        # Unauthenticated request -> 401
        res_401 = client.post("/api/ai/chat", json={"message": "Xin chào"})
        assert res_401.status_code == 401

        headers = {"Authorization": "Bearer user-1-token"}
        res1 = client.post("/api/ai/chat", headers=headers, json={"message": "Xin chào"})
        assert res1.status_code == 200
        sid = res1.json()["session_id"]

        res2 = client.post("/api/ai/chat", headers=headers, json={"session_id": sid, "message": "Ăn gì ngon?"})
        assert res2.status_code == 200

        # 3rd request within 1 minute hits rate limit (max=2) -> 429
        res3 = client.post("/api/ai/chat", headers=headers, json={"session_id": sid, "message": "Spam"})
        assert res3.status_code == 429
        assert res3.json()["detail"]["error_code"] == "AI_USER_RATE_LIMITED"

        # Session retrieval & deletion
        latest = client.get("/api/ai/sessions/latest", headers=headers)
        assert latest.status_code == 200
        assert latest.json()["id"] == sid
        assert len(latest.json()["messages"]) == 4

        listed = client.get("/api/ai/sessions", headers=headers)
        assert listed.status_code == 200
        assert len(listed.json()) == 1

        deleted = client.delete(f"/api/ai/sessions/{sid}", headers=headers)
        assert deleted.status_code == 200
        assert deleted.json()["deleted"] is True

        missing = client.get(f"/api/ai/sessions/{sid}", headers=headers)
        assert missing.status_code == 404
