from __future__ import annotations

import asyncio
import logging
from datetime import datetime, timezone
from typing import Any

from app.clients.backend_client import BackendClient
from app.core.config import Settings
from app.db.vector_store import SemanticSearchService

logger = logging.getLogger(__name__)


class EmbeddingSyncCoordinator:
    """Coordinates paginated full-catalog pgvector sync, orphan cleanup, and periodic background execution."""

    def __init__(
        self,
        settings: Settings,
        backend_client: BackendClient,
        semantic_search: SemanticSearchService,
    ) -> None:
        self._settings = settings
        self._backend = backend_client
        self._semantic = semantic_search
        self._lock = asyncio.Lock()
        self._task: asyncio.Task[None] | None = None
        self.last_sync_at: str | None = None
        self.last_sync_stats: dict[str, int] | None = None
        self.last_sync_error: str | None = None

    @property
    def is_running(self) -> bool:
        return self._lock.locked()

    @property
    def background_loop_active(self) -> bool:
        return self._task is not None and not self._task.done()

    def get_status(self) -> dict[str, Any]:
        return {
            "background_enabled": (
                self._settings.embedding_background_sync_enabled
                and self._settings.embedding_sync_interval_minutes > 0
                and self._semantic.is_enabled
            ),
            "background_loop_active": self.background_loop_active,
            "interval_minutes": self._settings.embedding_sync_interval_minutes,
            "is_running": self.is_running,
            "last_sync_at": self.last_sync_at,
            "last_sync_stats": self.last_sync_stats,
            "last_sync_error": self.last_sync_error,
        }

    async def run_full_sync(
        self,
        max_new_embeddings: int | None = None,
        prune_orphans: bool = True,
        restaurant_id: str | None = None,
    ) -> dict[str, int]:
        if not self._semantic.is_enabled:
            return {"checked": 0, "embedded": 0, "skipped_cached": 0, "deleted_orphans": 0}

        batch_limit = (
            max_new_embeddings
            if max_new_embeddings is not None
            else self._settings.embedding_sync_batch_limit
        )
        # Only prune global orphans when scanning the whole catalog (not filtered to 1 restaurant).
        effective_prune = prune_orphans and not restaurant_id

        async with self._lock:
            try:
                products = await self._backend.list_all_products(
                    page_size=100,
                    restaurant_id=restaurant_id,
                )
                stats = await self._semantic.sync_full_catalog(
                    products=products,
                    max_new_embeddings=max(1, batch_limit),
                    prune_orphans=effective_prune,
                )
                self.last_sync_at = datetime.now(timezone.utc).isoformat()
                self.last_sync_stats = stats
                self.last_sync_error = None
                logger.info(
                    "Embedding catalog sync finished: checked=%d embedded=%d skipped_cached=%d deleted_orphans=%d",
                    stats["checked"],
                    stats["embedded"],
                    stats["skipped_cached"],
                    stats["deleted_orphans"],
                )
                return stats
            except Exception as exc:
                self.last_sync_error = str(exc)
                logger.warning("Embedding catalog sync failed: %s", exc)
                raise

    def start_background_loop(self) -> None:
        if not self._settings.embedding_background_sync_enabled:
            return
        if self._settings.embedding_sync_interval_minutes <= 0:
            return
        if not self._semantic.is_enabled:
            logger.info("Embedding background sync skipped: embedding provider not configured.")
            return
        if self._task is not None and not self._task.done():
            return

        self._task = asyncio.create_task(self._periodic_loop(), name="embedding-background-sync")
        logger.info(
            "Embedding background sync scheduled (startup_delay=%ds, interval=%dm).",
            self._settings.embedding_sync_startup_delay_seconds,
            self._settings.embedding_sync_interval_minutes,
        )

    async def stop_background_loop(self) -> None:
        if self._task is None:
            return
        self._task.cancel()
        try:
            await self._task
        except asyncio.CancelledError:
            pass
        self._task = None

    async def _periodic_loop(self) -> None:
        startup_delay = max(0, self._settings.embedding_sync_startup_delay_seconds)
        interval_seconds = max(60, self._settings.embedding_sync_interval_minutes * 60)

        try:
            if startup_delay > 0:
                await asyncio.sleep(startup_delay)

            while True:
                try:
                    await self.run_full_sync(prune_orphans=True)
                except asyncio.CancelledError:
                    raise
                except Exception:
                    # Already logged inside run_full_sync; keep loop alive for next cycle.
                    pass

                await asyncio.sleep(interval_seconds)
        except asyncio.CancelledError:
            logger.info("Embedding background sync loop stopped.")
            raise
