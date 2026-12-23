from __future__ import annotations

import json
import uuid
from typing import Any

import httpx

from app.core.config import AiProviderConfig
from app.llm.base import BaseLlmProvider
from app.models.llm import (
    LlmChatRequest,
    LlmChatResponse,
    LlmFailureKind,
    LlmMessageRole,
    LlmProviderCallResult,
    LlmToolCall,
)

DEFAULT_OPENAI_BASE_URL = "https://api.openai.com/v1"


class OpenAiCompatibleLlmProvider(BaseLlmProvider):
    """Supports Groq, OpenAI, OpenRouter, and any OpenAI Chat Completions API."""

    kind = "OpenAiCompatible"

    def __init__(self, http_client: httpx.AsyncClient) -> None:
        self._http_client = http_client

    async def complete(
        self,
        config: AiProviderConfig,
        request: LlmChatRequest,
    ) -> LlmProviderCallResult:
        base_url = (config.base_url or DEFAULT_OPENAI_BASE_URL).rstrip("/")
        endpoint = f"{base_url}/chat/completions"
        payload = self._build_payload(config, request)

        try:
            response = await self._http_client.post(
                endpoint,
                json=payload,
                headers={"Authorization": f"Bearer {config.api_key}"},
                timeout=config.timeout_seconds,
            )
        except httpx.TimeoutException:
            return LlmProviderCallResult.fail(
                LlmFailureKind.TIMEOUT,
                f"{config.name} request timed out.",
            )
        except httpx.HTTPError as exc:
            return LlmProviderCallResult.fail(
                LlmFailureKind.TRANSIENT_ERROR,
                f"{config.name} network error: {exc}",
            )

        if response.status_code >= 400:
            return self._classify_http_error(config.name, response.status_code, response.text)

        return self._parse_success(config, response.text)

    @staticmethod
    def _build_payload(config: AiProviderConfig, request: LlmChatRequest) -> dict[str, Any]:
        messages: list[dict[str, Any]] = []

        if request.system_prompt.strip():
            messages.append({"role": "system", "content": request.system_prompt})

        for msg in request.messages:
            if msg.role == LlmMessageRole.SYSTEM:
                if msg.content:
                    messages.append({"role": "system", "content": msg.content})
            elif msg.role == LlmMessageRole.USER:
                messages.append({"role": "user", "content": msg.content or ""})
            elif msg.role == LlmMessageRole.ASSISTANT:
                item: dict[str, Any] = {"role": "assistant", "content": msg.content}
                if msg.tool_calls:
                    item["tool_calls"] = [
                        {
                            "id": call.id,
                            "type": "function",
                            "function": {
                                "name": call.name,
                                "arguments": json.dumps(call.arguments or {}, ensure_ascii=False),
                            },
                        }
                        for call in msg.tool_calls
                    ]
                messages.append(item)
            elif msg.role == LlmMessageRole.TOOL:
                tool_msg: dict[str, Any] = {
                    "role": "tool",
                    "tool_call_id": msg.tool_call_id or "",
                    "content": msg.content or "{}",
                }
                if msg.tool_name:
                    tool_msg["name"] = msg.tool_name
                messages.append(tool_msg)

        payload: dict[str, Any] = {
            "model": config.model,
            "temperature": config.temperature,
            "messages": messages,
        }

        if request.tools:
            payload["tools"] = [
                {
                    "type": "function",
                    "function": {
                        "name": tool.name,
                        "description": tool.description,
                        "parameters": tool.parameters_schema,
                    },
                }
                for tool in request.tools
            ]
            payload["tool_choice"] = "auto"

        return payload

    @staticmethod
    def _parse_success(config: AiProviderConfig, raw_body: str) -> LlmProviderCallResult:
        try:
            data = json.loads(raw_body)
        except json.JSONDecodeError as exc:
            return LlmProviderCallResult.fail(
                LlmFailureKind.INVALID_RESPONSE,
                f"Failed to parse {config.name} JSON: {exc}",
            )

        choices = data.get("choices")
        if not isinstance(choices, list) or not choices:
            return LlmProviderCallResult.fail(
                LlmFailureKind.INVALID_RESPONSE,
                f"{config.name} returned no choices.",
            )

        message = choices[0].get("message") or {}
        content = message.get("content")
        text = content if isinstance(content, str) and content.strip() else None

        tool_calls: list[LlmToolCall] = []
        raw_calls = message.get("tool_calls") or []
        for call in raw_calls:
            if not isinstance(call, dict):
                continue
            fn = call.get("function") or {}
            name = fn.get("name")
            if not name:
                continue

            raw_args = fn.get("arguments")
            if isinstance(raw_args, str):
                try:
                    parsed_args = json.loads(raw_args)
                except json.JSONDecodeError:
                    parsed_args = {}
            elif isinstance(raw_args, dict):
                parsed_args = raw_args
            else:
                parsed_args = {}

            tool_calls.append(
                LlmToolCall(
                    id=str(call.get("id") or f"call_{uuid.uuid4().hex}"),
                    name=str(name),
                    arguments=parsed_args if isinstance(parsed_args, dict) else {},
                )
            )

        usage = data.get("usage") or {}
        return LlmProviderCallResult.ok(
            LlmChatResponse(
                provider_name=config.name,
                model=config.model,
                text=text,
                tool_calls=tool_calls,
                prompt_tokens=usage.get("prompt_tokens"),
                completion_tokens=usage.get("completion_tokens"),
            )
        )

    @staticmethod
    def _classify_http_error(provider_name: str, status_code: int, raw_body: str) -> LlmProviderCallResult:
        summary = (raw_body or "")[:300]
        lowered = summary.lower()
        if status_code == 429:
            is_quota = "insufficient_quota" in lowered or "quota" in lowered
            return LlmProviderCallResult.fail(
                LlmFailureKind.QUOTA_EXCEEDED if is_quota else LlmFailureKind.RATE_LIMITED,
                f"{provider_name} returned {status_code}: {summary}",
                status_code=status_code,
            )
        if status_code in (401, 403):
            return LlmProviderCallResult.fail(
                LlmFailureKind.AUTH_ERROR,
                f"{provider_name} auth error {status_code}: {summary}",
                status_code=status_code,
            )
        if status_code >= 500 or status_code == 408:
            return LlmProviderCallResult.fail(
                LlmFailureKind.TRANSIENT_ERROR,
                f"{provider_name} server error {status_code}: {summary}",
                status_code=status_code,
            )
        return LlmProviderCallResult.fail(
            LlmFailureKind.BAD_REQUEST,
            f"{provider_name} request error {status_code}: {summary}",
            status_code=status_code,
        )
