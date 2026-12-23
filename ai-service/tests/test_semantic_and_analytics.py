from __future__ import annotations

import httpx
import pytest
from fastapi.testclient import TestClient

from app.clients.backend_client import BackendClient
from app.core.config import Settings
from app.db.analytics import InMemoryAiAnalyticsRepository
from app.db.repository import InMemoryChatHistoryRepository
from app.db.vector_store import InMemoryProductVectorStore, SemanticSearchService
from app.llm.embeddings import BaseEmbeddingService, MultiProviderEmbeddingService
from app.llm.gemini_provider import GeminiLlmProvider
from app.llm.router import LlmRouterService
from app.main import create_app
from app.services.auth_service import BackendAuthService
from app.services.order_tools import AiOrderToolsService
from app.services.ordering_agent import AiOrderingAgentService
from tests.test_order_tools import _build_mock_backend_transport


class FakeSemanticEmbeddingService(BaseEmbeddingService):
    """Deterministic embedding stub: maps concept clusters to orthogonal vectors."""

    def __init__(self) -> None:
        self.embed_calls = 0

    @property
    def is_available(self) -> bool:
        return True

    async def embed_text(self, text: str, task_type: str = "RETRIEVAL_QUERY") -> list[float] | None:
        self.embed_calls += 1
        lowered = text.lower()
        # Cluster 1: refreshing summer drinks
        if any(k in lowered for k in ["trà đào", "đồ uống", "giải khát", "nước ép", "mùa hè", "mát"]):
            return [1.0, 0.0, 0.0]
        # Cluster 2: grilled rice / hearty meals
        if any(k in lowered for k in ["cơm sườn", "cơm tấm", "sườn nướng"]):
            return [0.0, 1.0, 0.0]
        return [0.0, 0.0, 1.0]


@pytest.mark.asyncio
async def test_embedding_service_falls_back_from_gemini_to_openai():
    def handler(request: httpx.Request) -> httpx.Response:
        if "generativelanguage.googleapis.com" in str(request.url):
            return httpx.Response(429, json={"error": "quota exceeded"})
        return httpx.Response(
            200,
            json={"data": [{"embedding": [0.1, 0.2, 0.3]}]},
        )

    settings = Settings(
        _env_file=None,
        gemini_enabled=True,
        gemini_api_key="g-key",
        openai_enabled=True,
        openai_api_key="o-key",
        embedding_dimensions=3,
    )
    async with httpx.AsyncClient(transport=httpx.MockTransport(handler)) as client:
        svc = MultiProviderEmbeddingService(settings=settings, http_client=client)
        vec = await svc.embed_text("món ăn giải nhiệt")

    assert vec == [0.1, 0.2, 0.3]


@pytest.mark.asyncio
async def test_hybrid_semantic_search_finds_zero_keyword_overlap_and_caches_hashes():
    fake_emb = FakeSemanticEmbeddingService()
    store = InMemoryProductVectorStore()
    semantic_svc = SemanticSearchService(
        embedding_service=fake_emb,
        vector_store=store,
        similarity_threshold=0.7,
    )

    async with httpx.AsyncClient(transport=_build_mock_backend_transport()) as client:
        tools = AiOrderToolsService(
            backend_client=BackendClient(client, "http://backend.test/api"),
            semantic_search=semantic_svc,
        )

        # Query has zero overlapping words with "Trà đào cam sả" ("Mát lạnh giải khát"), matched purely via semantic vector!
        first = await tools.search_products_tool(
            {"keyword": "nước ép mùa hè", "only_open": True},
            auth_header="Bearer valid-token",
        )
        assert len(first.suggested_products) == 1
        assert first.suggested_products[0].name == "Trà đào cam sả"
        assert "Phù hợp nhu cầu tìm kiếm" in first.suggested_products[0].match_reasons

        calls_after_first = fake_emb.embed_calls

        # Running again should skip re-embedding unchanged products (only embeds the query!)
        second = await tools.search_products_tool(
            {"keyword": "nước ép mùa hè", "only_open": True},
            auth_header="Bearer valid-token",
        )
        assert len(second.suggested_products) == 1
        assert fake_emb.embed_calls == calls_after_first + 1


