from __future__ import annotations

import hashlib
import time
from dataclasses import dataclass
from typing import Callable

from fastapi import HTTPException

from app.clients.backend_client import BackendApiError, BackendClient


@dataclass(frozen=True)
class AuthenticatedUser:
    user_id: str
    full_name: str
    email: str
    roles: list[str]
    auth_header: str


class BackendAuthService:
    """Verifies incoming Bearer JWT against EatRush Backend (/api/accounts/me) with short TTL caching."""

    def __init__(
        self,
        backend_client: BackendClient,
        cache_ttl_seconds: float = 60.0,
        clock: Callable[[], float] | None = None,
    ) -> None:
        self._backend = backend_client
        self._ttl = cache_ttl_seconds
        self._clock = clock or time.monotonic
        self._cache: dict[str, tuple[float, AuthenticatedUser]] = {}

    async def authenticate(self, authorization: str | None) -> AuthenticatedUser:
        if not authorization or not authorization.strip().lower().startswith("bearer "):
            raise HTTPException(
                status_code=401,
                detail={"error_code": "UNAUTHORIZED", "message": "Vui lòng đăng nhập để sử dụng trợ lý AI."},
            )

        token_hash = hashlib.sha256(authorization.strip().encode("utf-8")).hexdigest()
        now = self._clock()
        cached = self._cache.get(token_hash)
        if cached is not None and cached[0] > now:
            return cached[1]

        try:
            me = await self._backend.get_me(authorization)
        except BackendApiError as exc:
            status_code = 401 if exc.status_code in (401, 403) else exc.status_code
            raise HTTPException(
                status_code=status_code,
                detail={"error_code": exc.error_code, "message": exc.message},
            ) from exc

        user = AuthenticatedUser(
            user_id=str(me["id"]),
            full_name=str(me.get("fullName") or ""),
            email=str(me.get("email") or ""),
            roles=[str(r) for r in (me.get("roles") or [])],
            auth_header=authorization,
        )
        self._cache[token_hash] = (now + self._ttl, user)
        if len(self._cache) > 2000:
            self._evict_expired(now)
        return user

    def _evict_expired(self, now: float) -> None:
        expired = [k for k, (exp, _) in self._cache.items() if exp <= now]
        for key in expired:
            self._cache.pop(key, None)
