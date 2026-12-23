from __future__ import annotations

import json
import uuid
from abc import ABC, abstractmethod
from datetime import datetime, timezone

from sqlalchemy import desc, select
from sqlalchemy.ext.asyncio import AsyncSession, async_sessionmaker

from app.db.models import AiChatMessageModel, AiChatSessionModel
from app.models.chat import ChatMessageDto, ChatSessionDetailDto, ChatSessionSummaryDto
from app.models.ordering import OrderDraft, SuggestedProduct


def _utcnow() -> datetime:
    return datetime.now(timezone.utc)


def _deserialize_draft(raw: str | None) -> OrderDraft | None:
    if not raw:
        return None
    try:
        return OrderDraft.model_validate_json(raw)
    except Exception:
        return None


def _deserialize_products(raw: str | None) -> list[SuggestedProduct]:
    if not raw:
        return []
    try:
        items = json.loads(raw)
        if isinstance(items, list):
            return [SuggestedProduct.model_validate(item) for item in items]
    except Exception:
        pass
    return []


def _deserialize_warnings(raw: str | None) -> list[str]:
    if not raw:
        return []
    try:
        items = json.loads(raw)
        if isinstance(items, list):
            return [str(x) for x in items]
    except Exception:
        pass
    return []


class ChatHistoryRepository(ABC):
    @abstractmethod
    async def get_or_create_session(
        self,
        user_id: str,
        session_id: str | None = None,
        initial_title: str | None = None,
    ) -> ChatSessionDetailDto:
        raise NotImplementedError

    @abstractmethod
    async def get_session(
        self,
        user_id: str,
        session_id: str,
        message_limit: int = 50,
    ) -> ChatSessionDetailDto | None:
        raise NotImplementedError

    @abstractmethod
    async def get_latest_session(
        self,
        user_id: str,
        message_limit: int = 50,
    ) -> ChatSessionDetailDto | None:
        raise NotImplementedError

    @abstractmethod
    async def list_sessions(
        self,
        user_id: str,
        limit: int = 20,
    ) -> list[ChatSessionSummaryDto]:
        raise NotImplementedError

    @abstractmethod
    async def append_message(
        self,
        user_id: str,
        session_id: str,
        role: str,
        content: str,
        provider_name: str | None = None,
        model_name: str | None = None,
        suggested_products: list[SuggestedProduct] | None = None,
        order_draft: OrderDraft | None = None,
        warnings: list[str] | None = None,
    ) -> ChatMessageDto:
        raise NotImplementedError

    @abstractmethod
    async def update_session_draft(
        self,
        user_id: str,
        session_id: str,
        order_draft: OrderDraft | None,
    ) -> bool:
        raise NotImplementedError

    @abstractmethod
    async def delete_session(self, user_id: str, session_id: str) -> bool:
        raise NotImplementedError


