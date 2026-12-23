from __future__ import annotations

import logging
from urllib.parse import parse_qsl, urlencode, urlsplit, urlunsplit

from sqlalchemy import text
from sqlalchemy.ext.asyncio import AsyncEngine, AsyncSession, async_sessionmaker, create_async_engine

from app.db.models import Base

logger = logging.getLogger(__name__)


def normalize_async_database_url(raw_url: str) -> tuple[str, dict[str, object]]:
    """Normalizes Postgres/Neon URLs for SQLAlchemy + asyncpg."""
    url = raw_url.strip()
    connect_args: dict[str, object] = {}

    if url.startswith("postgres://"):
        url = "postgresql+asyncpg://" + url[len("postgres://"):]
    elif url.startswith("postgresql://") and "+asyncpg" not in url:
        url = "postgresql+asyncpg://" + url[len("postgresql://"):]

    if url.startswith("postgresql+asyncpg://"):
        parts = urlsplit(url)
        query_items = dict(parse_qsl(parts.query, keep_blank_values=True))
        sslmode = query_items.pop("sslmode", None)
        query_items.pop("channel_binding", None)
        if sslmode and sslmode.lower() in {"require", "verify-ca", "verify-full"}:
            connect_args["ssl"] = "require"
        new_query = urlencode(query_items)
        url = urlunsplit((parts.scheme, parts.netloc, parts.path, new_query, parts.fragment))

    return url, connect_args


class DatabaseManager:
    def __init__(self, database_url: str, embedding_dimensions: int = 768) -> None:
        normalized_url, connect_args = normalize_async_database_url(database_url)
        self.embedding_dimensions = embedding_dimensions
        self.pgvector_enabled = False
        self.engine: AsyncEngine = create_async_engine(
            normalized_url,
            pool_pre_ping=True,
            connect_args=connect_args,
        )
        self.session_factory: async_sessionmaker[AsyncSession] = async_sessionmaker(
            bind=self.engine,
            expire_on_commit=False,
        )

    async def init_schema(self) -> None:
        async with self.engine.begin() as conn:
            await conn.run_sync(Base.metadata.create_all)

        # Best-effort pgvector activation on PostgreSQL / Neon (gracefully skipped if unsupported)
        if self.engine.dialect.name == "postgresql":
            try:
                async with self.engine.begin() as conn:
                    await conn.execute(text("CREATE EXTENSION IF NOT EXISTS vector"))
                    await conn.execute(
                        text(
                            f"ALTER TABLE ai_product_embeddings "
                            f"ADD COLUMN IF NOT EXISTS embedding_vec vector({self.embedding_dimensions})"
                        )
                    )
                self.pgvector_enabled = True
                logger.info("pgvector enabled on ai_product_embeddings (dim=%d).", self.embedding_dimensions)
            except Exception as exc:
                self.pgvector_enabled = False
                logger.info(
                    "pgvector extension unavailable (%s); semantic search will use cosine similarity over embedding_json.",
                    exc,
                )

        logger.info("AI PostgreSQL tables initialized.")

    async def close(self) -> None:
        await self.engine.dispose()
