from __future__ import annotations

import hashlib
import json
import logging
from abc import ABC, abstractmethod
from datetime import datetime, timezone
from typing import Any

from sqlalchemy import delete, select, text
from sqlalchemy.ext.asyncio import AsyncSession, async_sessionmaker

from app.db.models import AiProductEmbeddingModel
from app.llm.embeddings import BaseEmbeddingService, cosine_similarity

logger = logging.getLogger(__name__)


def build_product_searchable_text(product: dict[str, Any]) -> str:
    parts = [
        str(product.get("name") or "").strip(),
        f"Danh mục: {product.get('categoryName')}" if product.get("categoryName") else "",
        f"Mô tả: {product.get('description')}" if product.get("description") else "",
        f"Quán: {product.get('restaurantName')}" if product.get("restaurantName") else "",
        f"Giá: {int(float(product.get('price') or 0))} VND" if product.get("price") is not None else "",
    ]
    return " | ".join(p for p in parts if p)


def compute_content_hash(searchable_text: str) -> str:
    return hashlib.sha256(searchable_text.encode("utf-8")).hexdigest()


def _format_pgvector_literal(vec: list[float]) -> str:
    return "[" + ",".join(f"{v:.7f}" for v in vec) + "]"


class ProductVectorStore(ABC):
    @abstractmethod
    async def get_existing_hashes(self, product_ids: list[str]) -> dict[str, str]:
        raise NotImplementedError

    @abstractmethod
    async def upsert_embedding(
        self,
        product_id: str,
        content_hash: str,
        searchable_text: str,
        embedding: list[float],
    ) -> None:
        raise NotImplementedError

    @abstractmethod
    async def search_similar(
        self,
        query_embedding: list[float],
        candidate_product_ids: list[str],
        top_k: int = 20,
    ) -> dict[str, float]:
        """Returns {product_id: cosine_similarity (0..1)} for candidate products."""
        raise NotImplementedError

    @abstractmethod
    async def delete_embedding(self, product_id: str) -> bool:
        """Deletes a single product's embedding. Returns True if a row was removed."""
        raise NotImplementedError

    @abstractmethod
    async def delete_embeddings_not_in(self, active_product_ids: set[str]) -> int:
        """Deletes orphan embeddings whose product_id is not in active_product_ids."""
        raise NotImplementedError


