import axios, { AxiosError } from "axios";
import { tokenStore } from "./api";
import type {
  AiChatRequest,
  AiChatResponse,
  AiChatSessionDetail,
  AiChatSessionSummary,
  AiDraftRecalculateRequest,
  AiDraftRecalculateResponse,
  AiEmbeddingSyncResponse,
  AiMetricsSummary,
  AiServiceHealth,
} from "@/types";

const AI_BASE_URL = (import.meta.env.VITE_AI_API_URL || "http://localhost:8001")
  .trim()
  .replace(/\/+$/, "");

const aiApi = axios.create({
  baseURL: AI_BASE_URL,
  timeout: 60000,
  headers: {
    "Content-Type": "application/json",
  },
});

aiApi.interceptors.request.use((config) => {
  const token = tokenStore.get();
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

function extractAiErrorMessage(error: unknown, fallback: string): Error {
  if (axios.isAxiosError(error)) {
    const err = error as AxiosError<{ detail?: { message?: string } | string; message?: string }>;
    const detail = err.response?.data?.detail;
    if (typeof detail === "object" && detail?.message) {
      return new Error(detail.message);
    }
    if (typeof detail === "string" && detail.trim()) {
      return new Error(detail);
    }
    if (err.response?.data?.message) {
      return new Error(err.response.data.message);
    }
    if (err.code === "ERR_NETWORK" || !err.response) {
      return new Error("Không thể kết nối đến dịch vụ Trợ lý AI. Vui lòng kiểm tra AI service đã khởi chạy chưa.");
    }
  }
  return new Error(fallback);
}

export const aiAssistantService = {
  chat: async (request: AiChatRequest): Promise<AiChatResponse> => {
    try {
      const { data } = await aiApi.post<AiChatResponse>("/api/ai/chat", request);
      return data;
    } catch (error) {
      throw extractAiErrorMessage(error, "Trợ lý AI tạm thời bận, vui lòng thử lại.");
    }
  },

  recalculateDraft: async (
    request: AiDraftRecalculateRequest,
  ): Promise<AiDraftRecalculateResponse> => {
    try {
      const { data } = await aiApi.post<AiDraftRecalculateResponse>(
        "/api/ai/draft/recalculate",
        request,
      );
      return data;
    } catch (error) {
      throw extractAiErrorMessage(error, "Không thể cập nhật đơn nháp.");
    }
  },

  getLatestSession: async (messageLimit = 40): Promise<AiChatSessionDetail | null> => {
    try {
      const { data } = await aiApi.get<AiChatSessionDetail | null>("/api/ai/sessions/latest", {
        params: { message_limit: messageLimit },
      });
      return data;
    } catch (error) {
      throw extractAiErrorMessage(error, "Không thể tải lịch sử trò chuyện AI.");
    }
  },

  listSessions: async (limit = 20): Promise<AiChatSessionSummary[]> => {
    try {
      const { data } = await aiApi.get<AiChatSessionSummary[]>("/api/ai/sessions", {
        params: { limit },
      });
      return data;
    } catch (error) {
      throw extractAiErrorMessage(error, "Không thể tải danh sách phiên trò chuyện.");
    }
  },

  deleteSession: async (sessionId: string): Promise<void> => {
    try {
      await aiApi.delete(`/api/ai/sessions/${sessionId}`);
    } catch (error) {
      throw extractAiErrorMessage(error, "Không thể xóa phiên trò chuyện.");
    }
  },

  trackOrderConfirmed: async (payload: {
    session_id?: string | null;
    order_id: string;
    total_amount: number;
  }): Promise<void> => {
    try {
      await aiApi.post("/api/ai/events/order-confirmed", payload);
    } catch {
      // Telemetry is best-effort and must never block order confirmation
    }
  },

  getHealth: async (): Promise<AiServiceHealth> => {
    try {
      const { data } = await aiApi.get<AiServiceHealth>("/health");
      return data;
    } catch (error) {
      throw extractAiErrorMessage(error, "Không thể kiểm tra trạng thái dịch vụ AI.");
    }
  },

  getMetrics: async (): Promise<AiMetricsSummary> => {
    try {
      const { data } = await aiApi.get<AiMetricsSummary>("/api/ai/metrics");
      return data;
    } catch (error) {
      throw extractAiErrorMessage(error, "Không thể tải số liệu phân tích AI.");
    }
  },

  syncEmbeddings: async (maxItems = 100): Promise<AiEmbeddingSyncResponse> => {
    try {
      const { data } = await aiApi.post<AiEmbeddingSyncResponse>(
        "/api/ai/embeddings/sync",
        null,
        { params: { max_items: maxItems } },
      );
      return data;
    } catch (error) {
      throw extractAiErrorMessage(error, "Không thể đồng bộ Embeddings (pgvector).");
    }
  },
};
