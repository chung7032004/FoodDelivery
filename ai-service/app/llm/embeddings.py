from __future__ import annotations

import logging
import math
from abc import ABC, abstractmethod

import httpx

from app.core.config import Settings

logger = logging.getLogger(__name__)


def cosine_similarity(vec_a: list[float], vec_b: list[float]) -> float:
    if not vec_a or not vec_b or len(vec_a) != len(vec_b):
        return 0.0
    dot = sum(a * b for a, b in zip(vec_a, vec_b))
    norm_a = math.sqrt(sum(a * a for a in vec_a))
    norm_b = math.sqrt(sum(b * b for b in vec_b))
    if norm_a == 0.0 or norm_b == 0.0:
        return 0.0
    return dot / (norm_a * norm_b)


class BaseEmbeddingService(ABC):
    @property
    @abstractmethod
    def is_available(self) -> bool:
        raise NotImplementedError

    @abstractmethod
    async def embed_text(self, text: str, task_type: str = "RETRIEVAL_QUERY") -> list[float] | None:
        raise NotImplementedError


class MultiProviderEmbeddingService(BaseEmbeddingService):
    """Generates normalized dense embeddings via Gemini primary with OpenAI fallback."""

    def __init__(self, settings: Settings, http_client: httpx.AsyncClient) -> None:
        self._settings = settings
        self._http_client = http_client

    @property
    def is_available(self) -> bool:
        if not self._settings.semantic_search_enabled:
            return False
        has_gemini = self._settings.gemini_enabled and bool(self._settings.gemini_api_key.strip())
        has_openai = self._settings.openai_enabled and bool(self._settings.openai_api_key.strip())
        return has_gemini or has_openai

    async def embed_text(self, text: str, task_type: str = "RETRIEVAL_QUERY") -> list[float] | None:
        cleaned = text.strip()
        if not cleaned or not self.is_available:
            return None

        if self._settings.gemini_enabled and self._settings.gemini_api_key.strip():
            vec = await self._embed_gemini(cleaned, task_type=task_type)
            if vec is not None:
                return vec

        if self._settings.openai_enabled and self._settings.openai_api_key.strip():
            vec = await self._embed_openai(cleaned)
            if vec is not None:
                return vec

        return None

    async def _embed_gemini(self, text: str, task_type: str) -> list[float] | None:
        base_url = self._settings.gemini_base_url.rstrip("/")
        model = self._settings.gemini_embedding_model
        endpoint = f"{base_url}/models/{model}:embedContent"
        payload = {
            "content": {"parts": [{"text": text}]},
            "taskType": task_type,
            "outputDimensionality": self._settings.embedding_dimensions,
        }
        try:
            resp = await self._http_client.post(
                endpoint,
                json=payload,
                headers={"x-goog-api-key": self._settings.gemini_api_key},
                timeout=15.0,
            )
            if resp.status_code >= 400:
                logger.warning("Gemini embedding failed with HTTP %s: %s", resp.status_code, resp.text[:200])
                return None
            data = resp.json()
            values = data.get("embedding", {}).get("values")
            if isinstance(values, list) and values:
                return [float(v) for v in values]
        except Exception as exc:
            logger.warning("Gemini embedding error: %s", exc)
        return None

    async def _embed_openai(self, text: str) -> list[float] | None:
        base_url = self._settings.openai_base_url.rstrip("/")
        endpoint = f"{base_url}/embeddings"
        payload = {
            "model": self._settings.openai_embedding_model,
            "input": text,
            "dimensions": self._settings.embedding_dimensions,
        }
        try:
            resp = await self._http_client.post(
                endpoint,
                json=payload,
                headers={"Authorization": f"Bearer {self._settings.openai_api_key}"},
                timeout=15.0,
            )
            if resp.status_code >= 400:
                logger.warning("OpenAI embedding failed with HTTP %s: %s", resp.status_code, resp.text[:200])
                return None
            data = resp.json()
            items = data.get("data") or []
            if items and isinstance(items[0].get("embedding"), list):
                return [float(v) for v in items[0]["embedding"]]
        except Exception as exc:
            logger.warning("OpenAI embedding error: %s", exc)
        return None
