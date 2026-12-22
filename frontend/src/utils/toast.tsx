import { toast } from 'sonner';
import {
  AlertCircle,
  AlertTriangle,
  ArrowUpRight,
  Bell,
  CheckCircle2,
  Info,
  X,
} from 'lucide-react';

export type ToastVariant = 'success' | 'error' | 'warning' | 'info' | 'notification';

export interface ToastOptions {
  title?: string;
  description?: string;
  duration?: number;
  actionLabel?: string;
  onAction?: () => void;
}

const DEFAULT_DURATION: Record<ToastVariant, number> = {
  success: 3500,
  error: 4500,
  warning: 4500,
  info: 4000,
  notification: 7500,
};

const DEFAULT_TITLE: Record<ToastVariant, string> = {
  success: 'Thành công',
  error: 'Đã có lỗi xảy ra',
  warning: 'Lưu ý',
  info: 'Thông báo',
  notification: 'Thông báo mới',
};

const VARIANT_STYLES: Record<
  ToastVariant,
  {
    Icon: typeof CheckCircle2;
    ring: string;
    iconBg: string;
    iconText: string;
    bar: string;
    actionBtn: string;
  }
> = {
  success: {
    Icon: CheckCircle2,
    ring: 'border-emerald-500/25 shadow-[0_14px_34px_rgba(2,6,23,0.42),0_0_0_1px_rgba(16,185,129,0.16)]',
    iconBg: 'bg-emerald-500/15',
    iconText: 'text-emerald-400',
    bar: 'from-emerald-500 to-emerald-300',
    actionBtn: 'bg-emerald-600 hover:bg-emerald-500 text-white',
  },
  error: {
    Icon: AlertTriangle,
    ring: 'border-red-500/25 shadow-[0_14px_34px_rgba(2,6,23,0.42),0_0_0_1px_rgba(239,68,68,0.16)]',
    iconBg: 'bg-red-500/15',
    iconText: 'text-red-400',
    bar: 'from-red-500 to-rose-300',
    actionBtn: 'bg-red-600 hover:bg-red-500 text-white',
  },
  warning: {
    Icon: AlertCircle,
    ring: 'border-amber-500/25 shadow-[0_14px_34px_rgba(2,6,23,0.42),0_0_0_1px_rgba(245,158,11,0.16)]',
    iconBg: 'bg-amber-500/15',
    iconText: 'text-amber-400',
    bar: 'from-amber-500 to-amber-300',
    actionBtn: 'bg-amber-600 hover:bg-amber-500 text-white',
  },
  info: {
    Icon: Info,
    ring: 'border-sky-500/25 shadow-[0_14px_34px_rgba(2,6,23,0.42),0_0_0_1px_rgba(14,165,233,0.16)]',
    iconBg: 'bg-sky-500/15',
    iconText: 'text-sky-400',
    bar: 'from-sky-500 to-sky-300',
    actionBtn: 'bg-sky-600 hover:bg-sky-500 text-white',
  },
  notification: {
    Icon: Bell,
    ring: 'border-orange-500/30 shadow-[0_16px_38px_rgba(2,6,23,0.46),0_0_0_1px_rgba(249,115,22,0.2)]',
    iconBg: 'bg-orange-500/20',
    iconText: 'text-orange-400',
    bar: 'from-orange-500 to-amber-400',
    actionBtn: 'bg-orange-600 hover:bg-orange-500 text-white',
  },
};

function renderToast(variant: ToastVariant, message: string, options: ToastOptions = {}) {
  const duration = options.duration ?? DEFAULT_DURATION[variant];
  const title = options.title ?? DEFAULT_TITLE[variant];
  const style = VARIANT_STYLES[variant];
  const Icon = style.Icon;

  return toast.custom(
    (id) => (
      <article
        role={variant === 'error' ? 'alert' : 'status'}
        onClick={
          options.onAction
            ? () => {
                toast.dismiss(id);
                options.onAction?.();
              }
            : undefined
        }
        className={`group relative w-[min(390px,calc(100vw-28px))] overflow-hidden rounded-2xl border bg-slate-950/95 px-4 pb-[18px] pt-3.5 text-slate-50 backdrop-blur-md ${style.ring} ${
          options.onAction ? 'cursor-pointer' : ''
        }`}
        onMouseEnter={(event) => {
          const bar = event.currentTarget.querySelector<HTMLDivElement>('[data-toast-bar]');
          if (bar) bar.style.animationPlayState = 'paused';
        }}
        onMouseLeave={(event) => {
          const bar = event.currentTarget.querySelector<HTMLDivElement>('[data-toast-bar]');
          if (bar) bar.style.animationPlayState = 'running';
        }}
      >
        <div className="flex items-start gap-3">
          <span
            aria-hidden="true"
            className={`mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${style.iconBg} ${style.iconText}`}
          >
            <Icon size={18} strokeWidth={2.2} />
          </span>

          <div className="min-w-0 flex-1">
            <p className="text-[13.5px] font-bold leading-snug tracking-tight text-white">
              {title}
            </p>
            <p className="mt-1 break-words text-[12.5px] leading-relaxed text-slate-300">
              {message}
            </p>
            {options.actionLabel && options.onAction && (
              <button
                type="button"
                onClick={(event) => {
                  event.stopPropagation();
                  toast.dismiss(id);
                  options.onAction?.();
                }}
                className={`mt-2.5 inline-flex items-center gap-1 rounded-lg px-2.5 py-1.5 text-xs font-semibold transition ${style.actionBtn}`}
              >
                {options.actionLabel}
                <ArrowUpRight size={13} />
              </button>
            )}
          </div>

          <button
            type="button"
            onClick={(event) => {
              event.stopPropagation();
              toast.dismiss(id);
            }}
            aria-label="Đóng thông báo"
            className="-mr-1 -mt-0.5 flex h-7 w-7 shrink-0 items-center justify-center rounded-lg text-slate-400 transition hover:bg-white/10 hover:text-white"
          >
            <X size={15} />
          </button>
        </div>

        <div className="absolute bottom-0 left-0 h-[3px] w-full bg-white/[0.08]">
          <div
            data-toast-bar
            className={`h-full origin-left bg-gradient-to-r ${style.bar}`}
            style={{ animation: `toast-shrink ${duration}ms linear forwards` }}
          />
        </div>
      </article>
    ),
    { duration, position: 'top-right' }
  );
}

export const appToast = {
  success: (message: string, options?: ToastOptions) =>
    renderToast('success', message, options),
  error: (message: string, options?: ToastOptions) =>
    renderToast('error', message, options),
  warning: (message: string, options?: ToastOptions) =>
    renderToast('warning', message, options),
  info: (message: string, options?: ToastOptions) =>
    renderToast('info', message, options),
  notification: (title: string, message: string, options?: Omit<ToastOptions, 'title'>) =>
    renderToast('notification', message, { ...options, title }),
  dismiss: (id?: string | number) => toast.dismiss(id),
};

export function getApiErrorMessage(error: unknown, fallback = 'Có lỗi xảy ra. Vui lòng thử lại.'): string {
  if (error instanceof Error && error.message.trim()) return error.message;
  if (typeof error === 'object' && error !== null && 'message' in error) {
    const message = (error as { message?: unknown }).message;
    if (typeof message === 'string' && message.trim()) return message;
  }
  return fallback;
}
