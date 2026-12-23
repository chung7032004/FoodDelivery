from __future__ import annotations

import pytest

from app import main as app_main
from app.core import config


@pytest.fixture(autouse=True)
def _isolate_settings_for_tests(monkeypatch: pytest.MonkeyPatch) -> None:
    """Prevent unit tests from reading local .env secrets or touching real PostgreSQL."""
    test_settings = config.Settings(
        _env_file=None,
        database_url="",
        gemini_api_key="",
        groq_api_key="",
        openai_api_key="",
    )
    monkeypatch.setattr(config, "get_settings", lambda: test_settings)
    monkeypatch.setattr(app_main, "get_settings", lambda: test_settings)
