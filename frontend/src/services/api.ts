import axios, { AxiosError, InternalAxiosRequestConfig } from "axios";

const API_BASE_URL = (import.meta.env.VITE_API_URL || "/api").trim().replace(/\/+$/, "");
const parsedTimeout = Number(import.meta.env.VITE_API_TIMEOUT_MS);
const API_TIMEOUT_MS = Number.isFinite(parsedTimeout) && parsedTimeout >= 5000 ? parsedTimeout : 60000;

export const api = axios.create({
  baseURL: API_BASE_URL,
  timeout: API_TIMEOUT_MS,
  headers: {
    'Content-Type': 'application/json',
  },
  withCredentials: true // bắt buộc để gửi / nhận cookie từ server
});

export interface ApiErrorResponse {
  isSuccess: boolean;
  errorCode: string | null;
  message: string | null;
  statusCode: number;
}

const ACCESS_TOKEN_KEY = 'accessToken';
const ACCESS_TOKEN_UPDATED_AT_KEY = 'accessTokenUpdatedAt';

let accessToken: string | null = null;
type Listener = (token: string | null) => void;
const listeners = new Set<Listener>();

function readStoredToken(): string | null {
  if (typeof window === 'undefined') return null;
  return window.localStorage.getItem(ACCESS_TOKEN_KEY);
}

export const tokenStore = {
  get: () => accessToken ?? readStoredToken(),
  set: (token: string | null) => {
    accessToken = token;
    if (typeof window !== 'undefined') {
      if (token) {
        window.localStorage.setItem(ACCESS_TOKEN_KEY, token);
        window.localStorage.setItem(ACCESS_TOKEN_UPDATED_AT_KEY, String(Date.now()));
      } else {
        window.localStorage.removeItem(ACCESS_TOKEN_KEY);
        window.localStorage.removeItem(ACCESS_TOKEN_UPDATED_AT_KEY);
      }
    }
    listeners.forEach((listener) => listener(token));
  },
  clear: () => {
    accessToken = null;
    if (typeof window !== 'undefined') {
      window.localStorage.removeItem(ACCESS_TOKEN_KEY);
      window.localStorage.removeItem(ACCESS_TOKEN_UPDATED_AT_KEY);
    }
    listeners.forEach((listener) => listener(null));
  },
  subscribe: (listener: Listener) => {
    listeners.add(listener);
    return () => { listeners.delete(listener); };
  }
};

// Sync accessToken across tabs when another tab logs in, logs out, or refreshes roles
if (typeof window !== 'undefined') {
  window.addEventListener('storage', (event) => {
    if (event.key !== ACCESS_TOKEN_KEY) return;
    accessToken = event.newValue;
    listeners.forEach((listener) => listener(event.newValue));
  });
}

