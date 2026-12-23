from __future__ import annotations

import uuid
from abc import ABC, abstractmethod
from datetime import datetime, timezone

from pydantic import BaseModel
from sqlalchemy import func, select
from sqlalchemy.ext.asyncio import AsyncSession, async_sessionmaker

from app.db.models import AiInteractionEventModel


class AiMetricsSummaryDto(BaseModel):
    total_chat_turns: int = 0
    total_drafts_created: int = 0
    total_drafts_recalculated: int = 0
    total_orders_confirmed: int = 0
    draft_to_order_conversion_rate: float = 0.0
    total_confirmed_gmv: float = 0.0
    avg_chat_latency_ms: float = 0.0
    provider_usage: dict[str, int] = {}


class AiAnalyticsRepository(ABC):
    @abstractmethod
    async def record_event(
        self,
        event_type: str,
        user_id: str,
        session_id: str | None = None,
        provider_name: str | None = None,
        model_name: str | None = None,
        latency_ms: int | None = None,
        tool_calls_count: int = 0,
        had_draft: bool = False,
        order_id: str | None = None,
        order_total_amount: float | None = None,
    ) -> None:
        raise NotImplementedError

    @abstractmethod
    async def get_summary(self) -> AiMetricsSummaryDto:
        raise NotImplementedError


class SqlAiAnalyticsRepository(AiAnalyticsRepository):
    def __init__(self, session_factory: async_sessionmaker[AsyncSession]) -> None:
        self._session_factory = session_factory

    async def record_event(
        self,
        event_type: str,
        user_id: str,
        session_id: str | None = None,
        provider_name: str | None = None,
        model_name: str | None = None,
        latency_ms: int | None = None,
        tool_calls_count: int = 0,
        had_draft: bool = False,
        order_id: str | None = None,
        order_total_amount: float | None = None,
    ) -> None:
        row = AiInteractionEventModel(
            id=str(uuid.uuid4()),
            event_type=event_type,
            user_id=user_id,
            session_id=session_id,
            provider_name=provider_name,
            model_name=model_name,
            latency_ms=latency_ms,
            tool_calls_count=tool_calls_count,
            had_draft=had_draft,
            order_id=order_id,
            order_total_amount=order_total_amount,
            created_at=datetime.now(timezone.utc),
        )
        async with self._session_factory() as db:
            db.add(row)
            await db.commit()

    async def get_summary(self) -> AiMetricsSummaryDto:
        async with self._session_factory() as db:
            chat_turns = int(
                (
                    await db.execute(
                        select(func.count()).select_from(AiInteractionEventModel).where(
                            AiInteractionEventModel.event_type == "chat_turn"
                        )
                    )
                ).scalar_one()
                or 0
            )
            drafts_created = int(
                (
                    await db.execute(
                        select(func.count()).select_from(AiInteractionEventModel).where(
                            AiInteractionEventModel.event_type == "chat_turn",
                            AiInteractionEventModel.had_draft.is_(True),
                        )
                    )
                ).scalar_one()
                or 0
            )
            drafts_recalc = int(
                (
                    await db.execute(
                        select(func.count()).select_from(AiInteractionEventModel).where(
                            AiInteractionEventModel.event_type == "draft_recalculated"
                        )
                    )
                ).scalar_one()
                or 0
            )
            orders_confirmed = int(
                (
                    await db.execute(
                        select(func.count()).select_from(AiInteractionEventModel).where(
                            AiInteractionEventModel.event_type == "order_confirmed"
                        )
                    )
                ).scalar_one()
                or 0
            )
            confirmed_gmv = float(
                (
                    await db.execute(
                        select(func.coalesce(func.sum(AiInteractionEventModel.order_total_amount), 0.0)).where(
                            AiInteractionEventModel.event_type == "order_confirmed"
                        )
                    )
                ).scalar_one()
                or 0.0
            )
            avg_latency = float(
                (
                    await db.execute(
                        select(func.coalesce(func.avg(AiInteractionEventModel.latency_ms), 0.0)).where(
                            AiInteractionEventModel.event_type == "chat_turn",
                            AiInteractionEventModel.latency_ms.is_not(None),
                        )
                    )
                ).scalar_one()
                or 0.0
            )
            provider_rows = (
                await db.execute(
                    select(
                        AiInteractionEventModel.provider_name,
                        func.count(),
                    )
                    .where(
                        AiInteractionEventModel.event_type == "chat_turn",
                        AiInteractionEventModel.provider_name.is_not(None),
                    )
                    .group_by(AiInteractionEventModel.provider_name)
                )
            ).all()

        conversion_rate = (
            round((orders_confirmed / drafts_created) * 100.0, 2) if drafts_created > 0 else 0.0
        )
        return AiMetricsSummaryDto(
            total_chat_turns=chat_turns,
            total_drafts_created=drafts_created,
            total_drafts_recalculated=drafts_recalc,
            total_orders_confirmed=orders_confirmed,
            draft_to_order_conversion_rate=conversion_rate,
            total_confirmed_gmv=round(confirmed_gmv, 2),
            avg_chat_latency_ms=round(avg_latency, 1),
            provider_usage={str(name): int(cnt) for name, cnt in provider_rows if name},
        )


class InMemoryAiAnalyticsRepository(AiAnalyticsRepository):
    def __init__(self) -> None:
        self._events: list[dict[str, object]] = []

    async def record_event(
        self,
        event_type: str,
        user_id: str,
        session_id: str | None = None,
        provider_name: str | None = None,
        model_name: str | None = None,
        latency_ms: int | None = None,
        tool_calls_count: int = 0,
        had_draft: bool = False,
        order_id: str | None = None,
        order_total_amount: float | None = None,
    ) -> None:
        self._events.append(
            {
                "event_type": event_type,
                "user_id": user_id,
                "session_id": session_id,
                "provider_name": provider_name,
                "model_name": model_name,
                "latency_ms": latency_ms,
                "tool_calls_count": tool_calls_count,
                "had_draft": had_draft,
                "order_id": order_id,
                "order_total_amount": order_total_amount,
            }
        )

    async def get_summary(self) -> AiMetricsSummaryDto:
        chat_events = [e for e in self._events if e["event_type"] == "chat_turn"]
        drafts_created = sum(1 for e in chat_events if e["had_draft"])
        drafts_recalc = sum(1 for e in self._events if e["event_type"] == "draft_recalculated")
        confirmed = [e for e in self._events if e["event_type"] == "order_confirmed"]
        gmv = sum(float(e["order_total_amount"] or 0.0) for e in confirmed)
        latencies = [int(e["latency_ms"]) for e in chat_events if e["latency_ms"] is not None]
        avg_lat = (sum(latencies) / len(latencies)) if latencies else 0.0

        provider_usage: dict[str, int] = {}
        for e in chat_events:
            pname = e.get("provider_name")
            if isinstance(pname, str) and pname:
                provider_usage[pname] = provider_usage.get(pname, 0) + 1

        conversion = round((len(confirmed) / drafts_created) * 100.0, 2) if drafts_created > 0 else 0.0
        return AiMetricsSummaryDto(
            total_chat_turns=len(chat_events),
            total_drafts_created=drafts_created,
            total_drafts_recalculated=drafts_recalc,
            total_orders_confirmed=len(confirmed),
            draft_to_order_conversion_rate=conversion,
            total_confirmed_gmv=round(gmv, 2),
            avg_chat_latency_ms=round(avg_lat, 1),
            provider_usage=provider_usage,
        )
