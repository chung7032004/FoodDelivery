from __future__ import annotations

import logging
from contextlib import asynccontextmanager

import httpx
from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware

from app.api.analytics import router as analytics_router
from app.api.chat import router as chat_router
from app.api.draft import router as draft_router
from app.clients.backend_client import BackendClient
from app.core.config import get_settings
from app.db.analytics import (
    AiAnalyticsRepository,
    InMemoryAiAnalyticsRepository,
    SqlAiAnalyticsRepository,
)
from app.db.database import DatabaseManager
from app.db.repository import (
    ChatHistoryRepository,
    InMemoryChatHistoryRepository,
    SqlChatHistoryRepository,
)
from app.db.vector_store import (
    InMemoryProductVectorStore,
    ProductVectorStore,
    SemanticSearchService,
    SqlProductVectorStore,
)
from app.llm.embeddings import MultiProviderEmbeddingService
from app.llm.gemini_provider import GeminiLlmProvider
from app.llm.openai_provider import OpenAiCompatibleLlmProvider
from app.llm.router import LlmRouterService
from app.services.auth_service import BackendAuthService
from app.services.embedding_sync import EmbeddingSyncCoordinator
from app.services.order_tools import AiOrderToolsService
from app.services.ordering_agent import AiOrderingAgentService
from app.services.rate_limiter import SlidingWindowRateLimiter

logger = logging.getLogger(__name__)
if not logging.getLogger().handlers:
    logging.basicConfig(
        level=logging.INFO,
        format="%(asctime)s [%(levelname)s] %(name)s: %(message)s",
    )


def create_app() -> FastAPI:
    settings = get_settings()

    @asynccontextmanager
    async def lifespan(app: FastAPI):
        llm_http_client = httpx.AsyncClient()
        backend_http_client = httpx.AsyncClient(verify=settings.backend_verify_ssl)
        providers = [
            GeminiLlmProvider(llm_http_client),
            OpenAiCompatibleLlmProvider(llm_http_client),
        ]
        backend_client = BackendClient(
            http_client=backend_http_client,
            base_url=settings.backend_api_url,
        )
        llm_router = LlmRouterService(settings=settings, providers=providers)
        embedding_service = MultiProviderEmbeddingService(settings=settings, http_client=llm_http_client)
        auth_service = BackendAuthService(backend_client=backend_client)
        rate_limiter = SlidingWindowRateLimiter(
            max_requests=settings.ai_rate_limit_per_minute,
            window_seconds=60.0,
        )

        db_manager: DatabaseManager | None = None
        history_repo: ChatHistoryRepository
        vector_store: ProductVectorStore
        analytics_repo: AiAnalyticsRepository
        storage_mode = "memory"
        pgvector_enabled = False

        if settings.database_url.strip():
            try:
                db_manager = DatabaseManager(
                    settings.database_url,
                    embedding_dimensions=settings.embedding_dimensions,
                )
                await db_manager.init_schema()
                pgvector_enabled = db_manager.pgvector_enabled
                history_repo = SqlChatHistoryRepository(db_manager.session_factory)
                vector_store = SqlProductVectorStore(
                    db_manager.session_factory,
                    pgvector_enabled=pgvector_enabled,
                )
                analytics_repo = SqlAiAnalyticsRepository(db_manager.session_factory)
                storage_mode = "postgresql"
            except Exception as exc:
                logger.warning(
                    "Could not initialize PostgreSQL storage (%s). Falling back to in-memory storage.",
                    exc,
                )
                if db_manager is not None:
                    await db_manager.close()
                    db_manager = None
                history_repo = InMemoryChatHistoryRepository()
                vector_store = InMemoryProductVectorStore()
                analytics_repo = InMemoryAiAnalyticsRepository()
        else:
            logger.info("DATABASE_URL not configured; using in-memory repositories.")
            history_repo = InMemoryChatHistoryRepository()
            vector_store = InMemoryProductVectorStore()
            analytics_repo = InMemoryAiAnalyticsRepository()

        semantic_search = SemanticSearchService(
            embedding_service=embedding_service,
            vector_store=vector_store,
            similarity_threshold=settings.semantic_similarity_threshold,
        )
        embedding_sync = EmbeddingSyncCoordinator(
            settings=settings,
            backend_client=backend_client,
            semantic_search=semantic_search,
        )
        order_tools = AiOrderToolsService(
            backend_client=backend_client,
            semantic_search=semantic_search,
        )
        ordering_agent = AiOrderingAgentService(
            settings=settings,
            llm_router=llm_router,
            order_tools=order_tools,
            history_repo=history_repo,
            analytics_repo=analytics_repo,
        )

        app.state.settings = settings
        app.state.http_client = llm_http_client
        app.state.backend_http_client = backend_http_client
        app.state.backend_client = backend_client
        app.state.embedding_service = embedding_service
        app.state.vector_store = vector_store
        app.state.semantic_search = semantic_search
        app.state.embedding_sync = embedding_sync
        app.state.order_tools = order_tools
        app.state.llm_router = llm_router
        app.state.auth_service = auth_service
        app.state.rate_limiter = rate_limiter
        app.state.history_repo = history_repo
        app.state.analytics_repo = analytics_repo
        app.state.ordering_agent = ordering_agent
        app.state.storage_mode = storage_mode
        app.state.pgvector_enabled = pgvector_enabled

        embedding_sync.start_background_loop()

        try:
            yield
        finally:
            await embedding_sync.stop_background_loop()
            await llm_http_client.aclose()
            await backend_http_client.aclose()
            if db_manager is not None:
                await db_manager.close()

    app = FastAPI(
        title="EatRush AI Ordering Service",
        version="1.0.0",
        lifespan=lifespan,
    )

    origin_regex = (
        r"^https://food-delivery-[a-zA-Z0-9-]+\.vercel\.app$"
        if settings.allow_vercel_previews
        else None
    )
    app.add_middleware(
        CORSMiddleware,
        allow_origins=settings.get_allowed_origins(),
        allow_origin_regex=origin_regex,
        allow_credentials=True,
        allow_methods=["*"],
        allow_headers=["*"],
    )

    app.include_router(chat_router)
    app.include_router(draft_router)
    app.include_router(analytics_router)

    @app.get("/health")
    async def health() -> dict[str, object]:
        router: LlmRouterService = app.state.llm_router
        semantic: SemanticSearchService = app.state.semantic_search
        sync_coordinator: EmbeddingSyncCoordinator = app.state.embedding_sync
        return {
            "status": "ok",
            "service": "eatrush-ai-service",
            "storage": app.state.storage_mode,
            "pgvector_enabled": app.state.pgvector_enabled,
            "semantic_search_enabled": semantic.is_enabled,
            "embedding_sync": sync_coordinator.get_status(),
            "providers": router.list_active_provider_names(),
        }

    return app


app = create_app()