// ---- Request: gắn access token ----
api.interceptors.request.use((config) => {
  const token = tokenStore.get();
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

// Refresh queue
let isRefreshing = false;
let subscribers: ((token: string) => void)[] = [];

function subscribeTokenRefresh(cb: (token: string) => void) {
  subscribers.push(cb);
}

function onRefreshed(token: string) {
  subscribers.forEach((cb) => cb(token));
  subscribers = [];
}

function onRefreshFailed() {
  subscribers = [];
  tokenStore.clear();
  // Chỉ redirect nếu chưa ở trang login
  if (!window.location.pathname.includes('/login')) {
    window.location.href = "/login";
  }
}

export interface ApiError {
    errorCode: string;
  message: string;
  statusCode: number;
}

function toApiError(error: unknown): ApiError {
  if (axios.isAxiosError<ApiErrorResponse>(error)) {
    const normalizedError = {
      errorCode: error.response?.data?.errorCode ?? "UNKNOWN_ERROR",
      message: error.response?.data?.message ?? "Có lỗi xảy ra, vui lòng thử lại.",
      statusCode: error.response?.data?.statusCode ?? error.response?.status ?? 500,
      response: {
        ...(error.response ?? {}),
        data: {
          ...(error.response?.data ?? {}),
          isSuccess: false,
          errorCode: error.response?.data?.errorCode ?? "UNKNOWN_ERROR",
          message: error.response?.data?.message ?? "Có lỗi xảy ra, vui lòng thử lại.",
          statusCode: error.response?.data?.statusCode ?? error.response?.status ?? 500,
        },
      },
    };

    return normalizedError;
  }

  return {
    errorCode: "UNKNOWN_ERROR",
    message: "Có lỗi xảy ra, vui lòng thử lại.",
    statusCode: 500,
  };
}

interface RetryConfig extends InternalAxiosRequestConfig {
  _retry?: boolean;
}

api.interceptors.response.use(
  (response) => response,
  async (error: AxiosError<ApiErrorResponse>) => {
    const originalRequest = error.config as RetryConfig;
    
    // Không xử lý refresh cho các request đặc biệt
    if (
      !originalRequest ||
      error.response?.status !== 401 ||
      originalRequest.url?.includes('/auth/refresh') ||
      originalRequest.url?.includes('/auth/login') ||
      originalRequest.url?.includes('/auth/logout')
    ) {
      return Promise.reject(toApiError(error));
    }

    // Nếu đã retry rồi thì fail
    if (originalRequest._retry) {
      onRefreshFailed();
      return Promise.reject(toApiError(error));
    }

    originalRequest._retry = true;

    // Nếu đang refresh thì đợi
    if (isRefreshing) {
      try {
        const newToken = await new Promise<string>((resolve, reject) => {
          subscribeTokenRefresh(resolve);
          // Timeout để tránh treo (đủ dài cho Render Free cold start)
          setTimeout(() => reject(new Error('Refresh timeout')), API_TIMEOUT_MS);
        });
        originalRequest.headers.Authorization = `Bearer ${newToken}`;
        return api(originalRequest);
      } catch {
        return Promise.reject(toApiError(error));
      }
    }

    isRefreshing = true;

    try {
      const { data } = await axios.post<{ accessToken: string }>(
        `${API_BASE_URL}/auth/refresh`,
        {},
        { withCredentials: true, timeout: API_TIMEOUT_MS }
      );
      
      tokenStore.set(data.accessToken);
      isRefreshing = false;
      onRefreshed(data.accessToken);
      
      originalRequest.headers.Authorization = `Bearer ${data.accessToken}`;
      return api(originalRequest);
    } catch (refreshError) {
      isRefreshing = false;
      onRefreshFailed();
      return Promise.reject(toApiError(refreshError));
    }
  }
);

let bootstrapPromise: Promise<boolean> | null = null;
let liveRefreshPromise: Promise<boolean> | null = null;

export async function bootstrapSession(): Promise<boolean> {
  if (bootstrapPromise) return bootstrapPromise;
  
  bootstrapPromise = (async () => {
    try {
      const { data } = await axios.post<{ accessToken: string }>(
        `${API_BASE_URL}/auth/refresh`,
        {},
        { withCredentials: true, timeout: API_TIMEOUT_MS }
      );
      tokenStore.set(data.accessToken);
      return true;
    } catch (error) {
      console.warn('Bootstrap session failed:', error);
      tokenStore.clear();
      return false;
    }
    finally {
      bootstrapPromise = null;
    }
  })();
  return bootstrapPromise;
}

/**
 * Safely refresh the access token (e.g. after role approval/revocation)
 * without forcing logout on transient network errors or racing with another tab's rotation.
 */
export async function refreshAccessToken(): Promise<boolean> {
  if (liveRefreshPromise) return liveRefreshPromise;

  // If another tab just refreshed within the last 3s, adopt its fresh token instead of racing rotation
  if (typeof window !== 'undefined') {
    const updatedAt = Number(window.localStorage.getItem(ACCESS_TOKEN_UPDATED_AT_KEY) || 0);
    if (Date.now() - updatedAt < 3000) {
      const latest = readStoredToken();
      if (latest) {
        accessToken = latest;
        listeners.forEach((listener) => listener(latest));
        return true;
      }
    }
  }

  liveRefreshPromise = (async () => {
    try {
      const { data } = await axios.post<{ accessToken: string }>(
        `${API_BASE_URL}/auth/refresh`,
        {},
        { withCredentials: true, timeout: API_TIMEOUT_MS }
      );
      if (data?.accessToken) {
        tokenStore.set(data.accessToken);
        return true;
      }
      return false;
    } catch (error) {
      console.warn('Live session refresh failed:', error);
      return false;
    } finally {
      liveRefreshPromise = null;
    }
  })();

  return liveRefreshPromise;
}