class SqlChatHistoryRepository(ChatHistoryRepository):
    def __init__(self, session_factory: async_sessionmaker[AsyncSession]) -> None:
        self._session_factory = session_factory

    async def get_or_create_session(
        self,
        user_id: str,
        session_id: str | None = None,
        initial_title: str | None = None,
    ) -> ChatSessionDetailDto:
        if session_id:
            existing = await self.get_session(user_id, session_id)
            if existing is not None:
                return existing

        now = _utcnow()
        title = (initial_title or "Cuộc trò chuyện mới").strip()[:120] or "Cuộc trò chuyện mới"
        new_id = str(uuid.uuid4())
        model = AiChatSessionModel(
            id=new_id,
            user_id=user_id,
            title=title,
            current_draft_json=None,
            created_at=now,
            updated_at=now,
        )
        async with self._session_factory() as db:
            db.add(model)
            await db.commit()

        return ChatSessionDetailDto(
            id=new_id,
            user_id=user_id,
            title=title,
            current_draft=None,
            messages=[],
            created_at=now,
            updated_at=now,
        )

    async def get_session(
        self,
        user_id: str,
        session_id: str,
        message_limit: int = 50,
    ) -> ChatSessionDetailDto | None:
        async with self._session_factory() as db:
            session_row = (
                await db.execute(
                    select(AiChatSessionModel).where(
                        AiChatSessionModel.id == session_id,
                        AiChatSessionModel.user_id == user_id,
                    )
                )
            ).scalar_one_or_none()
            if session_row is None:
                return None

            msg_rows = (
                await db.execute(
                    select(AiChatMessageModel)
                    .where(AiChatMessageModel.session_id == session_row.id)
                    .order_by(desc(AiChatMessageModel.created_at))
                    .limit(message_limit)
                )
            ).scalars().all()
            msg_rows.reverse()

            return self._to_detail_dto(session_row, msg_rows)

    async def get_latest_session(
        self,
        user_id: str,
        message_limit: int = 50,
    ) -> ChatSessionDetailDto | None:
        async with self._session_factory() as db:
            session_row = (
                await db.execute(
                    select(AiChatSessionModel)
                    .where(AiChatSessionModel.user_id == user_id)
                    .order_by(desc(AiChatSessionModel.updated_at))
                    .limit(1)
                )
            ).scalar_one_or_none()
            if session_row is None:
                return None

            msg_rows = (
                await db.execute(
                    select(AiChatMessageModel)
                    .where(AiChatMessageModel.session_id == session_row.id)
                    .order_by(desc(AiChatMessageModel.created_at))
                    .limit(message_limit)
                )
            ).scalars().all()
            msg_rows.reverse()

            return self._to_detail_dto(session_row, msg_rows)

    async def list_sessions(
        self,
        user_id: str,
        limit: int = 20,
    ) -> list[ChatSessionSummaryDto]:
        async with self._session_factory() as db:
            rows = (
                await db.execute(
                    select(AiChatSessionModel)
                    .where(AiChatSessionModel.user_id == user_id)
                    .order_by(desc(AiChatSessionModel.updated_at))
                    .limit(limit)
                )
            ).scalars().all()
            return [
                ChatSessionSummaryDto(
                    id=r.id,
                    title=r.title,
                    has_active_draft=bool(r.current_draft_json),
                    created_at=r.created_at,
                    updated_at=r.updated_at,
                )
                for r in rows
            ]

    async def append_message(
        self,
        user_id: str,
        session_id: str,
        role: str,
        content: str,
        provider_name: str | None = None,
        model_name: str | None = None,
        suggested_products: list[SuggestedProduct] | None = None,
        order_draft: OrderDraft | None = None,
        warnings: list[str] | None = None,
    ) -> ChatMessageDto:
        now = _utcnow()
        products_json = (
            json.dumps([p.model_dump() for p in suggested_products], ensure_ascii=False)
            if suggested_products
            else None
        )
        draft_json = order_draft.model_dump_json() if order_draft else None
        warnings_json = json.dumps(warnings, ensure_ascii=False) if warnings else None

        msg_model = AiChatMessageModel(
            id=str(uuid.uuid4()),
            session_id=session_id,
            role=role,
            content=content,
            provider_name=provider_name,
            model_name=model_name,
            suggested_products_json=products_json,
            order_draft_json=draft_json,
            warnings_json=warnings_json,
            created_at=now,
        )

        async with self._session_factory() as db:
            session_row = (
                await db.execute(
                    select(AiChatSessionModel).where(
                        AiChatSessionModel.id == session_id,
                        AiChatSessionModel.user_id == user_id,
                    )
                )
            ).scalar_one_or_none()
            if session_row is None:
                raise ValueError("Chat session not found for user.")

            session_row.updated_at = now
            if order_draft is not None:
                session_row.current_draft_json = draft_json
            db.add(msg_model)
            await db.commit()

        return ChatMessageDto(
            id=msg_model.id,
            role="assistant" if role == "assistant" else "user",
            content=content,
            provider_name=provider_name,
            model_name=model_name,
            suggested_products=suggested_products or [],
            order_draft=order_draft,
            warnings=warnings or [],
            created_at=now,
        )

    async def update_session_draft(
        self,
        user_id: str,
        session_id: str,
        order_draft: OrderDraft | None,
    ) -> bool:
        async with self._session_factory() as db:
            session_row = (
                await db.execute(
                    select(AiChatSessionModel).where(
                        AiChatSessionModel.id == session_id,
                        AiChatSessionModel.user_id == user_id,
                    )
                )
            ).scalar_one_or_none()
            if session_row is None:
                return False
            session_row.current_draft_json = order_draft.model_dump_json() if order_draft else None
            session_row.updated_at = _utcnow()
            await db.commit()
            return True

    async def delete_session(self, user_id: str, session_id: str) -> bool:
        async with self._session_factory() as db:
            session_row = (
                await db.execute(
                    select(AiChatSessionModel).where(
                        AiChatSessionModel.id == session_id,
                        AiChatSessionModel.user_id == user_id,
                    )
                )
            ).scalar_one_or_none()
            if session_row is None:
                return False
            await db.delete(session_row)
            await db.commit()
            return True

    @staticmethod
    def _to_detail_dto(
        session_row: AiChatSessionModel,
        msg_rows: list[AiChatMessageModel],
    ) -> ChatSessionDetailDto:
        return ChatSessionDetailDto(
            id=session_row.id,
            user_id=session_row.user_id,
            title=session_row.title,
            current_draft=_deserialize_draft(session_row.current_draft_json),
            messages=[
                ChatMessageDto(
                    id=m.id,
                    role="assistant" if m.role == "assistant" else "user",
                    content=m.content,
                    provider_name=m.provider_name,
                    model_name=m.model_name,
                    suggested_products=_deserialize_products(m.suggested_products_json),
                    order_draft=_deserialize_draft(m.order_draft_json),
                    warnings=_deserialize_warnings(m.warnings_json),
                    created_at=m.created_at,
                )
                for m in msg_rows
            ],
            created_at=session_row.created_at,
            updated_at=session_row.updated_at,
        )


