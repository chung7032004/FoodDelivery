import { useEffect, useRef, useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import {
  Bot,
  Loader2,
  LogIn,
  RotateCcw,
  Send,
  Sparkles,
  X,
} from "lucide-react";
import { useAuth } from "@/contexts/AuthContext";
import { aiAssistantService } from "@/services/aiAssistant.service";
import type { AiChatMessage, AiSuggestedProduct } from "@/types";
import { appToast, getApiErrorMessage } from "@/utils/toast";
import { AiOrderDraftCard } from "./AiOrderDraftCard";
import { AiProductSuggestionList } from "./AiProductSuggestionList";

const HIDDEN_ROUTE_PREFIXES = [
  "/admin",
  "/restaurant",
  "/shipper",
  "/login",
  "/register",
  "/send-otp",
  "/reset-password",
];

const STARTER_PROMPTS = [
  "Trưa nay ăn gì ngon dưới 60k?",
  "Đặt lại đơn gần nhất giúp mình",
  "Đơn của mình tới đâu rồi?",
  "Gợi ý quán gần tôi đang có mã giảm giá",
];

export function AiOrderChatWidget() {
  const { isAuthenticated, user } = useAuth();
  const location = useLocation();
  const navigate = useNavigate();

  const [isOpen, setIsOpen] = useState(false);
  const [sessionId, setSessionId] = useState<string | null>(null);
  const [messages, setMessages] = useState<AiChatMessage[]>([]);
  const [quickReplies, setQuickReplies] = useState<string[]>(STARTER_PROMPTS);
  const [activeProvider, setActiveProvider] = useState<string | null>(null);
  const [inputValue, setInputValue] = useState("");
  const [isLoadingHistory, setIsLoadingHistory] = useState(false);
  const [isSending, setIsSending] = useState(false);
  const [historyLoaded, setHistoryLoaded] = useState(false);

  const scrollRef = useRef<HTMLDivElement | null>(null);
  const inputRef = useRef<HTMLInputElement | null>(null);

  const isHiddenRoute = HIDDEN_ROUTE_PREFIXES.some((prefix) =>
    location.pathname.startsWith(prefix),
  );

  // Reset local state on logout / user change
  useEffect(() => {
    setSessionId(null);
    setMessages([]);
    setQuickReplies(STARTER_PROMPTS);
    setActiveProvider(null);
    setHistoryLoaded(false);
  }, [user?.id]);

  // Load latest persisted PostgreSQL session on first open
  useEffect(() => {
    if (!isOpen || !isAuthenticated || historyLoaded) return;

    let active = true;
    setIsLoadingHistory(true);
    aiAssistantService
      .getLatestSession(40)
      .then((session) => {
        if (!active) return;
        if (session) {
          setSessionId(session.id);
          setMessages(session.messages || []);
          const lastAssistant = [...(session.messages || [])]
            .reverse()
            .find((m) => m.role === "assistant");
          if (lastAssistant?.provider_name) {
            setActiveProvider(lastAssistant.provider_name);
          }
        }
        setHistoryLoaded(true);
      })
      .catch(() => {
        // Silent fail on initial load so user can still start a new conversation
        if (active) setHistoryLoaded(true);
      })
      .finally(() => {
        if (active) setIsLoadingHistory(false);
      });

    return () => {
      active = false;
    };
  }, [isOpen, isAuthenticated, historyLoaded]);

  useEffect(() => {
    if (isOpen && scrollRef.current) {
      scrollRef.current.scrollTop = scrollRef.current.scrollHeight;
    }
  }, [isOpen, messages, isSending]);

  useEffect(() => {
    if (isOpen && isAuthenticated) {
      inputRef.current?.focus();
    }
  }, [isOpen, isAuthenticated]);

  if (isHiddenRoute) return null;

  const sendMessage = async (text: string) => {
    const trimmed = text.trim();
    if (!trimmed || isSending) return;

    const optimisticUserMsg: AiChatMessage = {
      id: `local-user-${Date.now()}`,
      role: "user",
      content: trimmed,
      suggested_products: [],
      order_draft: null,
      warnings: [],
      created_at: new Date().toISOString(),
    };

    setMessages((prev) => [...prev, optimisticUserMsg]);
    setInputValue("");
    setIsSending(true);

    try {
      const res = await aiAssistantService.chat({
        session_id: sessionId,
        message: trimmed,
      });

      setSessionId(res.session_id);
      setActiveProvider(res.provider_name);
      if (res.quick_replies?.length) {
        setQuickReplies(res.quick_replies);
      }

      const assistantMsg: AiChatMessage = {
        id: `local-assistant-${Date.now()}`,
        role: "assistant",
        content: res.reply_text,
        provider_name: res.provider_name,
        model_name: res.model,
        suggested_products: res.suggested_products || [],
        order_draft: res.order_draft,
        warnings: res.warnings || [],
        created_at: new Date().toISOString(),
      };

      setMessages((prev) => [...prev, assistantMsg]);
    } catch (error) {
      appToast.error(getApiErrorMessage(error, "Trợ lý AI tạm thời không phản hồi."));
      // Remove optimistic message on failure and restore input so user can retry easily
      setMessages((prev) => prev.filter((m) => m.id !== optimisticUserMsg.id));
      setInputValue(trimmed);
    } finally {
      setIsSending(false);
    }
  };

  const handleSelectProduct = (product: AiSuggestedProduct) => {
    void sendMessage(`Lên đơn 1 phần "${product.name}" ở quán "${product.restaurant_name}" giúp mình`);
  };

  const handleNewSession = () => {
    setSessionId(null);
    setMessages([]);
    setQuickReplies(STARTER_PROMPTS);
    setActiveProvider(null);
  };

  return (
    <div className="fixed bottom-4 right-4 z-[60] flex flex-col items-end sm:bottom-5 sm:right-5">
      {isOpen && (
        <section
          aria-label="Trợ lý đặt món EatRush AI"
          className="mb-3 flex h-[min(600px,calc(100dvh-160px))] w-[min(410px,calc(100vw-24px))] flex-col overflow-hidden rounded-3xl border border-slate-200 bg-slate-50 shadow-[0_24px_60px_rgba(15,23,42,0.22)]"
        >
          {/* Header */}
          <header className="flex items-center justify-between gap-2 bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-4 py-3 text-white">
            <div className="flex items-center gap-2.5">
              <div className="flex h-9 w-9 items-center justify-center rounded-2xl bg-white/20 backdrop-blur-xs">
                <Sparkles size={18} />
              </div>
              <div>
                <h2 className="text-[14px] font-bold leading-tight">Trợ lý EatRush AI</h2>
                <p className="text-[11px] text-orange-100">
                  {activeProvider
                    ? `Đang dùng ${activeProvider}`
                    : "Chat tự nhiên · Lên đơn & thanh toán 1 chạm"}
                </p>
              </div>
            </div>

            <div className="flex items-center gap-1">
              {isAuthenticated && messages.length > 0 && (
                <button
                  type="button"
                  title="Bắt đầu cuộc trò chuyện mới"
                  onClick={handleNewSession}
                  className="flex h-8 w-8 items-center justify-center rounded-xl text-white/90 transition hover:bg-white/20"
                >
                  <RotateCcw size={15} />
                </button>
              )}
              <button
                type="button"
                aria-label="Đóng trợ lý AI"
                onClick={() => setIsOpen(false)}
                className="flex h-8 w-8 items-center justify-center rounded-xl text-white/90 transition hover:bg-white/20"
              >
                <X size={17} />
              </button>
            </div>
          </header>

          {/* Body */}
          {!isAuthenticated ? (
            <div className="flex flex-1 flex-col items-center justify-center p-6 text-center">
              <div className="flex h-14 w-14 items-center justify-center rounded-2xl bg-orange-100 text-[#E8441A]">
                <Bot size={28} />
              </div>
              <h3 className="mt-4 text-[15px] font-bold text-slate-900">
                Đặt đồ ăn siêu nhanh cùng AI
              </h3>
              <p className="mt-1.5 text-[12.5px] leading-relaxed text-slate-500">
                Đăng nhập để AI tìm món theo khẩu vị, tự tính phí ship, áp mã giảm giá tốt nhất và lên đơn sẵn cho bạn xác nhận.
              </p>
              <button
                type="button"
                onClick={() => {
                  setIsOpen(false);
                  navigate("/login");
                }}
                className="mt-5 inline-flex items-center gap-2 rounded-xl bg-[#E8441A] px-5 py-2.5 text-[13px] font-bold text-white shadow-sm transition hover:bg-[#CC3A15]"
              >
                <LogIn size={15} />
                Đăng nhập ngay
              </button>
            </div>
          ) : (
            <>
              <div
                ref={scrollRef}
                className="flex-1 space-y-3 overflow-y-auto px-3.5 py-3.5"
              >
                {isLoadingHistory ? (
                  <div className="flex h-full items-center justify-center text-xs text-slate-500">
                    <Loader2 className="mr-2 h-4 w-4 animate-spin text-[#E8441A]" />
                    Đang tải lịch sử trò chuyện...
                  </div>
                ) : messages.length === 0 ? (
                  <div className="rounded-2xl border border-orange-100 bg-white p-4 shadow-xs">
                    <p className="text-[13.5px] font-bold text-slate-900">
                      Chào {user?.name || "bạn"}! Hôm nay bạn muốn ăn gì?
                    </p>
                    <p className="mt-1 text-[12px] leading-relaxed text-slate-500">
                      Hãy nhắn nhu cầu của bạn (món ăn, ngân sách, giao nhanh/tiêu chuẩn, COD hoặc VNPay). Mình sẽ tự tìm quán ngon, áp voucher tốt nhất và lên sẵn thẻ xác nhận đơn ngay tại đây.
                    </p>
                    <div className="mt-3 flex flex-wrap gap-1.5">
                      {STARTER_PROMPTS.map((prompt) => (
                        <button
                          key={prompt}
                          type="button"
                          onClick={() => void sendMessage(prompt)}
                          className="rounded-full border border-orange-200 bg-orange-50/70 px-3 py-1.5 text-left text-[11.5px] font-medium text-[#CC3A15] transition hover:bg-[#E8441A] hover:text-white"
                        >
                          {prompt}
                        </button>
                      ))}
                    </div>
                  </div>
                ) : (
                  messages.map((msg) => {
                    const isUser = msg.role === "user";
                    return (
                      <div
                        key={msg.id}
                        className={`flex flex-col ${isUser ? "items-end" : "items-start"}`}
                      >
                        <div
                          className={`max-w-[88%] whitespace-pre-wrap rounded-2xl px-3.5 py-2.5 text-[13px] leading-relaxed ${
                            isUser
                              ? "rounded-br-md bg-[#E8441A] text-white shadow-xs"
                              : "rounded-bl-md border border-slate-200 bg-white text-slate-800 shadow-xs"
                          }`}
                        >
                          {msg.content}
                        </div>

                        {!isUser && msg.warnings.length > 0 && (
                          <div className="mt-1.5 max-w-[92%] rounded-xl border border-amber-200 bg-amber-50 px-3 py-1.5 text-[11.5px] text-amber-800">
                            {msg.warnings.map((w, i) => (
                              <p key={i}>• {w}</p>
                            ))}
                          </div>
                        )}

                        {!isUser && msg.suggested_products.length > 0 && !msg.order_draft && (
                          <div className="w-full max-w-[96%]">
                            <AiProductSuggestionList
                              products={msg.suggested_products}
                              disabled={isSending}
                              onSelectProduct={handleSelectProduct}
                            />
                          </div>
                        )}

                        {!isUser && msg.order_draft && (
                          <div className="w-full max-w-[98%]">
                            <AiOrderDraftCard
                              initialDraft={msg.order_draft}
                              sessionId={sessionId}
                            />
                          </div>
                        )}
                      </div>
                    );
                  })
                )}

                {isSending && (
                  <div className="flex items-center gap-2 rounded-2xl border border-slate-200 bg-white px-3.5 py-2.5 text-[12px] text-slate-500 shadow-xs w-fit">
                    <Loader2 className="h-3.5 w-3.5 animate-spin text-[#E8441A]" />
                    Đang tìm món và tính ưu đãi tốt nhất...
                  </div>
                )}
              </div>

              {/* Quick replies */}
              {messages.length > 0 && quickReplies.length > 0 && !isSending && (
                <div className="flex gap-1.5 overflow-x-auto border-t border-slate-100 bg-white px-3 py-2">
                  {quickReplies.map((chip) => (
                    <button
                      key={chip}
                      type="button"
                      onClick={() => void sendMessage(chip)}
                      className="shrink-0 rounded-full border border-slate-200 bg-slate-50 px-2.5 py-1 text-[11px] font-medium text-slate-700 transition hover:border-orange-300 hover:bg-orange-50 hover:text-[#E8441A]"
                    >
                      {chip}
                    </button>
                  ))}
                </div>
              )}

              {/* Input form */}
              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  void sendMessage(inputValue);
                }}
                className="flex items-center gap-2 border-t border-slate-200 bg-white px-3 py-2.5"
              >
                <input
                  ref={inputRef}
                  type="text"
                  value={inputValue}
                  disabled={isSending}
                  onChange={(e) => setInputValue(e.target.value)}
                  placeholder="Nhắn món muốn đặt (vd: 2 cơm sườn, VNPay)..."
                  className="flex-1 rounded-xl border border-slate-200 bg-slate-50 px-3 py-2 text-[12.5px] text-slate-900 placeholder:text-slate-400 focus:border-[#E8441A] focus:bg-white focus:outline-none disabled:opacity-60"
                />
                <button
                  type="submit"
                  disabled={isSending || !inputValue.trim()}
                  aria-label="Gửi tin nhắn"
                  className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-[#E8441A] text-white shadow-xs transition hover:bg-[#CC3A15] disabled:cursor-not-allowed disabled:opacity-50"
                >
                  <Send size={15} />
                </button>
              </form>
            </>
          )}
        </section>
      )}

      {/* Floating Toggle Button */}
      <button
        type="button"
        onClick={() => setIsOpen((prev) => !prev)}
        className="group flex items-center gap-2 rounded-full bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-4 py-3 text-white shadow-[0_12px_30px_rgba(232,68,26,0.38)] transition hover:scale-[1.03] active:scale-[0.98]"
      >
        {isOpen ? (
          <X size={20} />
        ) : (
          <>
            <Sparkles size={19} className="transition group-hover:rotate-12" />
            <span className="text-[13px] font-bold">Đặt món bằng AI</span>
          </>
        )}
      </button>
    </div>
  );
}
