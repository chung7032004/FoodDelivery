<div align="center">

# 🍔 EatRush — AI-Powered Food Delivery Platform

**Nền tảng đặt & giao đồ ăn trực tuyến đa vai trò tích hợp Trợ lý AI đặt món (Chat-to-Order), Theo dõi GPS thời gian thực, Tài chính đa bên và Tìm kiếm ngữ nghĩa `pgvector`.**

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![React 18](https://img.shields.io/badge/React-18-61DAFB?logo=react&logoColor=black)](https://react.dev/)
[![TypeScript](https://img.shields.io/badge/TypeScript-5-3178C6?logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![Python FastAPI](https://img.shields.io/badge/FastAPI-Python%203.12-009688?logo=fastapi&logoColor=white)](https://fastapi.tiangolo.com/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-Neon%20%2B%20pgvector-4169E1?logo=postgresql&logoColor=white)](https://neon.tech/)
[![SignalR](https://img.shields.io/badge/Realtime-SignalR-FF6B35)](https://learn.microsoft.com/aspnet/core/signalr/)
[![Docker](https://img.shields.io/badge/Deploy-Docker%20%7C%20Render%20%7C%20Vercel-2496ED?logo=docker&logoColor=white)](https://www.docker.com/)

</div>

---

## 📑 Mục lục

1. [Tổng quan hệ thống](#-tổng-quan-hệ-thống)
2. [Kiến trúc tổng thể (System Architecture)](#-kiến-trúc-tổng-thể-system-architecture)
3. [Vòng đời đơn hàng (Order State Machine)](#-vòng-đời-đơn-hàng-order-state-machine)
4. [Phân hệ Trợ lý AI (EatRush AI Chat-to-Order)](#-phân-hệ-trợ-lý-ai-eatrush-ai-chat-to-order)
5. [Điểm nổi bật về Kiến trúc & Design Patterns](#-điểm-nổi-bật-về-kiến-trúc--design-patterns)
6. [Các phân hệ nghiệp vụ theo 4 vai trò](#-các-phân-hệ-nghiệp-vụ-theo-4-vai-trò)
7. [Công nghệ sử dụng](#-công-nghệ-sử-dụng)
8. [Cấu trúc thư mục](#-cấu-trúc-thư-mục)
9. [Cài đặt & Chạy Local](#-cài-đặt--chạy-local)
10. [Triển khai Production (Render + Vercel + Neon)](#-triển-khai-production-render--vercel--neon)
11. [Kiểm thử tự động](#-kiểm-thử-tự-động)
12. [API & SignalR Reference](#-api--signalr-reference)

---

## 🌟 Tổng quan hệ thống

**EatRush** là hệ thống thương mại điện tử giao đồ ăn khép kín phục vụ **4 nhóm tác nhân**:

| Vai trò | Khả năng nổi bật |
|---|---|
| 👤 **Khách hàng (Customer)** | Tìm kiếm món thông minh (không dấu + AI ngữ nghĩa), tùy chọn Topping/Modifiers, đặt món qua **Trợ lý AI Chat-to-Order**, thanh toán **COD / VNPay / Ví nội bộ**, theo dõi GPS tài xế trực tiếp và chat với Quán/Shipper ngay trong đơn. |
| 🏪 **Nhà hàng (Owner & Staff)** | Quản lý thực đơn, Topping/Modifiers, giá vốn, nhập Excel hàng loạt, mã giảm giá quán, vận hành đơn realtime, xử lý hết món, phân tích doanh thu/lợi nhuận và xuất báo cáo Excel/PDF. |
| 🛵 **Tài xế (Shipper)** | Bật/tắt Online, nhận lời mời điều phối 30 giây theo khoảng cách GPS gần nhất, phát tọa độ trực tiếp, quản lý hạn mức COD, chat với khách và theo dõi thu nhập. |
| 🛡️ **Quản trị viên (Admin)** | Phê duyệt Nhà hàng/Shipper, phân quyền động (RBAC) & duyệt khiếu nại quyền, quản trị **Tài chính sàn & Đối soát ví (Settlement/Rút tiền)**, quản trị Voucher toàn sàn và theo dõi **Dashboard phân tích AI**. |

---

## 🏛️ Kiến trúc tổng thể (System Architecture)

Dự án áp dụng kiến trúc **Layered / Clean Architecture** cho hệ thống nghiệp vụ cốt lõi (`.NET 8`) kết hợp tách riêng **Microservice AI độc lập** (`Python FastAPI`) để đảm bảo tính sẵn sàng cao, dễ mở rộng và không ảnh hưởng luồng đặt đơn khi LLM gặp sự cố.

```mermaid
flowchart LR
    subgraph Client["🌐 Frontend (React 18 + TypeScript + Vite)"]
        UI["Customer / Restaurant / Shipper / Admin UI"]
        AIWidget["AiOrderChatWidget & AiOrderDraftCard"]
        MapRealtime["Leaflet Map & SignalR Client"]
    end

    subgraph Core["⚙️ Core Backend (ASP.NET Core 8 Web API)"]
        API["18 REST Controllers + Dynamic RBAC"]
        Hub["SignalR NotificationHub"]
        FSM["OrderStateMachine + Concurrency Control"]
        Finance["Settlement, Wallet & Finance Engine"]
        Worker["OrderAutomation Background Worker"]
        Webhook["AiEmbeddingWebhookService (Fire-and-Forget)"]
    end

    subgraph AI["🤖 AI Microservice (Python FastAPI)"]
        Agent["AiOrderingAgent (6 Grounded Tools)"]
        Router["Multi-Provider LLM Router + Cooldown"]
        Hybrid["Hybrid Semantic Search + Smart Ranking"]
        SyncCron["EmbeddingSyncCoordinator (Background Sync)"]
    end

    subgraph Data["🗄️ Data & External Services"]
        PG[("PostgreSQL / Neon\nCore Tables + ai_* + pgvector")]
        LLM["Gemini (Primary) -> Groq -> OpenAI"]
        Ext["VNPay / OpenRouteService / Cloudinary / Email Relay"]
    end

    UI -->|REST + JWT| API
    MapRealtime <-->|WebSocket| Hub
    AIWidget -->|Chat & 0-token Draft Recalc| Agent
    AIWidget -->|Confirm Direct Order| API

    API --> FSM
    API --> Finance
    API --> PG
    Worker --> PG
    Worker --> Hub
    API --> Ext

    Agent -->|Verify JWT & Live Data| API
    Agent --> Router
    Router --> LLM
    Agent --> Hybrid
    Hybrid --> PG
    SyncCron -->|Paginated Sync & Prune Orphans| API
    SyncCron --> PG
    Webhook -.->|Real-time Upsert / Delete / Bulk Sync| SyncCron
```

---

## 🔄 Vòng đời đơn hàng (Order State Machine)

Mọi chuyển đổi trạng thái đơn hàng đều được kiểm soát tập trung bởi `OrderStateMachine.cs` theo đúng vai trò thực hiện (`Customer`, `Restaurant`, `Shipper`, `Admin`, `System`), chống thao tác sai luồng hoặc gian lận trạng thái.

```mermaid
stateDiagram-v2
    [*] --> Pending : Khách tạo đơn (COD / VNPay / Ví)

    Pending --> WaitingCustomerDecision : Quán báo hết món
    Pending --> Confirmed : Quán xác nhận đơn
    Pending --> Cancelled : Khách hủy / Quán từ chối / VNPay quá hạn

    WaitingCustomerDecision --> Confirmed : Khách đồng ý tiếp tục món còn lại
    WaitingCustomerDecision --> Cancelled : Khách chọn hủy đơn

    Confirmed --> Preparing : Quán bắt đầu nấu
    Confirmed --> Cancelled : Hủy đơn (tự động hoàn tiền ví nếu đã trả)

    Preparing --> ReadyForPickup : Quán nấu xong (điều phối Shipper 30s)
    Preparing --> Cancelled : Sự cố hủy đơn

    ReadyForPickup --> Shipping : Tài xế đã lấy món tại quán
    ReadyForPickup --> Cancelled : Quá thời gian / hủy đơn

    Shipping --> Completed : Giao thành công (đối soát tài chính 3 bên)
    Shipping --> Cancelled : Giao thất bại (hoàn tiền ví nếu đã trả)

    Completed --> [*]
    Cancelled --> [*]
```

---

## 🤖 Phân hệ Trợ lý AI (EatRush AI Chat-to-Order)

Dịch vụ `ai-service/` được thiết kế theo nguyên tắc **Grounded AI + Human-in-the-Loop**: AI **không bao giờ bịa giá/món/voucher** và **không tự ý đặt đơn** — mọi con số đều lấy trực tiếp từ `.NET Backend` và khách hàng luôn kiểm tra thẻ đơn nháp rồi mới bấm xác nhận.

### 1. Luồng đặt món Chat-to-Order & Tối ưu 0-Token

```mermaid
sequenceDiagram
    actor User as Khách hàng
    participant FE as React AI Widget
    participant AI as AI Service (FastAPI)
    participant LLM as LLM Router (Gemini -> Groq -> OpenAI)
    participant BE as Backend (.NET 8)

    User->>FE: "Đặt 2 cơm sườn với 1 trà đào, giao nhanh"
    FE->>AI: POST /api/ai/chat (Bearer JWT)
    AI->>BE: Xác thực JWT (/api/accounts/me + TTL cache 60s)
    AI->>LLM: System Prompt (Compact Draft) + Sliding Window + 6 Tools
    LLM-->>AI: Function Call: search_products(...)
    AI->>BE: Lấy danh sách món đang mở + địa chỉ + voucher
    AI->>AI: Hybrid Ranking (Lexical + pgvector + Rating + GPS + Voucher)
    LLM-->>AI: Function Call: build_order_draft(...)
    AI->>BE: Tính phí ship GPS thực tế + tự áp voucher giảm nhiều nhất
    AI-->>FE: Câu trả lời tự nhiên + Thẻ OrderDraft chuẩn giá thật

    Note over User,FE: Chỉnh sửa đơn nháp 0 token LLM
    User->>FE: Tăng số lượng / Đổi COD <-> VNPay <-> Ví trên thẻ UI
    FE->>AI: POST /api/ai/draft/recalculate (0 token AI)
    AI->>BE: Tính lại giá, phí ship & voucher thật
    AI-->>FE: OrderDraft cập nhật tức thì

    Note over User,BE: Chốt đơn an toàn (Human-in-the-Loop)
    User->>FE: Bấm "Xác nhận đặt & Thanh toán"
    FE->>BE: POST /api/orders/direct (Tạo đơn thật / Redirect VNPay)
    FE-->>AI: POST /api/ai/events/order-confirmed (Ghi nhận GMV & Conversion)
```

### 2. Luồng Đồng bộ dữ liệu `pgvector` (Hybrid Sync)

Để bảng vector `ai_product_embeddings` luôn khớp với danh mục món trên Backend `.NET`, hệ thống kết hợp **3 lớp đồng bộ**:

```mermaid
flowchart TD
    Action["Chủ quán Thêm / Sửa / Xóa / Import Excel món trên .NET Backend"]
    Action --> DBCore[("Lưu PostgreSQL Core")]

    DBCore -->|1. Real-time Webhook Fire-and-Forget| WH["POST/DELETE /api/ai/webhooks/products/*\n(Header X-AI-Webhook-Secret)"]
    WH --> HashCheck{"So sánh SHA-256\ncontent_hash?"}
    HashCheck -->|Nội dung đổi / Món mới| Embed["Tạo Embedding (Gemini -> OpenAI)\n& Upsert vào pgvector"]
    HashCheck -->|Không đổi| Skip["Bỏ qua (Dùng cache, 0 chi phí)"]
    WH -->|Sự kiện Delete| DelVec["Xóa ngay vector trong pgvector"]

    Cron["2. Background Sync định kỳ (mỗi 30 phút)\n& Nút Admin Sync thủ công"] --> Paginate["Phân trang quét toàn bộ /api/products"]
    Paginate --> HashCheck
    Paginate --> Prune["Đối soát ID thật -> Dọn sạch vector món đã xóa (Orphan Cleanup)"]

    Lazy["3. Lazy Indexing khi tìm kiếm"] -.->|Lớp dự phòng cuối| HashCheck
```

### 3. Bộ 6 công cụ AI & Các tối ưu chính

| Thành phần | Chi tiết triển khai |
|---|---|
| **6 Grounded Tools** | `search_products`, `get_user_addresses`, `get_available_vouchers`, `build_order_draft`, `get_my_order_history` (đặt lại đơn cũ & món hay ăn), `get_my_active_orders` (hỏi trạng thái đơn & khoảng cách shipper). |
| **Multi-Provider LLM Router** | Ưu tiên **Gemini (`gemini-3.5-flash-lite`)** → tự động fallback sang **Groq (`openai/gpt-oss-120b`)** → **OpenAI (`gpt-4o-mini`)** kèm **cooldown 60s** khi gặp `429`/hết quota/`5xx`/timeout. |
| **Hybrid Semantic Search** | Embedding 768 chiều (`gemini-embedding-001` → fallback `text-embedding-3-small`), truy vấn cosine native trên `pgvector` (fallback JSON cosine nếu DB chưa bật `pgvector`). |
| **Smart Ranking 6 yếu tố** | Khớp từ khóa tiếng Việt không dấu & chịu lỗi chính tả (`difflib`) + điểm ngữ nghĩa `pgvector` + rating có trọng số review + khoảng cách GPS Haversine + voucher quán/sàn + món nổi bật. |
| **Context & Cost Optimization** | Lưu full lịch sử chat trên PostgreSQL (UI tải 40 tin), nhưng gửi LLM qua **Sliding Window** (`AI_MAX_HISTORY_MESSAGES`) + tiêm **Compact Draft**; chỉnh đơn trên UI dùng `/draft/recalculate` tốn **0 token LLM**. |
| **Rate Limit & Analytics** | Giới hạn 20 req/phút/user (`SlidingWindowRateLimiter`); Admin xem phễu chuyển đổi `Chat → Draft → Chốt đơn`, GMV, độ trễ, phân bổ provider và bấm đồng bộ vector tại `/admin/ai-analytics`. |

---

## 🧩 Điểm nổi bật về Kiến trúc & Design Patterns

| Cơ chế / Pattern | Triển khai trong mã nguồn | Vai trò |
|---|---|---|
| **Finite State Machine (FSM)** | `OrderStateMachine.cs`, `OrderAction.cs`, `ActorRole.cs` | Kiểm soát chặt chẽ mọi chuyển đổi trạng thái đơn hàng theo đúng vai trò. |
| **Concurrency & Race Condition** | `RowVersion`, `ExecuteUpdateAsync`, `pg_advisory_xact_lock` | Chống nhiều tài xế nhận trùng 1 đơn, mỗi shipper chỉ giữ 1 đơn active và chống ghi đè số dư ví. |
| **Strategy + Template Method** | `ShippingFeeCalculatorTemplate`, `StandardShippingCalculator`, `ExpressShippingCalculator` | Chuẩn hóa quy trình tính phí ship (*lộ trình → phí nền → phụ phí → làm tròn → trần phí*). |
| **Pipeline / Decorator** | `SurchargePipeline.cs` (`PeakHour`, `Night`, `FreeShipOverAmount`) | Tính phụ phí linh hoạt theo giờ cao điểm, ban đêm và ngưỡng miễn phí ship. |
| **Chain of Responsibility + Decorator** | `ModifierValidationChain.cs`, `ProductPriceCalculator.cs`, `ProductModifierResolver.cs` | Kiểm tra hợp lệ Topping/Modifiers (trùng lặp, thuộc món, còn hàng, min/max chọn) và cộng giá snapshot. |
| **Specification + Strategy Search** | `ProductSearchService.cs`, `PostgresLevel2SearchStrategy.cs`, `ProductFilterSpecifications.cs`, `ProductSortStrategies.cs` | Tìm kiếm món Level 2 chuẩn hóa tiếng Việt không dấu kết hợp lọc đa tiêu chí và chiến lược sắp xếp. |
| **Multi-Party Finance & Settlement** | `OrderSettlementService.cs`, `PlatformFinanceService.cs`, `OnlinePartnerSettlementStrategy.cs`, `CodPartnerSettlementStrategy.cs`, `ShipperCodPolicyService.cs` | Đối soát tự động doanh thu sàn/nhà hàng/tài xế cho cả đơn Online và COD, quản lý ví sàn, nạp tiền và duyệt rút tiền. |
| **Strategy (Payment / Voucher / Dispatch)** | `PaymentGatewayResolver` (`Cash`, `VnPay`, `Wallet`), `VoucherDiscountResolver`, `NearestShipperStrategy` | Tách biệt cổng thanh toán, quy tắc giảm giá và thuật toán tìm tài xế gần nhất. |
| **Proxy / Cache-Aside** | `CachedRoutingService.cs`, `OpenRouteServiceRoutingService.cs` | Cache khoảng cách lộ trình trong `IMemoryCache` và tự fallback Haversine khi ORS lỗi. |
| **Dynamic RBAC & Permissions** | `PermissionHandler.cs`, `PermissionPolicyProvider.cs`, `UserRoleAccessService.cs` | Phân quyền chi tiết theo permission, hỗ trợ thu hồi quyền có lý do và quy trình khiếu nại khôi phục quyền. |
| **Hybrid AI Sync & LLM Fallback** | `LlmRouterService`, `EmbeddingSyncCoordinator`, `AiEmbeddingWebhookService` | Chuyển đổi provider mượt mà khi rate-limit và giữ đồng bộ `pgvector` theo cả real-time webhook lẫn cron định kỳ. |

---

## 👥 Các phân hệ nghiệp vụ theo 4 vai trò

### 1. Khách hàng (Customer)
- Tìm kiếm món Level 2 (không dấu, lọc giá/danh mục/nhà hàng, sắp xếp đa tiêu chí) và trang chi tiết nhà hàng.
- Tùy chọn **Topping / Modifiers** khi thêm giỏ hàng hoặc mua ngay; chọn vị trí giao hàng trực quan trên bản đồ **Leaflet**.
- **Trợ lý AI đặt món (`AiOrderChatWidget`)**: hỏi gợi ý món theo khẩu vị/ngân sách, tự dựng thẻ đơn nháp áp voucher tốt nhất, sửa đơn trực tiếp trên thẻ, đặt lại đơn cũ hoặc hỏi tình trạng đơn đang giao.
- Thanh toán **Tiền mặt (COD)**, **VNPay** hoặc **Ví nội bộ (Wallet)**; nạp tiền ví, theo dõi lịch sử giao dịch và tự động hoàn tiền khi đơn đã thanh toán bị hủy/giao thất bại.
- Theo dõi GPS tài xế realtime (`OrderLiveTrackingModal`), xử lý đề xuất hết món (`OutOfStockProposalModal`), chat trực tiếp với Quán & Shipper trong đơn (`OrderChatModal`), đánh giá món và khôi phục mật khẩu bằng **OTP 6 số qua Email**.

### 2. Nhà hàng (Restaurant Owner & Staff)
- Đăng ký mở quán (chờ Admin duyệt), cấu hình giờ mở/đóng cửa, tọa độ và quản lý nhân viên quán (`Staff`).
- Quản lý thực đơn & **Topping/Modifiers** (`RestaurantModifiersPage`): CRUD món/danh mục, nhiều ảnh, giá vốn (`CostPrice`), bật/tắt còn món, sắp xếp thứ tự và **nhập Excel hàng loạt (Bulk Import)** — tự động đồng bộ vector tìm kiếm AI.
- Quản lý Voucher riêng của quán, xử lý đơn hàng realtime (báo hết món, thời gian chuẩn bị, tìm lại tài xế, chat với khách).
- **Dashboard phân tích doanh thu & lợi nhuận**: biểu đồ doanh thu/lợi nhuận, khung giờ cao điểm và **xuất báo cáo Excel (`.xlsx`) / PDF**.

### 3. Tài xế (Shipper)
- Đăng ký hồ sơ tài xế (CCCD, loại xe, biển số), bật/tắt Online và phát tọa độ GPS trực tiếp.
- Nhận lời mời đơn 30 giây (`ShipperOfferModal`) ưu tiên tài xế gần nhất, từ chối kèm lý do để chuyển ngay cho tài xế tiếp theo.
- Quy trình giao nhận khép kín, kiểm soát hạn mức giữ tiền COD (`ShipperCodPolicyService`), chat với khách trong đơn và rút tiền thu nhập về tài khoản.

### 4. Quản trị viên (Admin)
- Dashboard tổng quan, duyệt hồ sơ Nhà hàng & Shipper, kiểm duyệt đánh giá, quản lý danh mục/món/đơn hàng và Voucher toàn sàn.
- Phân quyền động, thu hồi quyền (`UserRoleRestriction`) và xử lý khiếu nại khôi phục quyền (`AdminRoleAppealsPage`).
- **Quản trị Tài chính sàn (`AdminFinancePage`)**: theo dõi ví sàn, hoa hồng, đối soát đơn hàng và phê duyệt yêu cầu rút tiền.
- **Quản trị & Phân tích AI (`AdminAiAnalyticsPage`)**: theo dõi lượt chat, phễu chuyển đổi `Chat → Draft → Order`, GMV từ AI, độ trễ, phân bổ LLM provider, trạng thái `pgvector` và kích hoạt đồng bộ Embeddings thủ công.

---

## 🛠 Công nghệ sử dụng

| Tầng | Công nghệ chính |
|---|---|
| **Core Backend** | ASP.NET Core 8 Web API, Entity Framework Core 8, Dapper, SignalR, ClosedXML, Swagger/OpenAPI |
| **AI Microservice** | Python 3.12, FastAPI, Uvicorn, SQLAlchemy Async (`asyncpg`), HTTPX, Pydantic v2, `pgvector` |
| **LLM & Embeddings** | Google Gemini (`gemini-3.5-flash-lite`, `gemini-embedding-001`), Groq (`openai/gpt-oss-120b`), OpenAI (`gpt-4o-mini`, `text-embedding-3-small`) |
| **Frontend** | React 18, TypeScript 5, Vite 5, Tailwind CSS v4, TanStack Query v5, React Router v6, Axios, SignalR Client, Leaflet, Lucide React, Sonner |
| **Database & Infra** | PostgreSQL 14+ / Neon (`pgvector`), Docker, Render, Vercel, Cloudinary, VNPay Sandbox, OpenRouteService, Google Apps Script Email Relay / SMTP |
| **Testing** | xUnit + Moq + EF Core SQLite In-Memory (`FoodDelivery.Tests`), Pytest + Pytest-Asyncio (`ai-service/tests`) |

---

## 📁 Cấu trúc thư mục

```text
FoodDelivery/
├── backend/                                 # ASP.NET Core 8 Web API (Core Platform)
│   ├── BackgroundServices/                  # OrderAutomationBackgroundService
│   ├── Common/                              # Result, HttpErrors, PagedResponse, Options (Shipping, Vnpay, OrderAutomation, AiWebhook)
│   ├── Constants/                           # Enums, Permissions, RoleIds
│   ├── Controller/                          # 18 API Controllers (Auth, Orders, OrderChat, Modifier, AdminFinance, Shipper, Staff, Wallet, Voucher...)
│   ├── Data/                                # FoodContext, InitialAdminSeeder
│   ├── DTOs/ & Entities/                    # Domain Models & Request/Response DTOs
│   ├── Hubs/                                # NotificationHub (Notifications, Live GPS Tracking, In-Order Chat)
│   ├── Middlewares/                         # GlobalExceptionHandler, PermissionHandler/PolicyProvider
│   ├── Migrations/                          # EF Core PostgreSQL Migrations
│   ├── Repositories/                        # Repository Pattern & UnitOfWork
│   ├── Service/
│   │   ├── Interfaces/                      # Service contracts (bao gồm IAiEmbeddingWebhookService)
│   │   └── Implements/
│   │       ├── Finance/                     # PlatformFinance, OrderSettlement, Cod/Online strategies, WalletTopUp, Withdrawal
│   │       ├── Modifiers/                   # ModifierValidationChain, ProductPriceCalculator, ProductModifierResolver
│   │       ├── Payment/                     # Cash, VNPay & Wallet payment gateways
│   │       ├── Search/                      # Level 2 Search (Vietnamese normalizer, Specifications, Sort & Text strategies)
│   │       ├── Shipping/                    # Fee calculators, Surcharge pipeline, Routing cache, NearestShipperStrategy
│   │       ├── StateMachine/                # OrderStateMachine
│   │       ├── Voucher/                     # Discount strategies
│   │       └── AiEmbeddingWebhookService.cs # Fire-and-forget webhook đồng bộ vector sang ai-service
│   ├── Dockerfile & appsettings.Example.json
│   └── Program.cs
│
├── ai-service/                              # Python FastAPI AI Ordering Microservice
│   ├── app/
│   │   ├── api/                             # chat.py, draft.py (0-token recalc), analytics.py (metrics, sync, webhooks)
│   │   ├── clients/                         # backend_client.py (gọi .NET Backend API + phân trang toàn bộ catalog)
│   │   ├── core/                            # config.py (Multi-provider, pgvector, webhook secret, background sync)
│   │   ├── db/                              # database.py, models.py (4 bảng ai_*), repository.py, vector_store.py, analytics.py
│   │   ├── llm/                             # router.py, gemini_provider.py, openai_provider.py, embeddings.py
│   │   ├── models/                          # Pydantic schemas (chat, llm, ordering)
│   │   ├── services/                        # ordering_agent.py, order_tools.py (6 tools), embedding_sync.py, auth_service.py, rate_limiter.py
│   │   └── main.py                          # FastAPI lifespan + background sync loop + /health
│   ├── tests/                               # 4 test suites (19 pytest tests)
│   ├── Dockerfile & requirements.txt & .env.example
│   └── README.md
│
├── frontend/                                # React 18 + TypeScript + Vite
│   ├── src/
│   │   ├── components/
│   │   │   ├── ai/                          # AiOrderChatWidget, AiOrderDraftCard, AiProductSuggestionList
│   │   │   ├── account/                     # Profile, Orders, Addresses, Reviews, Wallet, Security tabs
│   │   │   ├── modals/                      # OrderChatModal, OrderLiveTrackingModal, ShipperOfferModal, OutOfStockProposalModal...
│   │   │   ├── notifications/               # NotificationBell & SignalR global realtime host
│   │   │   └── restaurant/                  # RevenueProfitChart, PeakHoursChart
│   │   ├── pages/                           # Public, Auth, Admin (gồm AdminFinancePage, AdminAiAnalyticsPage), Restaurant (gồm RestaurantModifiersPage), Shipper
│   │   ├── services/                        # api, aiAssistant, order, chat, tracking, wallet, finance, modifier, voucher...
│   │   └── types/ & utils/ & routes/
│   └── vercel.json & vite.config.ts
│
├── FoodDelivery.Tests/                      # 19 xUnit test suites (84 test cases)
└── README.md
```

---

## 🚀 Cài đặt & Chạy Local

### Yêu cầu môi trường
- **.NET SDK**: `8.0+`
- **Python**: `3.12+` (cho `ai-service`)
- **Node.js**: `18.x` hoặc `20.x`
- **PostgreSQL**: `14+` (khuyến nghị bật sẵn extension `pgvector`, hoặc dùng **Neon PostgreSQL**)

### 1. Clone dự án
```bash
git clone https://github.com/chung7032004/FoodDelivery.git
cd FoodDelivery
```

### 2. Chạy Core Backend (.NET 8)
1. Tạo `backend/appsettings.json` từ mẫu [backend/appsettings.Example.json](backend/appsettings.Example.json), cấu hình PostgreSQL, `TokenSecretKey` (≥ 32 ký tự), VNPay, ORS, Email và block `AiService`:
   ```json
   "AiService": {
     "Enabled": true,
     "BaseUrl": "http://localhost:8001",
     "WebhookSecret": "your-shared-secret",
     "TimeoutSeconds": 5
   }
   ```
2. Khởi chạy (tự động chạy EF Core Migrations khi boot):
   ```bash
   cd backend
   dotnet run
   ```
   - Backend API: `https://localhost:7147` · Swagger UI: `https://localhost:7147/swagger`

*(Tùy chọn — Seed tài khoản Admin lần đầu)*: đặt đủ 4 biến môi trường `InitialAdmin__Email`, `InitialAdmin__Password` (≥ 12 ký tự), `InitialAdmin__FullName`, `InitialAdmin__Phone` (10 số, bắt đầu bằng `0`) trước khi chạy `dotnet run`.

### 3. Chạy AI Service (Python FastAPI)
```powershell
cd ai-service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
Copy-Item .env.example .env
```
Điền vào `ai-service/.env`:
- `BACKEND_API_URL=https://localhost:7147/api` (`BACKEND_VERIFY_SSL=false` cho dev cert local)
- `DATABASE_URL=<chuỗi PostgreSQL / Neon>`
- `GEMINI_API_KEY=<key>` (và tùy chọn `GROQ_API_KEY` dự phòng)
- `AI_WEBHOOK_SECRET=your-shared-secret` *(trùng với `AiService:WebhookSecret` ở Backend)*

Khởi chạy AI Service:
```powershell
uvicorn app.main:app --reload --port 8001
```
- AI Service: `http://localhost:8001` · Health check: `http://localhost:8001/health`

### 4. Chạy Frontend (React + Vite)
Tạo `frontend/.env`:
```env
VITE_API_URL=https://localhost:7147/api
VITE_AI_API_URL=http://localhost:8001
```
Cài đặt và chạy:
```bash
cd frontend
npm install
npm run dev
```
- Web App: `http://localhost:5173`

---

## ☁️ Triển khai Production (Render + Vercel + Neon)

| Dịch vụ | Nền tảng | Thư mục gốc | Cấu hình cốt lõi |
|---|---|---|---|
| **Database** | **Neon PostgreSQL** | — | Hỗ trợ sẵn `pgvector` + SSL (`SSL Mode=Require`). |
| **Core Backend** | **Render (Docker)** | `backend` | `ConnectionStrings__Default`, `TokenSecretKey` (≥ 32 ký tự), `Vnpay__ReturnUrl`, `Cors__AllowedOrigins`, `Cloudinary__*`, `Email__AppsScriptUrl`, `AiService__BaseUrl`, `AiService__WebhookSecret`. |
| **AI Service** | **Render (Docker)** | `ai-service` | `BACKEND_API_URL`, `BACKEND_VERIFY_SSL=true`, `DATABASE_URL`, `CORS_ALLOWED_ORIGINS`, `GEMINI_API_KEY`, `GROQ_API_KEY`, `AI_WEBHOOK_SECRET`, `EMBEDDING_BACKGROUND_SYNC_ENABLED=true`. |
| **Frontend** | **Vercel** | `frontend` | `VITE_API_URL=https://<backend>.onrender.com/api`, `VITE_AI_API_URL=https://<ai-service>.onrender.com` (SPA routing sẵn trong [frontend/vercel.json](frontend/vercel.json)). |

> **Lưu ý đồng bộ Webhook Production:** Đặt `AiService__WebhookSecret` trên Backend và `AI_WEBHOOK_SECRET` trên AI Service giống hệt nhau để kích hoạt đồng bộ vector tức thời khi chủ quán tạo/sửa/xóa món.

---

## 🧪 Kiểm thử tự động

Dự án có tổng cộng **103 test cases tự động** phủ cả Backend `.NET` và AI Microservice `Python`:

### 1. Core Backend — 19 test suites (84 xUnit tests)
```bash
dotnet test FoodDelivery.Tests/FoodDelivery.Tests.csproj -c Release
```
Bao gồm: `DirectOrderTests`, `OrderAutomationTests`, `OrderDispatchTests`, `OrderCancellationTests`, `OrderPaymentTests`, `OrderChatServiceTests`, `PlatformFinanceTests`, `WalletCashFlowTests`, `WalletPaymentTests`, `WalletServiceTests`, `ProductModifierTests`, `ProductSearchTests`, `VoucherServiceTests`, `ReviewServiceTests`, `RestaurantAnalyticsTests`, `RestaurantServiceTests`, `RestaurantRepositoryTests`, `PermissionAuthorizationTests`, `EmailAndPasswordResetTests`.

### 2. AI Service — 4 test suites (19 Pytest tests)
```powershell
cd ai-service
.\.venv\Scripts\pytest.exe -v
```
Bao gồm:
- `test_llm_router.py`: Gemini/OpenAI-compatible tool-calling, fallback khi `429`, cooldown và xử lý lỗi cấu hình.
- `test_ordering_agent.py`: Vòng lặp gọi nhiều tool, lưu phiên chat & đơn nháp, xác thực JWT và rate limit.
- `test_order_tools.py`: Tìm kiếm tiếng Việt không dấu + Smart Ranking, dựng đơn nháp (áp voucher tối ưu, chặn gộp quán, kiểm tra ví), chỉnh sửa đơn 0-token, lịch sử đặt lại & tra cứu đơn đang giao.
- `test_semantic_and_analytics.py`: Fallback embedding Gemini → OpenAI, tìm kiếm ngữ nghĩa 0 từ khóa trùng, đo lường chuyển đổi & GMV, đồng bộ phân trang + dọn vector món đã xóa và bảo mật 3 webhook endpoint.

---

## 📖 API & SignalR Reference

### Core Backend
- **Swagger UI**: `/swagger`
- **SignalR Hub**: `/notificationHub?access_token={JWT_TOKEN}`
  - **Hub Methods**: `JoinOrderTracking(orderId)` / `LeaveOrderTracking(orderId)`, `JoinOrderChat(orderId, channel)` / `LeaveOrderChat(orderId, channel)` (`1`: Khách↔Quán, `2`: Khách↔Shipper).
  - **Server → Client Events**: `ReceiveNotification`, `OrderOfferReceived`, `OrderOfferExpired`, `ShipperLocationUpdated`, `ReceiveOrderChatMessage`, `OrderChatStateChanged`, `OrderChatIncomingAlert`.

### AI Service (`ai-service`)
| Method | Endpoint | Mô tả |
|---|---|---|
| `GET` | `/health` | Trạng thái service, storage, `pgvector`, provider LLM & lịch sử background sync |
| `POST` | `/api/ai/chat` | Chat với trợ lý AI (trả lời + thẻ gợi ý món + thẻ `OrderDraft` + quick replies) |
| `POST` | `/api/ai/draft/recalculate` | Tính lại `OrderDraft` khi khách sửa trên UI (**0 token LLM**) |
| `GET` / `DELETE` | `/api/ai/sessions`, `/sessions/latest`, `/sessions/{id}` | Quản lý & khôi phục lịch sử hội thoại theo tài khoản |
| `POST` | `/api/ai/events/order-confirmed` | Ghi nhận lượt chốt đơn thành công từ AI (Conversion & GMV) |
| `GET` | `/api/ai/metrics` | Thống kê tỷ lệ chuyển đổi, GMV, latency, phân bổ provider *(Admin)* |
| `POST` | `/api/ai/embeddings/sync` | Đồng bộ phân trang toàn bộ danh mục món + dọn vector món đã xóa *(Admin / Owner)* |
| `POST` / `DELETE` | `/api/ai/webhooks/products/{upsert,bulk-sync,{id}}` | Webhook nội bộ từ Backend `.NET` đồng bộ vector tức thời *(Header `X-AI-Webhook-Secret`)* |
