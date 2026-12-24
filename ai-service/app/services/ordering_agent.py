from __future__ import annotations

import json
import logging
import time

from app.core.config import Settings
from app.db.analytics import AiAnalyticsRepository
from app.db.repository import ChatHistoryRepository
from app.llm.router import LlmRouterService
from app.models.chat import AiChatResponse
from app.models.llm import LlmChatRequest, LlmMessage, LlmMessageRole
from app.models.ordering import OrderDraft, SuggestedProduct
from app.services.auth_service import AuthenticatedUser
from app.services.order_tools import AiOrderToolsService

logger = logging.getLogger(__name__)


SYSTEM_PROMPT_TEMPLATE = """Bạn là trợ lý đặt đồ ăn thông minh của nền tảng EatRush (tiếng Việt, thân thiện, ngắn gọn, chính xác).

MỤC TIÊU:
Giúp khách hàng tìm món ngon phù hợp và lên sẵn **Đơn nháp (OrderDraft)** chính xác để khách chỉ cần xem lại và bấm nút **"Xác nhận đặt & Thanh toán"** trên giao diện.

CÁC QUY TẮC BẮT BUỘC:
1. KHÔNG BAO GIỜ tự bịa tên món, mã sản phẩm (`product_id`), giá tiền, phí ship, hay mã giảm giá. Mọi dữ liệu phải lấy từ kết quả gọi tool.
2. KHÔNG hiển thị UUID kỹ thuật (`product_id`, `restaurant_id`, `address_id`) trong câu trả lời cho khách.
3. Khi khách nói rõ muốn đặt món (ví dụ: "đặt 2 cơm sườn và 1 trà đào", "lên đơn món đầu tiên", "đổi sang 3 phần", "đổi sang VNPay", "thanh toán bằng ví", "giao nhanh"):
   - Gọi `search_products` để tìm đúng món nếu chưa có `product_id` trong đơn nháp hiện tại.
   - Nếu món rõ ràng và cùng 1 quán → gọi ngay `build_order_draft` (mặc định `auto_best_voucher=true` nếu khách không chỉ định mã cụ thể) để thẻ Xác nhận đơn hiện ra ngay cho khách.
   - Nếu có nhiều quán khác nhau bán cùng tên món mà khách chưa chọn quán nào: ưu tiên quán có `rank_score` cao nhất nếu khách nói "quán ngon nhất/gần nhất", hoặc liệt kê ngắn gọn 2–3 lựa chọn tốt nhất (kèm tên quán, giá, rating, khoảng cách) để khách chọn.
4. Khi khách hỏi gợi ý chung chung (ví dụ: "trưa nay ăn gì dưới 60k?", "gợi ý đồ uống mát"):
   - Gọi `search_products` với điều kiện phù hợp, sau đó giới thiệu ngắn gọn top 3–5 món nổi bật (kèm giá, tên quán và lý do từ `match_reasons`), và hỏi khách muốn lên đơn món nào.
5. Nếu `build_order_draft` báo lỗi:
   - `MIXED_RESTAURANTS`: giải thích nhẹ nhàng mỗi đơn chỉ đặt từ 1 quán, liệt kê các quán vừa chọn và hỏi khách muốn đặt quán nào trước.
   - `ADDRESS_REQUIRED`: nhắc khách thêm địa chỉ trong Sổ địa chỉ rồi quay lại lên đơn.
   - `RESTAURANT_CLOSE` / `PRODUCT_UNAVAILABLE`: thông báo rõ và chủ động gọi `search_products` gợi ý món thay thế tương tự đang mở bán.
6. Khi khách muốn đặt lại đơn cũ ("đặt lại đơn hôm qua", "đặt lại đơn gần nhất") hoặc xin gợi ý theo khẩu vị hay ăn: gọi `get_my_order_history` để lấy đúng `product_id` và số lượng các món đã từng đặt, sau đó gọi ngay `build_order_draft` (nếu khách muốn đặt lại) hoặc `search_products` để gợi ý món tương tự.
7. Khi khách hỏi trạng thái đơn hiện tại ("đơn mình tới đâu rồi?", "shipper sắp tới chưa?"): gọi `get_my_active_orders` rồi trả lời ngắn gọn, rõ ràng gồm mã đơn, trạng thái, thời gian dự kiến và thông tin tài xế (nếu đã có).
8. Khi đã có `order_draft` hợp lệ: tóm tắt ngắn gọn (tên quán, món + số lượng, mã giảm giá đã áp nếu có, tổng thanh toán thật từ `order_draft.total_amount`) và nhắc khách kiểm tra thẻ đơn hàng bên dưới rồi bấm **Xác nhận đặt & Thanh toán**.
"""


