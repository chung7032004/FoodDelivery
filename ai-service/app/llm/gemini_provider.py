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
    LlmMessage,
    LlmMessageRole,
    LlmProviderCallResult,
    LlmToolCall,
)

DEFAULT_GEMINI_BASE_URL = "https://generativelanguage.googleapis.com/v1beta"


class GeminiLlmProvider(BaseLlmProvider):
    kind = "Gemini"

    def __init__(self, http_client: httpx.AsyncClient) -> None:
        self._http_client = http_client

    async def complete(
        self,
        config: AiProviderConfig,
        request: LlmChatRequest,
    ) -> LlmProviderCallResult:
        base_url = (config.base_url or DEFAULT_GEMINI_BASE_URL).rstrip("/")
        endpoint = f"{base_url}/models/{config.model}:generateContent"
        payload = self._build_payload(config, request)

        try:
            response = await self._http_client.post(
                endpoint,
                json=payload,
                headers={"x-goog-api-key": config.api_key},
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

    @classmethod
    def _build_payload(cls, config: AiProviderConfig, request: LlmChatRequest) -> dict[str, Any]:
        root: dict[str, Any] = {}

        if request.system_prompt.strip():
            root["system_instruction"] = {
                "parts": [{"text": request.system_prompt}]
            }

        contents: list[dict[str, Any]] = []
        messages = request.messages
        idx = 0
        while idx < len(messages):
            msg = messages[idx]
            if msg.role == LlmMessageRole.SYSTEM:
                idx += 1
                continue

            if msg.role == LlmMessageRole.TOOL:
                # Gemini requires consecutive function responses in the same turn to be grouped in one user message.
                tool_parts: list[dict[str, Any]] = []
                while idx < len(messages) and messages[idx].role == LlmMessageRole.TOOL:
                    tool_parts.append(cls._build_function_response_part(messages[idx]))
                    idx += 1
                contents.append({"role": "user", "parts": tool_parts})
                continue

            parts: list[dict[str, Any]] = []
            if msg.content:
                parts.append({"text": msg.content})

            if msg.role == LlmMessageRole.ASSISTANT and msg.tool_calls:
                for call in msg.tool_calls:
                    fn_part: dict[str, Any] = {
                        "functionCall": {
                            "name": call.name,
                            "args": call.arguments or {},
                        }
                    }
                    if call.thought_signature:
                        fn_part["thoughtSignature"] = call.thought_signature
                    parts.append(fn_part)

            if parts:
                contents.append(
                    {
                        "role": "model" if msg.role == LlmMessageRole.ASSISTANT else "user",
                        "parts": parts,
                    }
                )
            idx += 1

        root["contents"] = contents

        if request.tools:
            declarations: list[dict[str, Any]] = []
            for tool in request.tools:
                decl: dict[str, Any] = {
                    "name": tool.name,
                    "description": tool.description,
                }
                schema = tool.parameters_schema or {}
                props = schema.get("properties") if isinstance(schema, dict) else None
                # Gemini v1beta rejects OBJECT parameter schemas with empty properties.
                if isinstance(props, dict) and len(props) > 0:
                    decl["parameters"] = schema
                declarations.append(decl)

            root["tools"] = [{"function_declarations": declarations}]

        root["generationConfig"] = {"temperature": config.temperature}
        return root

    @staticmethod
    def _build_function_response_part(msg: LlmMessage) -> dict[str, Any]:
        raw = msg.content or "{}"
        try:
            parsed = json.loads(raw)
        except json.JSONDecodeError:
            parsed = raw

        response_obj = parsed if isinstance(parsed, dict) else {"result": parsed}
        return {
            "functionResponse": {
                "name": msg.tool_name or "tool",
                "response": response_obj,
            }
        }

    @staticmethod
    def _parse_success(config: AiProviderConfig, raw_body: str) -> LlmProviderCallResult:
        try:
            data = json.loads(raw_body)
        except json.JSONDecodeError as exc:
            return LlmProviderCallResult.fail(
                LlmFailureKind.INVALID_RESPONSE,
                f"Failed to parse {config.name} JSON: {exc}",
            )

        candidates = data.get("candidates")
        if not isinstance(candidates, list) or not candidates:
            return LlmProviderCallResult.fail(
                LlmFailureKind.INVALID_RESPONSE,
                f"{config.name} returned no candidates.",
            )

        parts = candidates[0].get("content", {}).get("parts", [])
        text_chunks: list[str] = []
        tool_calls: list[LlmToolCall] = []

        for part in parts:
            if not isinstance(part, dict):
                continue
            if isinstance(part.get("text"), str) and part["text"] and not part.get("thought"):
                text_chunks.append(part["text"])
            fn_call = part.get("functionCall")
            if isinstance(fn_call, dict) and fn_call.get("name"):
                args = fn_call.get("args")
                thought_sig = part.get("thoughtSignature") or part.get("thought_signature")
                tool_calls.append(
                    LlmToolCall(
                        id=f"gemini_{uuid.uuid4().hex}",
                        name=str(fn_call["name"]),
                        arguments=args if isinstance(args, dict) else {},
                        thought_signature=str(thought_sig) if thought_sig else None,
                    )
                )

        usage = data.get("usageMetadata") or {}
        return LlmProviderCallResult.ok(
            LlmChatResponse(
                provider_name=config.name,
                model=config.model,
                text="".join(text_chunks) if text_chunks else None,
                tool_calls=tool_calls,
                prompt_tokens=usage.get("promptTokenCount"),
                completion_tokens=usage.get("candidatesTokenCount"),
            )
        )

    @staticmethod
    def _classify_http_error(provider_name: str, status_code: int, raw_body: str) -> LlmProviderCallResult:
        summary = (raw_body or "")[:300]
        lowered = summary.lower()
        if status_code == 429:
            is_quota = "quota" in lowered or "resource_exhausted" in lowered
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
