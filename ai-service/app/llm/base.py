from __future__ import annotations

from abc import ABC, abstractmethod

from app.core.config import AiProviderConfig
from app.models.llm import LlmChatRequest, LlmProviderCallResult


class BaseLlmProvider(ABC):
    kind: str

    @abstractmethod
    async def complete(
        self,
        config: AiProviderConfig,
        request: LlmChatRequest,
    ) -> LlmProviderCallResult:
        raise NotImplementedError
