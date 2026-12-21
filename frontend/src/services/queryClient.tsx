// src/services/queryClient.tsx
import { QueryClient, QueryCache, MutationCache } from '@tanstack/react-query';
import type { ApiError } from './api';
import { appToast } from '@/utils/toast';

function handleApiError(error: ApiError) {
  const message = error?.message ?? 'Không thể kết nối tới máy chủ. Vui lòng thử lại.';
  appToast.error(message);
}

export const queryClient = new QueryClient({
  queryCache: new QueryCache({
    onError: (error) => handleApiError(error as unknown as ApiError),
  }),
  mutationCache: new MutationCache({
    onError: (error) => handleApiError(error as unknown as ApiError),
  }),
  defaultOptions: {
    queries: {
      retry: 1,
    },
  },
});
