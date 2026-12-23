from __future__ import annotations

import logging
import time
from typing import Callable, Iterable

from app.core.config import AiProviderConfig, Settings
from app.llm.base import BaseLlmProvider
from app.models.llm import (
    LlmChatRequest,
    LlmChatResponse,
    LlmFailureKind,
    LlmProviderCallResult,
)

logger = logging.getLogger(__name__)


class LlmRouterError(Exception):
    def __init__(self, error_code: str, message: str, status_code: int = 503) -> None:
        super().__init__(message)
        self.error_code = error_code
        self.message = message
        self.status_code = status_code


class LlmRouterService:
    def __init__(
        self,
        settings: Settings,
        providers: Iterable[BaseLlmProvider],
        clock: Callable[[], float] | None = None,
    ) -> None:
        self._settings = settings
        self._providers_by_kind = {p.kind.lower(): p for p in providers}
        self._clock = clock or time.monotonic
        self._cooldown_until: dict[str, float] = {}

    def list_active_provider_names(self) -> list[dict[str, object]]:
        return [
            {
                "name": p.name,
                "kind": p.kind,
                "model": p.model,
                "priority": p.priority,
                "in_cooldown": self._is_in_cooldown(p),
            }
            for p in self._get_configured_providers()
        ]

    async def complete(self, request: LlmChatRequest) -> LlmChatResponse:
        configured = self._get_configured_providers()
        if not configured:
            raise LlmRouterError(
                "AI_NOT_CONFIGURED",
                "Trợ lý AI chưa được cấu hình nhà cung cấp mô hình.",
                status_code=503,
            )

        healthy = [p for p in configured if not self._is_in_cooldown(p)]
        candidates = healthy if healthy else configured

        attempted = 0
        all_rate_limited = True
        last_error: str | None = None

        for provider_cfg in candidates:
            provider = self._providers_by_kind.get(provider_cfg.kind.lower())
            if provider is None:
                logger.warning(
                    "AI provider %s has unsupported kind %s; skipping.",
                    provider_cfg.name,
                    provider_cfg.kind,
                )
                continue

            attempted += 1
            effective_cfg = provider_cfg.model_copy(
                update={
                    "timeout_seconds": provider_cfg.timeout_seconds
                    or self._settings.ai_default_timeout_seconds
                }
            )

            try:
                call_result = await provider.complete(effective_cfg, request)
            except Exception as exc:  # pragma: no cover - defensive fallback
                call_result = LlmProviderCallResult.fail(
                    LlmFailureKind.TRANSIENT_ERROR,
                    f"Unexpected error calling {effective_cfg.name}: {exc}",
                )

            if call_result.is_success and call_result.response is not None:
                return call_result.response

            last_error = call_result.error_message
            if call_result.failure_kind not in {
                LlmFailureKind.RATE_LIMITED,
                LlmFailureKind.QUOTA_EXCEEDED,
            }:
                all_rate_limited = False

            logger.warning(
                "AI provider %s (%s) failed with %s (HTTP %s): %s",
                effective_cfg.name,
                effective_cfg.model,
                call_result.failure_kind.value,
                call_result.status_code,
                call_result.error_message,
            )

            if (
                call_result.should_trigger_cooldown
                and self._settings.ai_cooldown_seconds_on_rate_limit > 0
            ):
                self._mark_cooldown(provider_cfg)

            if not call_result.should_fallback:
                raise LlmRouterError(
                    "AI_REQUEST_FAILED",
                    "Không thể xử lý yêu cầu AI ở thời điểm hiện tại.",
                    status_code=502,
                )

        if attempted > 0 and all_rate_limited:
            raise LlmRouterError(
                "AI_RATE_LIMITED",
                "Trợ lý AI đang quá tải, vui lòng thử lại sau ít phút.",
                status_code=429,
            )

        raise LlmRouterError(
            "AI_UNAVAILABLE",
            f"Trợ lý AI tạm thời không khả dụng. {last_error or ''}".strip(),
            status_code=503,
        )

    def _get_configured_providers(self) -> list[AiProviderConfig]:
        return [
            p
            for p in self._settings.get_providers()
            if p.enabled and p.api_key.strip() and p.model.strip() and p.kind.strip()
        ]

    @staticmethod
    def _cooldown_key(config: AiProviderConfig) -> str:
        return f"{config.name}:{config.kind}:{config.model}"

    def _is_in_cooldown(self, config: AiProviderConfig) -> bool:
        key = self._cooldown_key(config)
        until = self._cooldown_until.get(key)
        if until is None:
            return False
        if self._clock() >= until:
            self._cooldown_until.pop(key, None)
            return False
        return True

    def _mark_cooldown(self, config: AiProviderConfig) -> None:
        key = self._cooldown_key(config)
        self._cooldown_until[key] = (
            self._clock() + self._settings.ai_cooldown_seconds_on_rate_limit
        )
