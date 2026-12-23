from __future__ import annotations

import json
import httpx
import pytest

from app.core.config import AiProviderConfig, Settings
from app.llm.gemini_provider import GeminiLlmProvider
from app.llm.openai_provider import OpenAiCompatibleLlmProvider
from app.llm.router import LlmRouterError, LlmRouterService
from app.models.llm import (
    LlmChatRequest,
    LlmMessage,
    LlmMessageRole,
    LlmToolDefinition,
)


@pytest.mark.asyncio
async def test_gemini_provider_parses_tool_calls_and_groups_tool_responses():
    captured_headers: dict[str, str] = {}
    captured_body: dict = {}

    def handler(request: httpx.Request) -> httpx.Response:
        nonlocal captured_headers, captured_body
        captured_headers = dict(request.headers)
        captured_body = json.loads(request.content.decode("utf-8"))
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
                                        "name": "search_products",
                                        "args": {"keyword": "cơm sườn", "maxPrice": 60000},
                                    }
                                }
                            ],
                        }
                    }
                ],
                "usageMetadata": {
                    "promptTokenCount": 120,
                    "candidatesTokenCount": 35,
                },
            },
        )

    async with httpx.AsyncClient(transport=httpx.MockTransport(handler)) as client:
        provider = GeminiLlmProvider(client)
        cfg = AiProviderConfig(
            name="GeminiPrimary",
            kind="Gemini",
            base_url="https://generativelanguage.googleapis.com/v1beta",
            api_key="test-gemini-key",
            model="gemini-2.5-flash",
        )
        req = LlmChatRequest(
            system_prompt="Bạn là trợ lý đặt đồ ăn.",
            messages=[
                LlmMessage(role=LlmMessageRole.USER, content="Tìm cơm sườn dưới 60k"),
                LlmMessage(
                    role=LlmMessageRole.TOOL,
                    tool_name="tool_a",
                    content='{"ok": true}',
                ),
                LlmMessage(
                    role=LlmMessageRole.TOOL,
                    tool_name="tool_b",
                    content='[1, 2]',
                ),
            ],
            tools=[
                LlmToolDefinition(
                    name="search_products",
                    description="Tìm món ăn",
                    parameters_schema={
                        "type": "object",
                        "properties": {"keyword": {"type": "string"}},
                    },
                )
            ],
        )

        result = await provider.complete(cfg, req)

    assert result.is_success is True
    assert result.response is not None
    assert result.response.has_tool_calls is True
    assert len(result.response.tool_calls) == 1
    assert result.response.tool_calls[0].name == "search_products"
    assert result.response.tool_calls[0].arguments["keyword"] == "cơm sườn"
    assert result.response.prompt_tokens == 120
    assert result.response.completion_tokens == 35

    assert captured_headers.get("x-goog-api-key") == "test-gemini-key"
    assert "system_instruction" in captured_body
    assert "function_declarations" in captured_body["tools"][0]
    # Consecutive tool messages should be grouped into a single user turn with 2 functionResponse parts
    assert len(captured_body["contents"]) == 2
    assert len(captured_body["contents"][1]["parts"]) == 2
    assert captured_body["contents"][1]["parts"][1]["functionResponse"]["response"] == {"result": [1, 2]}


@pytest.mark.asyncio
async def test_openai_compatible_provider_parses_tool_calls_and_bearer_auth():
    captured_auth: str | None = None

    def handler(request: httpx.Request) -> httpx.Response:
        nonlocal captured_auth
        captured_auth = request.headers.get("authorization")
        return httpx.Response(
            200,
            json={
                "choices": [
                    {
                        "message": {
                            "role": "assistant",
                            "content": None,
                            "tool_calls": [
                                {
                                    "id": "call_abc123",
                                    "type": "function",
                                    "function": {
                                        "name": "get_user_addresses",
                                        "arguments": "{}",
                                    },
                                }
                            ],
                        }
                    }
                ],
                "usage": {"prompt_tokens": 90, "completion_tokens": 18},
            },
        )

    async with httpx.AsyncClient(transport=httpx.MockTransport(handler)) as client:
        provider = OpenAiCompatibleLlmProvider(client)
        cfg = AiProviderConfig(
            name="GroqFallback",
            kind="OpenAiCompatible",
            base_url="https://api.groq.com/openai/v1",
            api_key="test-groq-key",
            model="llama-3.3-70b-versatile",
        )
        result = await provider.complete(
            cfg,
            LlmChatRequest(
                system_prompt="Trợ lý đặt món",
                messages=[LlmMessage(role=LlmMessageRole.USER, content="Đặt cơm về nhà")],
            ),
        )

    assert result.is_success is True
    assert result.response is not None
    assert len(result.response.tool_calls) == 1
    assert result.response.tool_calls[0].id == "call_abc123"
    assert result.response.tool_calls[0].name == "get_user_addresses"
    assert captured_auth == "Bearer test-groq-key"