class InMemoryChatHistoryRepository(ChatHistoryRepository):
    """Fallback repository used in tests or when DATABASE_URL is not yet configured."""

    def __init__(self) -> None:
        self._sessions: dict[str, ChatSessionDetailDto] = {}

    async def get_or_create_session(
        self,
        user_id: str,
        session_id: str | None = None,
        initial_title: str | None = None,
    ) -> ChatSessionDetailDto:
        if session_id:
            existing = await self.get_session(user_id, session_id)
            if existing is not None:
                return existing

        now = _utcnow()
        new_id = str(uuid.uuid4())
        title = (initial_title or "Cuộc trò chuyện mới").strip()[:120] or "Cuộc trò chuyện mới"
        dto = ChatSessionDetailDto(
            id=new_id,
            user_id=user_id,
            title=title,
            current_draft=None,
            messages=[],
            created_at=now,
            updated_at=now,
        )
        self._sessions[new_id] = dto
        return dto.model_copy(deep=True)

    async def get_session(
        self,
        user_id: str,
        session_id: str,
        message_limit: int = 50,
    ) -> ChatSessionDetailDto | None:
        session = self._sessions.get(session_id)
        if session is None or session.user_id != user_id:
            return None
        copy = session.model_copy(deep=True)
        copy.messages = copy.messages[-message_limit:]
        return copy

    async def get_latest_session(
        self,
        user_id: str,
        message_limit: int = 50,
    ) -> ChatSessionDetailDto | None:
        user_sessions = [s for s in self._sessions.values() if s.user_id == user_id]
        if not user_sessions:
            return None
        latest = max(user_sessions, key=lambda s: s.updated_at)
        return await self.get_session(user_id, latest.id, message_limit=message_limit)

    async def list_sessions(
        self,
        user_id: str,
        limit: int = 20,
    ) -> list[ChatSessionSummaryDto]:
        user_sessions = sorted(
            [s for s in self._sessions.values() if s.user_id == user_id],
            key=lambda s: s.updated_at,
            reverse=True,
        )[:limit]
        return [
            ChatSessionSummaryDto(
                id=s.id,
                title=s.title,
                has_active_draft=s.current_draft is not None,
                created_at=s.created_at,
                updated_at=s.updated_at,
            )
            for s in user_sessions
        ]

    async def append_message(
        self,
        user_id: str,
        session_id: str,
        role: str,
        content: str,
        provider_name: str | None = None,
        model_name: str | None = None,
        suggested_products: list[SuggestedProduct] | None = None,
        order_draft: OrderDraft | None = None,
        warnings: list[str] | None = None,
    ) -> ChatMessageDto:
        session = self._sessions.get(session_id)
        if session is None or session.user_id != user_id:
            raise ValueError("Chat session not found for user.")

        now = _utcnow()
        msg = ChatMessageDto(
            id=str(uuid.uuid4()),
            role="assistant" if role == "assistant" else "user",
            content=content,
            provider_name=provider_name,
            model_name=model_name,
            suggested_products=suggested_products or [],
            order_draft=order_draft,
            warnings=warnings or [],
            created_at=now,
        )
        session.messages.append(msg)
        session.updated_at = now
        if order_draft is not None:
            session.current_draft = order_draft.model_copy(deep=True)
        return msg.model_copy(deep=True)

    async def update_session_draft(
        self,
        user_id: str,
        session_id: str,
        order_draft: OrderDraft | None,
    ) -> bool:
        session = self._sessions.get(session_id)
        if session is None or session.user_id != user_id:
            return False
        session.current_draft = order_draft.model_copy(deep=True) if order_draft else None
        session.updated_at = _utcnow()
        return True

    async def delete_session(self, user_id: str, session_id: str) -> bool:
        session = self._sessions.get(session_id)
        if session is None or session.user_id != user_id:
            return False
        del self._sessions[session_id]
        return True
