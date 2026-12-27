from __future__ import annotations

from functools import lru_cache
from typing import Literal

from pydantic import BaseModel, Field
from pydantic_settings import BaseSettings, SettingsConfigDict


class AiProviderConfig(BaseModel):
    name: str
    kind: Literal["Gemini", "OpenAiCompatible"]
    base_url: str
    api_key: str
    model: str
    enabled: bool = True
    priority: int = 1
    temperature: float = 0.2
    timeout_seconds: float | None = None


class Settings(BaseSettings):
    model_config = SettingsConfigDict(
        env_file=".env",
        env_file_encoding="utf-8",
        extra="ignore",
    )

    ai_service_host: str = "0.0.0.0"
    ai_service_port: int = 8001
    cors_allowed_origins: str = "http://localhost:5173,https://food-delivery-self-kappa.vercel.app"
    allow_vercel_previews: bool = True

    backend_api_url: str = "https://localhost:7147/api"
    backend_verify_ssl: bool = True

    database_url: str = ""

    ai_max_tool_rounds: int = 5
    ai_max_history_messages: int = 12
    ai_rate_limit_per_minute: int = 20
    ai_default_timeout_seconds: float = 25.0
    ai_cooldown_seconds_on_rate_limit: int = 60

    # Primary: Gemini
    gemini_enabled: bool = True
    gemini_api_key: str = ""
    gemini_model: str = "gemini-3.5-flash-lite"
    gemini_embedding_model: str = "gemini-embedding-001"
    gemini_base_url: str = "https://generativelanguage.googleapis.com/v1beta"
    gemini_priority: int = 1
    gemini_temperature: float = 0.2

    # Fallback 1: Groq
    groq_enabled: bool = True
    groq_api_key: str = ""
    groq_model: str = "openai/gpt-oss-120b"
    groq_base_url: str = "https://api.groq.com/openai/v1"
    groq_priority: int = 2
    groq_temperature: float = 0.2

    # Fallback 2: OpenAI
    openai_enabled: bool = False
    openai_api_key: str = ""
    openai_model: str = "gpt-4o-mini"
    openai_embedding_model: str = "text-embedding-3-small"
    openai_base_url: str = "https://api.openai.com/v1"
    openai_priority: int = 3
    openai_temperature: float = 0.2

    # Semantic Search (pgvector) & Sync
    semantic_search_enabled: bool = True
    embedding_dimensions: int = 768
    semantic_similarity_threshold: float = 0.55
    ai_webhook_secret: str = ""
    embedding_background_sync_enabled: bool = True
    embedding_sync_interval_minutes: int = 30
    embedding_sync_startup_delay_seconds: int = 15
    embedding_sync_batch_limit: int = 500

    extra_providers: list[AiProviderConfig] = Field(default_factory=list)

    def get_allowed_origins(self) -> list[str]:
        return [
            origin.strip().rstrip("/")
            for origin in self.cors_allowed_origins.split(",")
            if origin.strip()
        ]

    def get_providers(self) -> list[AiProviderConfig]:
        providers: list[AiProviderConfig] = [
            AiProviderConfig(
                name="GeminiPrimary",
                kind="Gemini",
                base_url=self.gemini_base_url,
                api_key=self.gemini_api_key,
                model=self.gemini_model,
                enabled=self.gemini_enabled,
                priority=self.gemini_priority,
                temperature=self.gemini_temperature,
            ),
            AiProviderConfig(
                name="GroqFallback",
                kind="OpenAiCompatible",
                base_url=self.groq_base_url,
                api_key=self.groq_api_key,
                model=self.groq_model,
                enabled=self.groq_enabled,
                priority=self.groq_priority,
                temperature=self.groq_temperature,
            ),
            AiProviderConfig(
                name="OpenAiFallback",
                kind="OpenAiCompatible",
                base_url=self.openai_base_url,
                api_key=self.openai_api_key,
                model=self.openai_model,
                enabled=self.openai_enabled,
                priority=self.openai_priority,
                temperature=self.openai_temperature,
            ),
        ]
        providers.extend(self.extra_providers)
        return sorted(providers, key=lambda p: p.priority)


@lru_cache
def get_settings() -> Settings:
    return Settings()