@pytest.mark.asyncio
async def test_router_falls_back_from_gemini_429_to_groq_and_respects_cooldown():
    gemini_calls = 0
    groq_calls = 0
    now = 1000.0

    def handler(request: httpx.Request) -> httpx.Response:
        nonlocal gemini_calls, groq_calls
        if "generativelanguage.googleapis.com" in str(request.url):
            gemini_calls += 1
            return httpx.Response(
                429,
                json={"error": {"code": 429, "status": "RESOURCE_EXHAUSTED", "message": "Quota exceeded"}},
            )
        groq_calls += 1
        return httpx.Response(
            200,
            json={
                "choices": [
                    {
                        "message": {
                            "role": "assistant",
                            "content": "Mình gợi ý 2 phần cơm sườn nhé!",
                        }
                    }
                ]
            },
        )

    settings = Settings(
        _env_file=None,
        gemini_api_key="gemini-key",
        groq_api_key="groq-key",
        openai_enabled=False,
        ai_cooldown_seconds_on_rate_limit=60,
    )

    async with httpx.AsyncClient(transport=httpx.MockTransport(handler)) as client:
        router = LlmRouterService(
            settings=settings,
            providers=[GeminiLlmProvider(client), OpenAiCompatibleLlmProvider(client)],
            clock=lambda: now,
        )
        req = LlmChatRequest(messages=[LlmMessage(role=LlmMessageRole.USER, content="Gợi ý cơm trưa")])

        first = await router.complete(req)
        second = await router.complete(req)

    assert first.provider_name == "GroqFallback"
    assert "cơm sườn" in (first.text or "")
    assert second.provider_name == "GroqFallback"
    assert gemini_calls == 1
    assert groq_calls == 2


@pytest.mark.asyncio
async def test_router_raises_503_when_unconfigured_and_429_when_all_rate_limited():
    empty_settings = Settings(
        _env_file=None,
        gemini_api_key="",
        groq_api_key="",
        openai_api_key="",
    )
    empty_router = LlmRouterService(settings=empty_settings, providers=[])
    with pytest.raises(LlmRouterError) as exc_info:
        await empty_router.complete(LlmChatRequest())
    assert exc_info.value.status_code == 503
    assert exc_info.value.error_code == "AI_NOT_CONFIGURED"

    def rate_limit_handler(_: httpx.Request) -> httpx.Response:
        return httpx.Response(429, json={"error": "rate limit"})

    limited_settings = Settings(
        _env_file=None,
        gemini_api_key="k1",
        groq_api_key="k2",
        openai_enabled=False,
    )
    async with httpx.AsyncClient(transport=httpx.MockTransport(rate_limit_handler)) as client:
        limited_router = LlmRouterService(
            settings=limited_settings,
            providers=[GeminiLlmProvider(client), OpenAiCompatibleLlmProvider(client)],
        )
        with pytest.raises(LlmRouterError) as exc_429:
            await limited_router.complete(
                LlmChatRequest(messages=[LlmMessage(role=LlmMessageRole.USER, content="Hi")])
            )
    assert exc_429.value.status_code == 429
    assert exc_429.value.error_code == "AI_RATE_LIMITED"


@pytest.mark.asyncio
async def test_gemini_provider_omits_empty_tool_parameters_and_preserves_thought_signature():
    captured_bodies: list[dict] = []

    def handler(request: httpx.Request) -> httpx.Response:
        captured_bodies.append(json.loads(request.content.decode("utf-8")))
        return httpx.Response(
            200,
            json={
                "candidates": [
                    {
                        "content": {
                            "role": "model",
                            "parts": [
                                {"text": "internal thought", "thought": True},
                                {
                                    "functionCall": {"name": "get_user_addresses", "args": {}},
                                    "thoughtSignature": "sig-xyz-123",
                                },
                            ],
                        }
                    }
                ]
            },
        )

    async with httpx.AsyncClient(transport=httpx.MockTransport(handler)) as client:
        provider = GeminiLlmProvider(client)
        cfg = AiProviderConfig(
            name="GeminiPrimary",
            kind="Gemini",
            base_url="https://generativelanguage.googleapis.com/v1beta",
            api_key="test-key",
            model="gemini-2.5-flash",
        )
        req1 = LlmChatRequest(
            messages=[LlmMessage(role=LlmMessageRole.USER, content="Đặt về nhà")],
            tools=[
                LlmToolDefinition(
                    name="get_user_addresses",
                    description="Lấy địa chỉ",
                    parameters_schema={"type": "object", "properties": {}},
                )
            ],
        )
        res1 = await provider.complete(cfg, req1)

        assert res1.is_success is True
        assert res1.response is not None
        assert res1.response.text is None  # thought text excluded
        assert res1.response.tool_calls[0].thought_signature == "sig-xyz-123"
        # Empty parameters schema omitted for Gemini v1beta compatibility
        assert "parameters" not in captured_bodies[0]["tools"][0]["function_declarations"][0]

        # Round 2 sends back assistant tool call with thoughtSignature preserved
        req2 = LlmChatRequest(
            messages=[
                LlmMessage(role=LlmMessageRole.USER, content="Đặt về nhà"),
                LlmMessage(role=LlmMessageRole.ASSISTANT, tool_calls=res1.response.tool_calls),
                LlmMessage(role=LlmMessageRole.TOOL, tool_name="get_user_addresses", content='{"addresses":[]}'),
            ]
        )
        await provider.complete(cfg, req2)
        assert captured_bodies[1]["contents"][1]["parts"][0]["thoughtSignature"] == "sig-xyz-123"
