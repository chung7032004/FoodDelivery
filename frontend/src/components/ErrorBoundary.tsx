import { Component, type ErrorInfo, type ReactNode } from 'react';
import { AlertTriangle, Home, RefreshCw } from 'lucide-react';

interface ErrorBoundaryProps {
  children: ReactNode;
}

interface ErrorBoundaryState {
  hasError: boolean;
  errorMessage: string;
}

export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = {
    hasError: false,
    errorMessage: '',
  };

  static getDerivedStateFromError(error: Error): ErrorBoundaryState {
    return {
      hasError: true,
      errorMessage: error?.message || 'Đã xảy ra lỗi không xác định.',
    };
  }

  componentDidCatch(error: Error, errorInfo: ErrorInfo) {
    if (import.meta.env.DEV) {
      console.error('[ErrorBoundary] Uncaught render error:', error, errorInfo.componentStack);
    }
  }

  private handleReload = () => {
    window.location.reload();
  };

  private handleGoHome = () => {
    window.location.href = '/';
  };

  render() {
    if (!this.state.hasError) {
      return this.props.children;
    }

    return (
      <div className="flex min-h-screen items-center justify-center bg-slate-50 px-4 py-12">
        <div className="w-full max-w-md rounded-3xl border border-slate-200 bg-white p-8 text-center shadow-xl">
          <div className="mx-auto flex h-14 w-14 items-center justify-center rounded-2xl bg-red-50 text-red-600">
            <AlertTriangle size={28} />
          </div>
          <h1 className="mt-4 text-xl font-bold text-slate-900">
            Ôi, đã có sự cố ngoài ý muốn!
          </h1>
          <p className="mt-2 text-sm leading-relaxed text-slate-600">
            Ứng dụng gặp lỗi khi hiển thị trang này. Bạn hãy thử tải lại trang hoặc quay về trang chủ nhé.
          </p>

          {import.meta.env.DEV && this.state.errorMessage && (
            <pre className="mt-4 max-h-28 overflow-auto rounded-xl border border-red-100 bg-red-50/70 p-3 text-left text-xs text-red-700">
              {this.state.errorMessage}
            </pre>
          )}

          <div className="mt-6 flex flex-col gap-2.5 sm:flex-row">
            <button
              type="button"
              onClick={this.handleReload}
              className="inline-flex flex-1 items-center justify-center gap-2 rounded-xl bg-[#E8441A] px-4 py-2.5 text-sm font-bold text-white shadow-xs transition hover:bg-[#CC3A15]"
            >
              <RefreshCw size={15} />
              Tải lại trang
            </button>
            <button
              type="button"
              onClick={this.handleGoHome}
              className="inline-flex flex-1 items-center justify-center gap-2 rounded-xl border border-slate-200 bg-white px-4 py-2.5 text-sm font-semibold text-slate-700 transition hover:bg-slate-50"
            >
              <Home size={15} />
              Về trang chủ
            </button>
          </div>
        </div>
      </div>
    );
  }
}
