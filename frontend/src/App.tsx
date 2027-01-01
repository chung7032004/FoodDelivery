// src/App.tsx
import { useAuth } from './contexts/AuthContext';
import { AppRoutes } from './routes/AppRoutes';
import Spinner from '@/components/ui/Spinner';
import { ErrorBoundary } from '@/components/ErrorBoundary';
import { NotificationRealtime } from '@/components/notifications/NotificationRealtime';
import { AiOrderChatWidget } from '@/components/ai/AiOrderChatWidget';

function App() {
  const { isAuthReady } = useAuth();

  if (!isAuthReady) {
    return (
      <div className="flex min-h-screen items-center justify-center">
        <Spinner size="lg" />
      </div>
    );
  }

  return (
    <ErrorBoundary>
      <NotificationRealtime />
      <AppRoutes />
      <AiOrderChatWidget />
    </ErrorBoundary>
  );
}

export default App;
