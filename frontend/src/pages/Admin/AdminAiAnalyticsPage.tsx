import { useCallback, useEffect, useState } from 'react';
import {
  Activity,
  Bot,
  CheckCircle2,
  Cpu,
  Database,
  DollarSign,
  FileCheck2,
  Loader2,
  MessageSquareText,
  RefreshCw,
  Sparkles,
  TrendingUp,
  Zap,
} from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import {
  LoadingState,
  PageHeader,
  Panel,
  ProgressBar,
  StatCard,
} from '@/components/admin/AdminUI';
import { aiAssistantService } from '@/services/aiAssistant.service';
import type {
  AiEmbeddingSyncResponse,
  AiMetricsSummary,
  AiServiceHealth,
} from '@/types';
import { appToast, getApiErrorMessage } from '@/utils/toast';

function formatVnd(value: number): string {
  return `${Math.round(value).toLocaleString('vi-VN')}đ`;
}

export default function AdminAiAnalyticsPage() {
  const [metrics, setMetrics] = useState<AiMetricsSummary | null>(null);
  const [health, setHealth] = useState<AiServiceHealth | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [syncing, setSyncing] = useState(false);
  const [lastSync, setLastSync] = useState<AiEmbeddingSyncResponse | null>(null);

  const loadData = useCallback(async (showToastOnError = false) => {
    setLoading(true);
    setError('');
    try {
      const [metricsData, healthData] = await Promise.all([
        aiAssistantService.getMetrics(),
        aiAssistantService.getHealth(),
      ]);
      setMetrics(metricsData);
      setHealth(healthData);
    } catch (err) {
      const msg = getApiErrorMessage(err, 'Không thể kết nối đến AI Service.');
      setError(msg);
      if (showToastOnError) {
        appToast.error(msg);
      }
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadData(false);
  }, [loadData]);

  const handleSyncEmbeddings = async () => {
    if (syncing) return;
    setSyncing(true);
    try {
      const result = await aiAssistantService.syncEmbeddings(500);
      setLastSync(result);
      const deletedNote =
        result.deleted_orphans && result.deleted_orphans > 0
          ? `, dọn ${result.deleted_orphans} vector món đã xóa`
          : '';
      appToast.success(
        `Đã kiểm tra ${result.checked} món: tạo mới ${result.embedded} vector, dùng cache ${result.skipped_cached} món${deletedNote}.`,
        { title: 'Đồng bộ Embeddings thành công' },
      );
      void loadData(false);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Đồng bộ Embeddings thất bại.'));
    } finally {
      setSyncing(false);
    }
  };

  const totalProviderCalls = metrics
    ? Object.values(metrics.provider_usage).reduce((sum, count) => sum + count, 0)
    : 0;

  const chatToDraftRate =
    metrics && metrics.total_chat_turns > 0
      ? Math.round((metrics.total_drafts_created / metrics.total_chat_turns) * 100)
      : 0;

  const draftToOrderRate = metrics ? Math.round(metrics.draft_to_order_conversion_rate) : 0;

  const overallChatToOrderRate =
    metrics && metrics.total_chat_turns > 0
      ? Math.round((metrics.total_orders_confirmed / metrics.total_chat_turns) * 100)
      : 0;

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="EatRush / Trí tuệ nhân tạo"
        title="Quản trị & Phân tích AI"
        description="Theo dõi tỷ lệ chuyển đổi từ hội thoại sang đơn hàng, hiệu suất đa nhà cung cấp LLM (Gemini / Groq / OpenAI) và đồng bộ vector tìm kiếm ngữ nghĩa."
        action={
          <>
            <button
              type="button"
              disabled={loading}
              onClick={() => void loadData(true)}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2.5 text-sm font-semibold text-slate-700 shadow-xs transition hover:bg-slate-50 disabled:opacity-50"
            >
              <RefreshCw size={15} className={loading ? 'animate-spin' : ''} />
              Làm mới
            </button>
            <button
              type="button"
              disabled={syncing || loading}
              onClick={handleSyncEmbeddings}
              className="inline-flex items-center gap-2 rounded-xl bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-4 py-2.5 text-sm font-bold text-white shadow-sm shadow-orange-500/20 transition hover:brightness-105 disabled:cursor-not-allowed disabled:opacity-60"
            >
              {syncing ? (
                <>
                  <Loader2 size={15} className="animate-spin" />
                  Đang đồng bộ...
                </>
              ) : (
                <>
                  <Database size={15} />
                  Đồng bộ Embeddings (pgvector)
                </>
              )}
            </button>
          </>
        }
      />

      {loading && !metrics ? (
        <LoadingState message="Đang tải số liệu phân tích từ AI Service..." />
      ) : error && !metrics ? (
        <Panel title="Không thể kết nối AI Service" subtitle="Kiểm tra biến VITE_AI_API_URL và tiến trình FastAPI (ai-service)">
          <div className="p-6">
            <p className="text-sm text-red-600">{error}</p>
            <button
              type="button"
              onClick={() => void loadData(true)}
              className="mt-4 inline-flex items-center gap-2 rounded-xl bg-slate-900 px-4 py-2 text-xs font-bold text-white hover:bg-slate-800"
            >
              <RefreshCw size={14} />
              Thử kết nối lại
            </button>
          </div>
        </Panel>
      ) : (
        <div className="space-y-6">
          {/* Top KPI Cards */}
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard
              label="Tổng lượt chat AI"
              value={metrics?.total_chat_turns ?? 0}
              detail={`Độ trễ trung bình: ${Math.round(metrics?.avg_chat_latency_ms ?? 0)} ms`}
              icon={MessageSquareText}
              tone="orange"
            />
            <StatCard
              label="Đơn nháp AI đã dựng"
              value={metrics?.total_drafts_created ?? 0}
              detail={`Chỉnh sửa 0-token trên UI: ${metrics?.total_drafts_recalculated ?? 0} lượt`}
              icon={FileCheck2}
              tone="blue"
            />
            <StatCard
              label="Tỷ lệ chốt đơn từ Draft"
              value={`${(metrics?.draft_to_order_conversion_rate ?? 0).toFixed(1)}%`}
              detail={`${metrics?.total_orders_confirmed ?? 0} đơn đã xác nhận thành công`}
              icon={TrendingUp}
              tone="green"
            />
            <StatCard
              label="Doanh thu GMV từ AI"
              value={formatVnd(metrics?.total_confirmed_gmv ?? 0)}
              detail="Tổng giá trị đơn hàng đặt qua trợ lý AI"
              icon={DollarSign}
              tone="purple"
            />
          </div>

          {/* Sync result banner */}
          {lastSync && (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-emerald-200 bg-emerald-50 px-5 py-3.5 text-sm text-emerald-900">
              <div className="flex items-center gap-2.5">
                <CheckCircle2 size={18} className="shrink-0 text-emerald-600" />
                <span>
                  Kết quả đồng bộ gần nhất: kiểm tra <strong>{lastSync.checked}</strong> món,
                  tạo mới <strong>{lastSync.embedded}</strong> vector, giữ cache{' '}
                  <strong>{lastSync.skipped_cached}</strong> món chưa thay đổi
                  {typeof lastSync.deleted_orphans === 'number' && lastSync.deleted_orphans > 0 && (
                    <>
                      , dọn <strong>{lastSync.deleted_orphans}</strong> vector món đã xóa
                    </>
                  )}
                  .
                </span>
              </div>
              <span className="rounded-full bg-emerald-100 px-2.5 py-0.5 text-xs font-bold text-emerald-800">
                pgvector: {lastSync.pgvector_enabled ? 'Đang bật' : 'Fallback JSON Cosine'}
              </span>
            </div>
          )}

          {/* Middle Grid: Funnel + Provider Usage */}
          <div className="grid grid-cols-1 gap-6 lg:grid-cols-2">
            <Panel
              title="Phễu chuyển đổi Chat → Chốt đơn"
              subtitle="Đo lường hiệu quả gợi ý món & lên đơn nháp của trợ lý AI"
            >
              <div className="space-y-5 p-5">
                <ProgressBar
                  label={`1. Lượt hỏi chuyện AI (${metrics?.total_chat_turns ?? 0} lượt)`}
                  value={metrics && metrics.total_chat_turns > 0 ? 100 : 0}
                  color="bg-slate-800"
                />
                <ProgressBar
                  label={`2. Tạo được Đơn nháp (${metrics?.total_drafts_created ?? 0} đơn nháp)`}
                  value={chatToDraftRate}
                  color="bg-sky-500"
                />
                <ProgressBar
                  label={`3. Khách bấm Xác nhận đặt đơn (${metrics?.total_orders_confirmed ?? 0} đơn / ${metrics?.total_drafts_created ?? 0} nháp)`}
                  value={draftToOrderRate}
                  color="bg-emerald-500"
                />
                <ProgressBar
                  label={`Tỷ lệ chuyển đổi tổng (Đơn chốt / Tổng lượt chat)`}
                  value={overallChatToOrderRate}
                  color="bg-orange-500"
                />

                <div className="rounded-xl border border-slate-100 bg-slate-50 p-3.5 text-xs text-slate-600">
                  <div className="flex items-center gap-2 font-semibold text-slate-800">
                    <Zap size={14} className="text-amber-500" />
                    Tối ưu chi phí token
                  </div>
                  <p className="mt-1 leading-relaxed">
                    Khách đã chỉnh sửa đơn nháp trực tiếp trên thẻ UI{' '}
                    <strong className="text-slate-900">
                      {metrics?.total_drafts_recalculated ?? 0} lần
                    </strong>{' '}
                    (tăng/giảm món, đổi địa chỉ, đổi COD/VNPay/Ví) mà <strong>không tốn thêm token LLM</strong>.
                  </p>
                </div>
              </div>
            </Panel>

            <Panel
              title="Phân bổ nhà cung cấp LLM"
              subtitle="Thống kê lưu lượng xử lý giữa Gemini (chính) và Groq / OpenAI (dự phòng)"
            >
              <div className="space-y-4 p-5">
                {totalProviderCalls === 0 ? (
                  <div className="rounded-xl border border-dashed border-slate-200 py-8 text-center text-sm text-slate-500">
                    Chưa có lượt gọi LLM nào được ghi nhận.
                  </div>
                ) : (
                  Object.entries(metrics?.provider_usage ?? {})
                    .sort(([, a], [, b]) => b - a)
                    .map(([providerName, count], index) => {
                      const pct = Math.round((count / totalProviderCalls) * 100);
                      const colors = ['bg-orange-500', 'bg-sky-500', 'bg-violet-500', 'bg-emerald-500'];
                      return (
                        <ProgressBar
                          key={providerName}
                          label={`${providerName} (${count} lượt)`}
                          value={pct}
                          color={colors[index % colors.length]}
                        />
                      );
                    })
                )}

                {/* Live Provider Health List */}
                {health && (
                  <div className="border-t border-slate-100 pt-4">
                    <p className="mb-2.5 flex items-center gap-1.5 text-xs font-bold uppercase tracking-wider text-slate-400">
                      <Cpu size={13} />
                      Trạng thái Provider thời gian thực
                    </p>
                    <div className="space-y-2">
                      {health.providers.length === 0 ? (
                        <p className="text-xs text-amber-700">
                          Chưa có provider nào có API key hợp lệ trong `ai-service/.env`.
                        </p>
                      ) : (
                        health.providers.map((provider) => (
                          <div
                            key={`${provider.name}-${provider.model}`}
                            className="flex items-center justify-between gap-3 rounded-xl border border-slate-200/80 bg-slate-50/70 px-3.5 py-2.5"
                          >
                            <div className="min-w-0">
                              <div className="flex items-center gap-2">
                                <span className="inline-flex h-5 w-5 items-center justify-center rounded-md bg-slate-200 text-[11px] font-bold text-slate-700">
                                  #{provider.priority}
                                </span>
                                <span className="truncate text-sm font-bold text-slate-900">
                                  {provider.name}
                                </span>
                              </div>
                              <p className="mt-0.5 truncate font-mono text-[11.5px] text-slate-500">
                                {provider.model} ({provider.kind})
                              </p>
                            </div>
                            <span
                              className={`shrink-0 rounded-full px-2.5 py-1 text-[11px] font-bold ${
                                provider.in_cooldown
                                  ? 'bg-amber-100 text-amber-800'
                                  : 'bg-emerald-100 text-emerald-700'
                              }`}
                            >
                              {provider.in_cooldown ? 'Đang Cooldown (429)' : 'Sẵn sàng'}
                            </span>
                          </div>
                        ))
                      )}
                    </div>
                  </div>
                )}
              </div>
            </Panel>
          </div>

          {/* Infrastructure Health Panel */}
          <Panel
            title="Hạ tầng AI & Tìm kiếm ngữ nghĩa"
            subtitle="Tình trạng kết nối PostgreSQL, pgvector và bộ công cụ của EatRush AI Service"
          >
            <div className="grid grid-cols-1 gap-4 p-5 sm:grid-cols-3">
              <div className="rounded-xl border border-slate-200/80 bg-slate-50/60 p-4">
                <div className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-slate-500">
                  <Database size={14} className="text-orange-500" />
                  Lưu trữ lịch sử chat
                </div>
                <p className="mt-2 font-display text-lg font-extrabold text-slate-900">
                  {health?.storage === 'postgresql' ? 'PostgreSQL' : 'In-Memory'}
                </p>
                <p className="mt-1 text-xs text-slate-500">
                  {health?.storage === 'postgresql'
                    ? 'Đang lưu bền vững trên PostgreSQL / Neon.'
                    : 'Chưa cấu hình DATABASE_URL; đang chạy bộ nhớ tạm.'}
                </p>
              </div>

              <div className="rounded-xl border border-slate-200/80 bg-slate-50/60 p-4">
                <div className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-slate-500">
                  <Sparkles size={14} className="text-sky-500" />
                  Tìm kiếm ngữ nghĩa (pgvector)
                </div>
                <p className="mt-2 font-display text-lg font-extrabold text-slate-900">
                  {health?.semantic_search_enabled
                    ? health.pgvector_enabled
                      ? 'pgvector Active'
                      : 'Hybrid Cosine Active'
                    : 'Chưa bật'}
                </p>
                <p className="mt-1 text-xs text-slate-500">
                  Bấm nút "Đồng bộ Embeddings" sau khi thêm/sửa nhiều món mới để cập nhật vector.
                </p>
              </div>

              <div className="rounded-xl border border-slate-200/80 bg-slate-50/60 p-4">
                <div className="flex items-center gap-2 text-xs font-bold uppercase tracking-wider text-slate-500">
                  <Activity size={14} className="text-emerald-500" />
                  Công cụ AI (6 Tools)
                </div>
                <p className="mt-2 flex items-center gap-1.5 font-display text-lg font-extrabold text-slate-900">
                  <Bot size={18} className="text-emerald-600" />
                  Đầy đủ nghiệp vụ
                </p>
                <p className="mt-1 text-xs text-slate-500">
                  Tìm món, địa chỉ, voucher, dựng đơn nháp, lịch sử đặt lại đơn cũ và tra cứu đơn đang giao.
                </p>
              </div>
            </div>
          </Panel>
        </div>
      )}
    </AdminLayout>
  );
}
