from __future__ import annotations

from datetime import datetime
from typing import Literal

from pydantic import BaseModel, Field

from app.models.ordering import OrderDraft, SuggestedProduct


class AiChatRequest(BaseModel):
    session_id: str | None = None
    message: str = Field(min_length=1, max_length=2000)


class AiChatResponse(BaseModel):
    session_id: str
    reply_text: str
    provider_name: str
    model: str
    suggested_products: list[SuggestedProduct] = Field(default_factory=list)
    order_draft: OrderDraft | None = None
    warnings: list[str] = Field(default_factory=list)
    quick_replies: list[str] = Field(default_factory=list)


class ChatMessageDto(BaseModel):
    id: str
    role: Literal["user", "assistant"]
    content: str
    provider_name: str | None = None
    model_name: str | None = None
    suggested_products: list[SuggestedProduct] = Field(default_factory=list)
    order_draft: OrderDraft | None = None
    warnings: list[str] = Field(default_factory=list)
    created_at: datetime


class ChatSessionSummaryDto(BaseModel):
    id: str
    title: str
    has_active_draft: bool = False
    created_at: datetime
    updated_at: datetime


class ChatSessionDetailDto(BaseModel):
    id: str
    user_id: str
    title: str
    current_draft: OrderDraft | None = None
    messages: list[ChatMessageDto] = Field(default_factory=list)
    created_at: datetime
    updated_at: datetime
