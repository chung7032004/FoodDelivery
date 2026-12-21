import { ReactNode } from 'react';
import { ArrowUpRight, ChevronLeft, ChevronRight, Inbox, LoaderCircle } from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { Link } from 'react-router-dom';

export function PageHeader({
  eyebrow,
  title,
  description,
  action,
  accent = 'orange',
}: {
  eyebrow?: string;
  title: string;
  description?: string;
  action?: ReactNode;
  accent?: 'orange' | 'sky' | 'emerald';
}) {
  const accentText = {
    orange: 'text-orange-600',
    sky: 'text-sky-600',
    emerald: 'text-emerald-600',
  }[accent];

  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-4">
      <div className="min-w-0">
        <p className={`mb-1.5 text-[11px] font-bold uppercase tracking-[0.16em] ${accentText}`}>
          {eyebrow || 'EatRush / Quản trị'}
        </p>
        <h1 className="font-display text-2xl font-extrabold tracking-tight text-slate-900 sm:text-3xl">
          {title}
        </h1>
        {description && (
          <p className="mt-1.5 max-w-2xl text-sm leading-relaxed text-slate-500">{description}</p>
        )}
      </div>
      {action && <div className="flex shrink-0 flex-wrap items-center gap-2.5">{action}</div>}
    </div>
  );
}

export function Panel({
  title,
  subtitle,
  action,
  children,
  className = '',
}: {
  title?: string;
  subtitle?: string;
  action?: ReactNode;
  children: ReactNode;
  className?: string;
}) {
  const hasHeader = Boolean(title || subtitle || action);
  return (
    <section
      className={`overflow-hidden rounded-2xl border border-slate-200/80 bg-white shadow-sm ${className}`}
    >
      {hasHeader && (
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 px-5 py-4">
          <div className="min-w-0">
            {title && (
              <h2 className="font-display text-base font-bold tracking-tight text-slate-900">
                {title}
              </h2>
            )}
            {subtitle && <p className="mt-0.5 text-xs text-slate-500">{subtitle}</p>}
          </div>
          {action && <div className="flex shrink-0 items-center gap-2">{action}</div>}
        </div>
      )}
      {children}
    </section>
  );
}

export function StatCard({
  label,
  value,
  detail,
  icon: Icon,
  tone = 'orange',
  href,
}: {
  label: string;
  value: string | number;
  detail: string;
  icon: LucideIcon;
  tone?: 'orange' | 'blue' | 'green' | 'purple' | 'amber' | 'rose';
  href?: string;
}) {
  const tones = {
    orange: 'bg-orange-50 text-orange-600 ring-1 ring-orange-100',
    blue: 'bg-sky-50 text-sky-600 ring-1 ring-sky-100',
    green: 'bg-emerald-50 text-emerald-600 ring-1 ring-emerald-100',
    purple: 'bg-violet-50 text-violet-600 ring-1 ring-violet-100',
    amber: 'bg-amber-50 text-amber-600 ring-1 ring-amber-100',
    rose: 'bg-rose-50 text-rose-600 ring-1 ring-rose-100',
  };

  const content = (
    <div className="group h-full rounded-2xl border border-slate-200/80 bg-white p-5 shadow-sm transition-all duration-200 hover:-translate-y-0.5 hover:border-slate-300 hover:shadow-md">
      <div className="mb-4 flex items-start justify-between gap-3">
        <span className={`inline-flex h-11 w-11 items-center justify-center rounded-xl ${tones[tone]}`}>
          <Icon size={20} strokeWidth={2} />
        </span>
        {href && (
          <span className="inline-flex h-8 w-8 items-center justify-center rounded-lg text-slate-400 transition group-hover:bg-slate-100 group-hover:text-slate-700">
            <ArrowUpRight size={17} />
          </span>
        )}
      </div>
      <p className="font-display text-2xl font-extrabold tabular-nums tracking-tight text-slate-900 sm:text-3xl">
        {value}
      </p>
      <p className="mt-1 text-sm font-semibold text-slate-800">{label}</p>
      <p className="mt-1 text-xs leading-relaxed text-slate-500">{detail}</p>
    </div>
  );

  return href ? (
    <Link to={href} className="block h-full">
      {content}
    </Link>
  ) : (
    content
  );
}