class SqlProductVectorStore(ProductVectorStore):
    def __init__(
        self,
        session_factory: async_sessionmaker[AsyncSession],
        pgvector_enabled: bool = False,
    ) -> None:
        self._session_factory = session_factory
        self._pgvector_enabled = pgvector_enabled

    async def get_existing_hashes(self, product_ids: list[str]) -> dict[str, str]:
        if not product_ids:
            return {}
        async with self._session_factory() as db:
            rows = (
                await db.execute(
                    select(
                        AiProductEmbeddingModel.product_id,
                        AiProductEmbeddingModel.content_hash,
                    ).where(AiProductEmbeddingModel.product_id.in_(product_ids))
                )
            ).all()
            return {str(pid): str(chash) for pid, chash in rows}

    async def upsert_embedding(
        self,
        product_id: str,
        content_hash: str,
        searchable_text: str,
        embedding: list[float],
    ) -> None:
        now = datetime.now(timezone.utc)
        emb_json = json.dumps(embedding)
        async with self._session_factory() as db:
            existing = await db.get(AiProductEmbeddingModel, product_id)
            if existing is None:
                db.add(
                    AiProductEmbeddingModel(
                        product_id=product_id,
                        content_hash=content_hash,
                        searchable_text=searchable_text,
                        embedding_json=emb_json,
                        updated_at=now,
                    )
                )
            else:
                existing.content_hash = content_hash
                existing.searchable_text = searchable_text
                existing.embedding_json = emb_json
                existing.updated_at = now

            await db.flush()
            if self._pgvector_enabled:
                vec_literal = _format_pgvector_literal(embedding)
                await db.execute(
                    text(
                        "UPDATE ai_product_embeddings "
                        "SET embedding_vec = CAST(:vec AS vector) "
                        "WHERE product_id = :pid"
                    ),
                    {"vec": vec_literal, "pid": product_id},
                )
            await db.commit()

    async def search_similar(
        self,
        query_embedding: list[float],
        candidate_product_ids: list[str],
        top_k: int = 20,
    ) -> dict[str, float]:
        if not candidate_product_ids or not query_embedding:
            return {}

        if self._pgvector_enabled:
            try:
                vec_literal = _format_pgvector_literal(query_embedding)
                async with self._session_factory() as db:
                    rows = (
                        await db.execute(
                            text(
                                "SELECT product_id, 1 - (embedding_vec <=> CAST(:vec AS vector)) AS similarity "
                                "FROM ai_product_embeddings "
                                "WHERE embedding_vec IS NOT NULL AND product_id = ANY(:ids) "
                                "ORDER BY embedding_vec <=> CAST(:vec AS vector) ASC "
                                "LIMIT :limit"
                            ),
                            {"vec": vec_literal, "ids": candidate_product_ids, "limit": top_k},
                        )
                    ).all()
                    return {str(pid): max(0.0, float(sim or 0.0)) for pid, sim in rows}
            except Exception as exc:
                logger.warning("pgvector native search failed (%s); falling back to JSON cosine.", exc)

        async with self._session_factory() as db:
            rows = (
                await db.execute(
                    select(
                        AiProductEmbeddingModel.product_id,
                        AiProductEmbeddingModel.embedding_json,
                    ).where(AiProductEmbeddingModel.product_id.in_(candidate_product_ids))
                )
            ).all()

        scored: list[tuple[str, float]] = []
        for pid, raw_json in rows:
            try:
                vec = json.loads(raw_json)
                if isinstance(vec, list):
                    sim = cosine_similarity(query_embedding, [float(x) for x in vec])
                    if sim > 0.0:
                        scored.append((str(pid), sim))
            except Exception:
                continue

        scored.sort(key=lambda item: -item[1])
        return dict(scored[:top_k])

    async def delete_embedding(self, product_id: str) -> bool:
        cleaned = product_id.strip()
        if not cleaned:
            return False
        async with self._session_factory() as db:
            result = await db.execute(
                delete(AiProductEmbeddingModel).where(
                    AiProductEmbeddingModel.product_id == cleaned
                )
            )
            await db.commit()
            return bool(result.rowcount and result.rowcount > 0)

    async def delete_embeddings_not_in(self, active_product_ids: set[str]) -> int:
        async with self._session_factory() as db:
            if active_product_ids:
                stmt = delete(AiProductEmbeddingModel).where(
                    AiProductEmbeddingModel.product_id.notin_(list(active_product_ids))
                )
            else:
                stmt = delete(AiProductEmbeddingModel)
            result = await db.execute(stmt)
            await db.commit()
            return int(result.rowcount or 0)


class InMemoryProductVectorStore(ProductVectorStore):
    def __init__(self) -> None:
        self._records: dict[str, tuple[str, list[float]]] = {}

    async def get_existing_hashes(self, product_ids: list[str]) -> dict[str, str]:
        return {
            pid: self._records[pid][0]
            for pid in product_ids
            if pid in self._records
        }

    async def upsert_embedding(
        self,
        product_id: str,
        content_hash: str,
        searchable_text: str,
        embedding: list[float],
    ) -> None:
        self._records[product_id] = (content_hash, list(embedding))

    async def search_similar(
        self,
        query_embedding: list[float],
        candidate_product_ids: list[str],
        top_k: int = 20,
    ) -> dict[str, float]:
        scored: list[tuple[str, float]] = []
        for pid in candidate_product_ids:
            rec = self._records.get(pid)
            if rec is None:
                continue
            sim = cosine_similarity(query_embedding, rec[1])
            if sim > 0.0:
                scored.append((pid, sim))
        scored.sort(key=lambda item: -item[1])
        return dict(scored[:top_k])

    async def delete_embedding(self, product_id: str) -> bool:
        cleaned = product_id.strip()
        return self._records.pop(cleaned, None) is not None

    async def delete_embeddings_not_in(self, active_product_ids: set[str]) -> int:
        orphans = [pid for pid in self._records if pid not in active_product_ids]
        for pid in orphans:
            self._records.pop(pid, None)
        return len(orphans)