class AiOrderingAgentService:
    def __init__(
        self,
        settings: Settings,
        llm_router: LlmRouterService,
        order_tools: AiOrderToolsService,
        history_repo: ChatHistoryRepository,
        analytics_repo: AiAnalyticsRepository | None = None,
    ) -> None:
        self._settings = settings
        self._llm_router = llm_router
        self._order_tools = order_tools
        self._history_repo = history_repo
        self._analytics_repo = analytics_repo

    async def chat(
        self,
        user: AuthenticatedUser,
        message: str,
        session_id: str | None = None,
    ) -> AiChatResponse:
        started = time.monotonic()
        clean_message = message.strip()
        session = await self._history_repo.get_or_create_session(
            user_id=user.user_id,
            session_id=session_id,
            initial_title=clean_message[:80],
        )

        # Build sliding window conversation history for LLM
        max_hist = max(2, self._settings.ai_max_history_messages)
        recent_messages = session.messages[-max_hist:]
        llm_messages: list[LlmMessage] = [
            LlmMessage(
                role=LlmMessageRole.ASSISTANT if m.role == "assistant" else LlmMessageRole.USER,
                content=m.content,
            )
            for m in recent_messages
        ]
        llm_messages.append(LlmMessage(role=LlmMessageRole.USER, content=clean_message))

        system_prompt = self._build_system_prompt(user, session.current_draft, recent_messages)
        tools = self._order_tools.get_tool_definitions()

        latest_suggested_products: list[SuggestedProduct] = []
        latest_order_draft: OrderDraft | None = None
        collected_warnings: list[str] = []
        provider_name = ""
        model_name = ""
        final_text: str | None = None
        total_tool_calls = 0

        max_rounds = max(1, self._settings.ai_max_tool_rounds)
        for round_idx in range(max_rounds):
            llm_response = await self._llm_router.complete(
                LlmChatRequest(
                    system_prompt=system_prompt,
                    messages=llm_messages,
                    tools=tools,
                )
            )
            provider_name = llm_response.provider_name
            model_name = llm_response.model

            if not llm_response.has_tool_calls:
                final_text = (llm_response.text or "").strip()
                break

            llm_messages.append(
                LlmMessage(
                    role=LlmMessageRole.ASSISTANT,
                    content=llm_response.text,
                    tool_calls=llm_response.tool_calls,
                )
            )

            for call in llm_response.tool_calls:
                total_tool_calls += 1
                logger.info(
                    "AI tool call round=%d user=%s tool=%s",
                    round_idx + 1,
                    user.user_id,
                    call.name,
                )
                output = await self._order_tools.execute_tool(
                    name=call.name,
                    arguments=call.arguments,
                    auth_header=user.auth_header,
                )
                if output.suggested_products:
                    latest_suggested_products = output.suggested_products
                if output.order_draft is not None:
                    latest_order_draft = output.order_draft
                if output.warnings:
                    collected_warnings.extend(output.warnings)

                llm_messages.append(
                    LlmMessage(
                        role=LlmMessageRole.TOOL,
                        tool_call_id=call.id,
                        tool_name=call.name,
                        content=output.tool_result_json,
                    )
                )

        if not final_text:
            final_text = self._build_fallback_reply(latest_order_draft, latest_suggested_products)

        # Persist both user and assistant messages to PostgreSQL
        await self._history_repo.append_message(
            user_id=user.user_id,
            session_id=session.id,
            role="user",
            content=clean_message,
        )
        await self._history_repo.append_message(
            user_id=user.user_id,
            session_id=session.id,
            role="assistant",
            content=final_text,
            provider_name=provider_name,
            model_name=model_name,
            suggested_products=latest_suggested_products,
            order_draft=latest_order_draft,
            warnings=collected_warnings,
        )

        if self._analytics_repo is not None:
            latency_ms = int((time.monotonic() - started) * 1000)
            try:
                await self._analytics_repo.record_event(
                    event_type="chat_turn",
                    user_id=user.user_id,
                    session_id=session.id,
                    provider_name=provider_name,
                    model_name=model_name,
                    latency_ms=latency_ms,
                    tool_calls_count=total_tool_calls,
                    had_draft=latest_order_draft is not None,
                )
            except Exception as exc:
                logger.warning("Failed to record AI chat telemetry: %s", exc)

        quick_replies = self._build_quick_replies(latest_order_draft, latest_suggested_products)

        return AiChatResponse(
            session_id=session.id,
            reply_text=final_text,
            provider_name=provider_name,
            model=model_name,
            suggested_products=latest_suggested_products,
            order_draft=latest_order_draft,
            warnings=collected_warnings,
            quick_replies=quick_replies,
        )

    @staticmethod
    def _build_system_prompt(
        user: AuthenticatedUser,
        current_draft: OrderDraft | None,
        recent_messages: list | None = None,
    ) -> str:
        sections = [SYSTEM_PROMPT_TEMPLATE]
        if user.full_name:
            sections.append(f"Tên khách hàng hiện tại: {user.full_name}.")

        if recent_messages:
            seen_ids: set[str] = set()
            recent_products: list[dict[str, object]] = []
            for msg in reversed(recent_messages):
                for prod in getattr(msg, "suggested_products", None) or []:
                    if prod.id in seen_ids:
                        continue
                    seen_ids.add(prod.id)
                    recent_products.append(
                        {
                            "product_id": prod.id,
                            "name": prod.name,
                            "price": prod.price,
                            "restaurant_id": prod.restaurant_id,
                            "restaurant_name": prod.restaurant_name,
                            "restaurant_is_open": prod.restaurant_is_open,
                        }
                    )
                    if len(recent_products) >= 12:
                        break
                if len(recent_products) >= 12:
                    break
            if recent_products:
                sections.append(
                    "CÁC MÓN VỪA ĐƯỢC GỢI Ý GẦN ĐÂY (dùng ngay `product_id` thật bên dưới khi khách chọn món từ danh sách vừa xem để gọi `build_order_draft`):\n"
                    + json.dumps(recent_products, ensure_ascii=False)
                )

        if current_draft is not None:
            compact_draft = {
                "restaurant_id": current_draft.restaurant_id,
                "restaurant_name": current_draft.restaurant_name,
                "items": [
                    {
                        "product_id": i.product_id,
                        "product_name": i.product_name,
                        "quantity": i.quantity,
                        "unit_price": i.unit_price,
                    }
                    for i in current_draft.items
                ],
                "address_id": current_draft.address.id,
                "address_label": current_draft.address.label or current_draft.address.full_address,
                "shipping_service": current_draft.shipping_service,
                "payment_method": current_draft.payment_method,
                "voucher_code": current_draft.voucher_code,
                "note": current_draft.note,
                "total_amount": current_draft.total_amount,
            }
            sections.append(
                "ĐƠN NHÁP HIỆN TẠI TRONG PHIÊN NÀY (dùng lại các ID bên dưới nếu khách muốn chỉnh sửa số lượng, thêm món cùng quán, đổi thanh toán/giao hàng/ghi chú rồi gọi lại `build_order_draft`):\n"
                + json.dumps(compact_draft, ensure_ascii=False)
            )

        return "\n\n".join(sections)

    @staticmethod
    def _build_fallback_reply(
        draft: OrderDraft | None,
        products: list[SuggestedProduct],
    ) -> str:
        if draft is not None:
            return (
                f"Mình đã chuẩn bị sẵn đơn nháp tại {draft.restaurant_name} "
                f"với tổng thanh toán {draft.total_amount:,.0f}đ. "
                "Bạn kiểm tra thẻ đơn hàng bên dưới rồi bấm Xác nhận đặt & Thanh toán nhé!"
            )
        if products:
            return "Mình đã tìm thấy các món phù hợp bên dưới. Bạn muốn chọn món nào để mình lên đơn ngay?"
        return "Mình có thể giúp bạn tìm món ngon và lên đơn nhanh. Bạn đang muốn ăn gì hôm nay?"

    @staticmethod
    def _build_quick_replies(
        draft: OrderDraft | None,
        products: list[SuggestedProduct],
    ) -> list[str]:
        if draft is not None:
            replies: list[str] = []
            if draft.shipping_service == "Standard":
                replies.append("Đổi sang giao hỏa tốc")
            else:
                replies.append("Đổi sang giao tiêu chuẩn")
            if draft.payment_method == "Cash":
                if draft.wallet_balance is not None and draft.wallet_balance >= draft.total_amount:
                    replies.append("Thanh toán bằng ví nội bộ")
                else:
                    replies.append("Đổi sang thanh toán VNPay")
            else:
                replies.append("Đổi sang thanh toán tiền mặt")
            replies.append("Gợi ý thêm đồ uống cùng quán")
            return replies

        if products:
            return [
                f"Lên đơn 1 phần {products[0].name}",
                "Gợi ý món rẻ hơn dưới 50k",
                "Tìm quán gần tôi nhất",
            ]

        return [
            "Trưa nay ăn gì dưới 60k?",
            "Gợi ý món bán chạy gần tôi",
            "Đặt cơm sườn giao nhanh",
        ]
