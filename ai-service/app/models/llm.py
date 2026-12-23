from __future__ import annotations

from enum import Enum
from typing import Any

from pydantic import BaseModel, Field


class LlmMessageRole(str, Enum):
    SYSTEM = "system"
    USER = "user"
    ASSISTANT = "assistant"
    TOOL = "tool"


class LlmToolCall(BaseModel):
    id: str
    name: str
    arguments: dict[str, Any] = Field(default_factory=dict)
    thought_signature: str | None = None


class LlmMessage(BaseModel):
    role: LlmMessageRole
    content: str | None = None
    tool_calls: list[LlmToolCall] = Field(default_factory=list)
    tool_call_id: str | None = None
    tool_name: str | None = None


class LlmToolDefinition(BaseModel):
    name: str
    description: str
    parameters_schema: dict[str, Any] = Field(
        default_factory=lambda: {"type": "object", "properties": {}}
    )


class LlmChatRequest(BaseModel):
    system_prompt: str = ""
    messages: list[LlmMessage] = Field(default_factory=list)
    tools: list[LlmToolDefinition] = Field(default_factory=list)


class LlmChatResponse(BaseModel):
    provider_name: str
    model: str
    text: str | None = None
    tool_calls: list[LlmToolCall] = Field(default_factory=list)
    prompt_tokens: int | None = None
    completion_tokens: int | None = None

    @property
    def has_tool_calls(self) -> bool:
        return len(self.tool_calls) > 0


class LlmFailureKind(str, Enum):
    NONE = "none"
    RATE_LIMITED = "rate_limited"
    QUOTA_EXCEEDED = "quota_exceeded"
    TRANSIENT_ERROR = "transient_error"
    TIMEOUT = "timeout"
    AUTH_ERROR = "auth_error"
    BAD_REQUEST = "bad_request"
    INVALID_RESPONSE = "invalid_response"


class LlmProviderCallResult(BaseModel):
    is_success: bool
    response: LlmChatResponse | None = None
    failure_kind: LlmFailureKind = LlmFailureKind.NONE
    status_code: int | None = None
    error_message: str | None = None

    @property
    def should_fallback(self) -> bool:
        return self.failure_kind in {
            LlmFailureKind.RATE_LIMITED,
            LlmFailureKind.QUOTA_EXCEEDED,
            LlmFailureKind.TRANSIENT_ERROR,
            LlmFailureKind.TIMEOUT,
            LlmFailureKind.AUTH_ERROR,
            LlmFailureKind.BAD_REQUEST,
            LlmFailureKind.INVALID_RESPONSE,
        }

    @property
    def should_trigger_cooldown(self) -> bool:
        return self.failure_kind in {
            LlmFailureKind.RATE_LIMITED,
            LlmFailureKind.QUOTA_EXCEEDED,
            LlmFailureKind.AUTH_ERROR,
        }

    @classmethod
    def ok(cls, response: LlmChatResponse) -> LlmProviderCallResult:
        return cls(is_success=True, response=response, failure_kind=LlmFailureKind.NONE)

    @classmethod
    def fail(
        cls,
        failure_kind: LlmFailureKind,
        error_message: str,
        status_code: int | None = None,
    ) -> LlmProviderCallResult:
        return cls(
            is_success=False,
            failure_kind=failure_kind,
            error_message=error_message,
            status_code=status_code,
        )