class SemanticSearchService:
    """Indexes product text lazily (with content-hash dedup) and computes semantic similarity scores."""

    def __init__(
        self,
        embedding_service: BaseEmbeddingService,
        vector_store: ProductVectorStore,
        similarity_threshold: float = 0.55,
    ) -> None:
        self._embeddings = embedding_service
        self._store = vector_store
        self._threshold = similarity_threshold

    @property
    def is_enabled(self) -> bool:
        return self._embeddings.is_available

    @property
    def similarity_threshold(self) -> float:
        return self._threshold

    async def sync_products(self, products: list[dict[str, Any]], max_new_embeddings: int = 50) -> dict[str, int]:
        if not self.is_enabled or not products:
            return {"checked": len(products), "embedded": 0, "skipped_cached": 0}

        ids = [str(p.get("id")) for p in products if p.get("id")]
        existing_hashes = await self._store.get_existing_hashes(ids)

        embedded = 0
        skipped = 0
        for product in products:
            pid = str(product.get("id") or "")
            if not pid:
                continue
            searchable = build_product_searchable_text(product)
            chash = compute_content_hash(searchable)
            if existing_hashes.get(pid) == chash:
                skipped += 1
                continue
            if embedded >= max_new_embeddings:
                continue
            vec = await self._embeddings.embed_text(searchable, task_type="RETRIEVAL_DOCUMENT")
            if vec is not None:
                await self._store.upsert_embedding(pid, chash, searchable, vec)
                embedded += 1

        return {"checked": len(ids), "embedded": embedded, "skipped_cached": skipped}

    async def upsert_product(self, product: dict[str, Any]) -> str:
        """Upserts a single product embedding (used by real-time .NET webhook)."""
        if not self.is_enabled:
            return "disabled"
        pid = str(product.get("id") or "").strip()
        if not pid:
            return "invalid"

        searchable = build_product_searchable_text(product)
        chash = compute_content_hash(searchable)
        existing = await self._store.get_existing_hashes([pid])
        if existing.get(pid) == chash:
            return "skipped_cached"

        vec = await self._embeddings.embed_text(searchable, task_type="RETRIEVAL_DOCUMENT")
        if vec is None:
            return "failed"

        await self._store.upsert_embedding(pid, chash, searchable, vec)
        return "embedded"

    async def delete_product(self, product_id: str) -> bool:
        """Removes a deleted product's embedding from pgvector / store."""
        return await self._store.delete_embedding(product_id)

    async def sync_full_catalog(
        self,
        products: list[dict[str, Any]],
        max_new_embeddings: int = 500,
        prune_orphans: bool = True,
    ) -> dict[str, int]:
        """Syncs all catalog products and prunes embeddings of products deleted on Backend."""
        stats = await self.sync_products(products, max_new_embeddings=max_new_embeddings)
        deleted_orphans = 0
        if prune_orphans:
            active_ids = {str(p.get("id")).strip() for p in products if p.get("id")}
            deleted_orphans = await self._store.delete_embeddings_not_in(active_ids)
        return {**stats, "deleted_orphans": deleted_orphans}

    async def score_candidates(
        self,
        query: str,
        products: list[dict[str, Any]],
        max_lazy_index: int = 12,
    ) -> dict[str, float]:
        if not self.is_enabled or not query.strip() or not products:
            return {}

        # Lazily embed up to a small cap of unindexed products so search works out-of-the-box
        await self.sync_products(products, max_new_embeddings=max_lazy_index)

        query_vec = await self._embeddings.embed_text(query.strip(), task_type="RETRIEVAL_QUERY")
        if query_vec is None:
            return {}

        candidate_ids = [str(p.get("id")) for p in products if p.get("id")]
        raw_scores = await self._store.search_similar(query_vec, candidate_ids, top_k=len(candidate_ids))
        return {pid: sim for pid, sim in raw_scores.items() if sim >= self._threshold}