export function ProgressBar({
  label,
  value,
  color = 'bg-orange-500',
}: {
  label: string;
  value: number;
  color?: string;
}) {
  const safeValue = Math.max(0, Math.min(100, Math.round(value)));
  return (
    <div>
      <div className="mb-1.5 flex items-center justify-between text-xs font-semibold">
        <span className="text-slate-700">{label}</span>
        <span className="tabular-nums text-slate-500">{safeValue}%</span>
      </div>
      <div className="h-2 overflow-hidden rounded-full bg-slate-100">
        <div
          className={`h-full rounded-full transition-all duration-500 ${color}`}
          style={{ width: `${safeValue}%` }}
        />
      </div>
    </div>
  );
}

export function PanelLink({ to, children }: { to: string; children: ReactNode }) {
  return (
    <Link
      to={to}
      className="inline-flex items-center gap-1 rounded-lg px-2 py-1 text-xs font-bold text-orange-600 transition hover:bg-orange-50 hover:text-orange-700"
    >
      {children}
      <ChevronRight size={14} />
    </Link>
  );
}

export function LoadingState({ message = 'Đang tải dữ liệu...' }: { message?: string }) {
  return (
    <div className="flex flex-col items-center justify-center gap-2.5 px-5 py-12 text-center text-sm text-slate-500">
      <LoaderCircle size={22} className="animate-spin text-orange-500" />
      <span>{message}</span>
    </div>
  );
}

export function EmptyState({
  icon: Icon = Inbox,
  title,
  description,
  action,
}: {
  icon?: LucideIcon;
  title: string;
  description?: string;
  action?: ReactNode;
}) {
  return (
    <div className="flex flex-col items-center justify-center px-5 py-12 text-center">
      <span className="mb-3 flex h-12 w-12 items-center justify-center rounded-2xl bg-slate-100 text-slate-400">
        <Icon size={22} />
      </span>
      <p className="text-sm font-semibold text-slate-800">{title}</p>
      {description && <p className="mt-1 max-w-md text-xs leading-relaxed text-slate-500">{description}</p>}
      {action && <div className="mt-4">{action}</div>}
    </div>
  );
}

export function PaginationBar({
  page,
  totalPages,
  totalCount,
  itemLabel = 'mục',
  onPageChange,
}: {
  page: number;
  totalPages: number;
  totalCount?: number;
  itemLabel?: string;
  onPageChange: (nextPage: number) => void;
}) {
  const safeTotalPages = Math.max(1, totalPages || 1);
  return (
    <div className="flex flex-wrap items-center justify-between gap-3 border-t border-slate-100 bg-slate-50/60 px-5 py-3.5 text-xs text-slate-500">
      <span>
        Trang <strong className="font-bold text-slate-800">{page}</strong> / {safeTotalPages}
        {typeof totalCount === 'number' && (
          <span className="ml-2 text-slate-400">
            · Tổng <strong className="font-semibold text-slate-700">{totalCount}</strong> {itemLabel}
          </span>
        )}
      </span>
      <div className="flex items-center gap-1.5">
        <button
          type="button"
          disabled={page <= 1}
          onClick={() => onPageChange(page - 1)}
          className="inline-flex items-center gap-1 rounded-lg border border-slate-200 bg-white px-3 py-1.5 font-semibold text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40"
        >
          <ChevronLeft size={14} />
          Trước
        </button>
        <button
          type="button"
          disabled={page >= safeTotalPages}
          onClick={() => onPageChange(page + 1)}
          className="inline-flex items-center gap-1 rounded-lg border border-slate-200 bg-white px-3 py-1.5 font-semibold text-slate-700 transition hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-40"
        >
          Sau
          <ChevronRight size={14} />
        </button>
      </div>
    </div>
  );
}
