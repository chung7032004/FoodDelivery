# EatRush AI Ordering Service (Python FastAPI)

Microservice AI đặt đồ ăn tự động (**Chat-to-Order**) độc lập cho nền tảng **EatRush**, tách hoàn toàn khỏi `backend/` (.NET 8).

## Tính năng chính
- **Multi-Provider LLM Router:** ưu tiên **Gemini (`gemini-3.5-flash-lite`)** → tự động fallback sang **Groq (`openai/gpt-oss-120b`)** → **OpenAI (`gpt-4o-mini`)** khi gặp `429`/hết quota/`5xx`/timeout, kèm cơ chế **cooldown** giảm độ trễ.
- **Hybrid Semantic Search (`pgvector` + Smart Ranking):** kết hợp tìm kiếm tiếng Việt không dấu, vector embedding trên **Neon PostgreSQL (`pgvector`)** và xếp hạng theo rating, khoảng cách GPS, ưu đãi voucher.
- **Đơn nháp xác thực bằng dữ liệu thật (`OrderDraft`):** gọi trực tiếp Backend EatRush kèm JWT user để lấy giá món, phí ship thực tế và tự áp mã giảm giá tốt nhất; hỗ trợ chỉnh số lượng/địa chỉ/COD↔VNPay qua `/api/ai/draft/recalculate` với **0 token LLM**.
- **Lưu lịch sử & Đo lường chuyển đổi trên PostgreSQL:** tự tạo các bảng `ai_chat_sessions`, `ai_chat_messages`, `ai_product_embeddings`, `ai_interaction_events` (không xung đột EF Core migrations).

## API Reference
| Method | Endpoint | Mô tả |
|---|---|---|
| `GET` | `/health` | Kiểm tra trạng thái service, storage, `pgvector` và các provider đang bật |
| `POST` | `/api/ai/chat` | Chat với trợ lý AI (trả lời + thẻ gợi ý món + thẻ `OrderDraft`) |
| `POST` | `/api/ai/draft/recalculate` | Tính lại `OrderDraft` khi user sửa trên UI (0 token AI) |
| `GET` | `/api/ai/sessions` | Danh sách phiên chat của khách hàng |
| `GET` | `/api/ai/sessions/latest` | Lấy phiên chat gần nhất + `current_draft` |
| `DELETE` | `/api/ai/sessions/{id}` | Xóa 1 phiên chat |
| `POST` | `/api/ai/events/order-confirmed` | Ghi nhận lượt chốt đơn thành công từ AI |
| `GET` | `/api/ai/metrics` | Thống kê tỷ lệ chuyển đổi, GMV, latency, phân bổ provider *(Admin)* |
| `POST` | `/api/ai/embeddings/sync` | Đồng bộ phân trang toàn bộ danh mục món + dọn vector món đã xóa *(Admin / RestaurantOwner)* |
| `POST` | `/api/ai/webhooks/products/upsert` | Webhook từ Backend .NET cập nhật tức thời 1 vector món *(Header `X-AI-Webhook-Secret`)* |
| `DELETE` | `/api/ai/webhooks/products/{product_id}` | Webhook từ Backend .NET xóa tức thời vector của món đã xóa *(Header `X-AI-Webhook-Secret`)* |
| `POST` | `/api/ai/webhooks/products/bulk-sync` | Webhook từ Backend .NET sau khi import Excel hàng loạt *(Header `X-AI-Webhook-Secret`)* |

## Chạy Local

```powershell
cd ai-service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
Copy-Item .env.example .env
# Điền GEMINI_API_KEY, GROQ_API_KEY (dự phòng), DATABASE_URL và BACKEND_API_URL vào .env
uvicorn app.main:app --reload --port 8001
```

## Triển khai Production trên Render (Docker)
1. Tạo **Web Service** mới trên Render từ cùng repo GitHub:
   - **Root Directory:** `ai-service`
   - **Runtime:** Docker (sử dụng [Dockerfile](Dockerfile), tự đọc cổng động `$PORT`)
2. Khai báo **Environment Variables**:
   - `BACKEND_API_URL=https://<your-backend>.onrender.com/api`
   - `BACKEND_VERIFY_SSL=true`
   - `DATABASE_URL=<chuỗi Neon PostgreSQL (có ?sslmode=require)>` *(Neon hỗ trợ sẵn `pgvector`)*
   - `CORS_ALLOWED_ORIGINS=https://<your-frontend>.vercel.app`
   - `GEMINI_API_KEY=<key của bạn>`
   - `GROQ_API_KEY=<key dự phòng miễn phí từ console.groq.com>`
3. Trên **Vercel (Frontend)** thêm biến môi trường:
   ```env
   VITE_AI_API_URL=https://<your-ai-service>.onrender.com
   ```

## Kiểm thử tự động

```powershell
cd ai-service
.\.venv\Scripts\pytest.exe -v
```