def test_analytics_conversion_tracking_and_admin_guard():
    base = _build_mock_backend_transport()

    def auth_handler(request: httpx.Request) -> httpx.Response:
        if request.url.path == "/api/accounts/me":
            auth = request.headers.get("authorization")
            if auth == "Bearer admin-token":
                return httpx.Response(
                    200,
                    json={"isSuccess": True, "data": {"id": "admin-1", "fullName": "Admin", "roles": ["Admin"]}},
                )
            if auth == "Bearer customer-token":
                return httpx.Response(
                    200,
                    json={"isSuccess": True, "data": {"id": "cust-1", "fullName": "Khách", "roles": ["Customer"]}},
                )
            return httpx.Response(401, json={"isSuccess": False, "errorCode": "UNAUTHORIZED", "message": "Invalid"})
        return base.handle_request(request)

    def llm_handler(_: httpx.Request) -> httpx.Response:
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
                                            ]
                                        },
                                    }
                                }
                            ],
                        }
                    }
                ]
            },
        )

    app = create_app()
    with TestClient(app) as client:
        mock_backend = BackendClient(
            httpx.AsyncClient(transport=httpx.MockTransport(auth_handler)),
            "http://backend.test/api",
        )
        mock_settings = Settings(
            _env_file=None,
            gemini_api_key="test-key",
            groq_enabled=False,
            openai_enabled=False,
            ai_max_tool_rounds=1,
        )
        analytics_repo = InMemoryAiAnalyticsRepository()
        history_repo = InMemoryChatHistoryRepository()
        tools = AiOrderToolsService(mock_backend)
        router = LlmRouterService(
            settings=mock_settings,
            providers=[GeminiLlmProvider(httpx.AsyncClient(transport=httpx.MockTransport(llm_handler)))],
        )

        app.state.backend_client = mock_backend
        app.state.auth_service = BackendAuthService(mock_backend)
        app.state.analytics_repo = analytics_repo
        app.state.history_repo = history_repo
        app.state.order_tools = tools
        app.state.ordering_agent = AiOrderingAgentService(
            settings=mock_settings,
            llm_router=router,
            order_tools=tools,
            history_repo=history_repo,
            analytics_repo=analytics_repo,
        )

        # Customer chats and receives an OrderDraft
        chat_res = client.post(
            "/api/ai/chat",
            headers={"Authorization": "Bearer customer-token"},
            json={"message": "Đặt 2 cơm sườn"},
        )
        assert chat_res.status_code == 200
        sid = chat_res.json()["session_id"]
        assert chat_res.json()["order_draft"] is not None

        # Customer confirms order -> telemetry event recorded
        confirm_res = client.post(
            "/api/ai/events/order-confirmed",
            headers={"Authorization": "Bearer customer-token"},
            json={"session_id": sid, "order_id": "ord-123", "total_amount": 95000.0},
        )
        assert confirm_res.status_code == 200

        # Non-admin cannot view global metrics -> 403
        forbidden = client.get("/api/ai/metrics", headers={"Authorization": "Bearer customer-token"})
        assert forbidden.status_code == 403

        # Admin views metrics -> 100% conversion rate & 95,000 GMV
        metrics = client.get("/api/ai/metrics", headers={"Authorization": "Bearer admin-token"})
        assert metrics.status_code == 200
        data = metrics.json()
        assert data["total_chat_turns"] == 1
        assert data["total_drafts_created"] == 1
        assert data["total_orders_confirmed"] == 1
        assert data["draft_to_order_conversion_rate"] == 100.0
        assert data["total_confirmed_gmv"] == 95000.0
        assert data["provider_usage"]["GeminiPrimary"] == 1
