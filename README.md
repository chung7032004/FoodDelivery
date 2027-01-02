<div align="center">

# 🍔 EatRush — Production-Ready AI Food Delivery Platform

**Nền tảng đặt & giao đồ ăn trực tuyến đa vai trò chuẩn Production tích hợp Trợ lý AI đặt món (Chat-to-Order), Đồng bộ giao diện Realtime không cần F5, Theo dõi GPS trực tiếp, Thanh toán VNPay an toàn & Tài chính đa bên.**

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![React 18](https://img.shields.io/badge/React-18-61DAFB?logo=react&logoColor=black)](https://react.dev/)
[![TypeScript](https://img.shields.io/badge/TypeScript-5-3178C6?logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![Python FastAPI](https://img.shields.io/badge/FastAPI-Python%203.12-009688?logo=fastapi&logoColor=white)](https://fastapi.tiangolo.com/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-Neon%20%2B%20pgvector-4169E1?logo=postgresql&logoColor=white)](https://neon.tech/)
[![SignalR](https://img.shields.io/badge/Realtime-SignalR-FF6B35)](https://learn.microsoft.com/aspnet/core/signalr/)
[![GitHub Actions CI](https://img.shields.io/badge/CI-GitHub%20Actions-2088FF?logo=githubactions&logoColor=white)](.github/workflows/ci.yml)
[![Docker Non-Root](https://img.shields.io/badge/Docker-Non--Root%20%7C%20Render%20%7C%20Vercel-2496ED?logo=docker&logoColor=white)](https://www.docker.com/)

</div>

---

## 📑 Mục lục

1. [Tổng quan hệ thống](#-tổng-quan-hệ-thống)
2. [Kiến trúc tổng thể (System Architecture)](#-kiến-trúc-tổng-thể-system-architecture)
3. [Vòng đời đơn hàng & Thanh toán VNPay an toàn](#-vòng-đời-đơn-hàng--thanh-toán-vnpay-an-toàn)
4. [Phân hệ Trợ lý AI (EatRush AI Chat-to-Order)](#-phân-hệ-trợ-lý-ai-eatrush-ai-chat-to-order)
5. [Chuẩn Production, Bảo mật & Đồng bộ Realtime](#-chuẩn-production-bảo-mật--đồng-bộ-realtime)
6. [Điểm nổi bật về Kiến trúc & Design Patterns](#-điểm-nổi-bật-về-kiến-trúc--design-patterns)
7. [Các phân hệ nghiệp vụ theo 4 vai trò](#-các-phân-hệ-nghiệp-vụ-theo-4-vai-trò)
8. [Công nghệ sử dụng](#-công-nghệ-sử-dụng)
9. [Cấu trúc thư mục](#-cấu-trúc-thư-mục)
10. [Cài đặt & Chạy Local (1-Click & Thủ công)](#-cài-đặt--chạy-local-1-click--thủ-công)
11. [Triển khai Production & CI/CD](#-triển-khai-production--cicd)
12. [Kiểm thử tự động (137 Test Cases)](#-kiểm-thử-tự-động-137-test-cases)
13. [API, Health Check & SignalR Reference](#-api-health-check--signalr-reference)

---

## 🌟 Tổng quan hệ thống

**EatRush** là hệ thống thương mại điện tử giao đồ ăn khép kín phục vụ **4 nhóm tác nhân**, được tối ưu từ trải nghiệm người dùng realtime đến độ tin cậy & bảo mật chuẩn Production:

| Vai trò | Khả năng nổi bật |
|---|---|
| 👤 **Khách hàng (Customer)** | Tìm kiếm món không dấu + AI ngữ nghĩa (`pgvector`), tùy chọn Topping/Modifiers, đặt món qua **Trợ lý AI Chat-to-Order**, thanh toán **COD / VNPay (kèm thanh toán lại trong 15 phút) / Ví nội bộ**, theo dõi GPS tài xế trực tiếp và chat với Quán/Shipper ngay trong đơn. |
| 🏪 **Nhà hàng (Owner & Staff)** | Quản lý thực đơn, Topping/Modifiers, giá vốn, nhập Excel hàng loạt, mã giảm giá quán, vận hành đơn realtime (chỉ nhận đơn VNPay sau khi khách đã thanh toán), xử lý hết món, phân tích doanh thu/lợi nhuận và xuất báo cáo Excel/PDF. |
| 🛵 **Tài xế (Shipper)** | Bật/tắt Online, nhận lời mời điều phối 30 giây theo khoảng cách GPS gần nhất, phát tọa độ trực tiếp, quản lý hạn mức COD, chat với khách và rút tiền thu nhập. |
| 🛡️ **Quản trị viên (Admin)** | Phê duyệt Nhà hàng/Shipper, phân quyền động (RBAC), thu hồi quyền & xử lý khiếu nại khôi phục quyền, quản trị **Tài chính sàn & Đối soát ví (Settlement/Rút tiền)**, Voucher toàn sàn và **Dashboard phân tích AI**. |

---

## 🏛️ Kiến trúc tổng thể (System Architecture)

Dự án kết hợp **Layered / Clean Architecture** trên `.NET 8` cho nghiệp vụ cốt lõi và tách riêng **Microservice AI độc lập** (`Python FastAPI`) để đảm bảo tính sẵn sàng cao, dễ mở rộng và không ảnh hưởng luồng đặt đơn khi LLM gặp sự cố.

```mermaid
flowchart LR
    subgraph Client["🌐 Frontend (React 18 + TypeScript + Vite)"]
        UI["Lazy-Loaded UI + ErrorBoundary"]
        SyncBus["RealtimeSync Bus + TanStack Query\n(No-F5 Auto Refresh & Cross-Tab Auth)"]
        AIWidget["AiOrderChatWidget & AiOrderDraftCard"]
        MapRealtime["Leaflet Map & SignalR Client"]
    end

    subgraph Core["⚙️ Core Backend (ASP.NET Core 8 Web API)"]
        Guard["Rate Limiter + Security Headers\n+ Health Checks (/health/live & /ready)"]
        API["18 REST Controllers + Dynamic RBAC\n+ Idempotency-Key Deduplication"]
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
        PG[("PostgreSQL / Neon\nCore + Idempotency + ai_* + pgvector")]
        LLM["Gemini (Primary) -> Groq -> OpenAI"]
        Ext["VNPay / OpenRouteService / Cloudinary / Email Relay"]
    end

    UI --> SyncBus
    SyncBus -->|REST + JWT + Idempotency-Key| Guard --> API
    MapRealtime <-->|WebSocket| Hub
    Hub -->|Push Events & Role Refresh| SyncBus
    AIWidget -->|Chat & 0-token Draft Recalc| Agent
    AIWidget -->|Confirm Direct Order| Guard

    API --> FSM
    API --> Finance
    API --> PG
    Worker --> PG
    Worker --> Hub
    API --> Ext

    Agent -->|Verify JWT & Live Data| API
    Agent --> Router --> LLM
    Agent --> Hybrid --> PG
    SyncCron -->|Paginated Sync & Prune Orphans| API
    SyncCron --> PG
    Webhook -.->|Real-time Upsert / Delete / Bulk Sync| SyncCron
```

---

## 🔄 Vòng đời đơn hàng & Thanh toán VNPay an toàn

### 1. Order State Machine
Mọi chuyển đổi trạng thái đơn hàng đều được kiểm soát tập trung bởi `OrderStateMachine.cs` theo đúng vai trò thực hiện (`Customer`, `Restaurant`, `Shipper`, `Admin`, `System`), chống thao tác sai luồng hoặc gian lận trạng thái.

```mermaid
stateDiagram-v2
    [*] --> Pending : Khách tạo đơn (COD / Ví / VNPay)

    Pending --> WaitingCustomerDecision : Quán báo hết món
    Pending --> Confirmed : Quán xác nhận đơn
    Pending --> Cancelled : Khách hủy / Quán từ chối / VNPay quá 15 phút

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

### 2. Cơ chế cô lập đơn VNPay chưa thanh toán & Thanh toán lại trong 15 phút
Khắc phục triệt để tình huống khách mở cổng VNPay rồi thoát giữa chừng hoặc thanh toán trễ khi quán đã đóng cửa / hết món:

```mermaid
sequenceDiagram
    actor User as Khách hàng
    participant FE as Frontend
    participant BE as Backend (.NET 8)
    participant VNPay as Cổng VNPay
    participant Rest as Nhà hàng

    User->>FE: Chọn thanh toán VNPay & đặt đơn
    FE->>BE: POST /api/orders/* (kèm Idempotency-Key)
    BE-->>BE: Tạo đơn Pending + PaymentStatus = Unpaid\n(Ẩn khỏi màn hình Nhà hàng, chưa phát thông báo quán)
    BE-->>FE: Trả paymentUrl
    FE->>VNPay: Redirect sang VNPay

    alt Thanh toán thành công (ResponseCode = 00)
        VNPay->>FE: Callback /payment-callback
        FE->>BE: GET /api/payment/vnpay-verify
        BE-->>BE: Đổi PaymentStatus = Paid & gửi thông báo tới Nhà hàng
        BE-->>Rest: Đơn xuất hiện realtime trên RestaurantOrdersPage
        FE-->>FE: emitRealtimeRefresh(['orders','wallet']) -> Không cần F5
    else Thoát giữa chừng / Thanh toán thất bại
        VNPay->>FE: Callback mã lỗi (hoặc khách đóng tab)
        Note over FE,BE: Đơn giữ trạng thái "Chờ thanh toán VNPay" + đồng hồ đếm ngược 15 phút
        User->>FE: Bấm "Thanh toán lại qua VNPAY" (trong 15 phút)
        FE->>BE: POST /api/orders/{id}/retry-vnpay
        BE-->>BE: Pre-flight check: Quán còn mở cửa? Tất cả món & topping còn bán?
        alt Quán đã đóng / Hết món
            BE-->>FE: Từ chối mở cổng & báo rõ lý do (không để khách trả tiền oan)
        else Hợp lệ & còn hạn
            BE-->>FE: Tạo link VNPay mới
        end
    else Quá 15 phút chưa thanh toán
        BE-->>BE: OrderAutomationBackgroundService tự động hủy đơn & thông báo khách
    end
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

### 2. Đồng bộ dữ liệu `pgvector` (Hybrid Sync 3 lớp)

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

### 3. Bộ 6 công cụ AI & Tối ưu chi phí

| Thành phần | Chi tiết triển khai |
|---|---|
| **6 Grounded Tools** | `search_products`, `get_user_addresses`, `get_available_vouchers`, `build_order_draft`, `get_my_order_history` (đặt lại đơn cũ & món hay ăn), `get_my_active_orders` (hỏi trạng thái đơn & khoảng cách shipper). |
| **Multi-Provider LLM Router** | Ưu tiên **Gemini (`gemini-3.5-flash-lite`)** → tự động fallback sang **Groq (`openai/gpt-oss-120b`)** → **OpenAI (`gpt-4o-mini`)** kèm **cooldown 60s** khi gặp `429`/hết quota/`5xx`/timeout. |
| **Hybrid Semantic Search** | Embedding 768 chiều (`gemini-embedding-001` → fallback `text-embedding-3-small`), truy vấn cosine native trên `pgvector` (fallback JSON cosine nếu DB chưa bật `pgvector`). |
| **Smart Ranking 6 yếu tố** | Khớp từ khóa tiếng Việt không dấu & chịu lỗi chính tả (`difflib`) + điểm ngữ nghĩa `pgvector` + rating có trọng số review + khoảng cách GPS Haversine + voucher quán/sàn + món nổi bật. |
| **Context & Cost Optimization** | Lưu lịch sử đầy đủ trên PostgreSQL, cắt **Sliding Window** khi gửi LLM + tiêm **Compact Draft**; chỉnh đơn trên UI qua `/draft/recalculate` tốn **0 token LLM**. |

---

## 🛡️ Chuẩn Production, Bảo mật & Đồng bộ Realtime

Hệ thống đã được gia cố đầy đủ theo checklist vận hành Production:

| Hạng mục | Cơ chế triển khai | Lợi ích thực tế |
|---|---|---|
| **Auth Rate Limiting** | `SlidingWindowRateLimiter` phân vùng theo IP trên `/api/auth/login`, `/register`, `/send-otp`, `/reset-password` (HTTP `429` JSON tiếng Việt). | Chống brute-force mật khẩu & spam OTP email. |
| **Production Security Hardening** | Fail-fast nếu `TokenSecretKey` thiếu hoặc `< 32` ký tự ở Production; chỉ bật Swagger khi `Development`; gắn `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `HSTS`. | Loại bỏ rủi ro lộ API spec, secret mặc định, clickjacking và MIME sniffing. |
| **Idempotency-Key Deduplication** | Bảng `IdempotencyRecords` với Unique Constraint `(UserId, Scope, Key)` cho `checkout`, `buy-now`, `direct`, `withdrawal`. | Chống tạo trùng đơn hàng / trùng lệnh rút tiền khi mạng lag hoặc double-click. |
| **Liveness & Readiness Probes** | `GET /health/live` (200 ngay, không query DB) và `GET /health/ready` (ping PostgreSQL, trả `503` khi DB lỗi). | Cho phép Render/Docker/K8s tự khởi động lại và ngắt traffic khi DB mất kết nối. |
| **Non-Root Docker Containers** | Cả `backend/Dockerfile` và `ai-service/Dockerfile` chạy bằng user `appuser` không có quyền root. | Giảm thiểu blast radius nếu xảy ra lỗ hổng thực thi trong container. |
| **Structured JSON Logging** | Loại bỏ 100% `Console.WriteLine`, chuẩn hóa `ILogger` xuất JSON có ngữ cảnh (`TraceId`, `OrderId`, `UserId`), không log mật khẩu/token; hỗ trợ gắn Sentry qua biến môi trường. | Dễ truy vết sự cố theo request trên Render / ELK / Datadog. |
| **Frontend Resilience & Code-Splitting** | `ErrorBoundary` bọc toàn app + `React.lazy` / `Suspense` tách bundle theo từng nhóm trang (Customer / Restaurant / Shipper / Admin). | Không bị trắng trang khi lỗi runtime và giảm dung lượng tải trang lần đầu. |
| **Realtime UI Sync (Không cần F5)** | Bus `realtimeSync.ts` nối SignalR (`NotificationRealtime`), VNPAY callback và mọi mutation với React Query + silent refresh khi đổi tab; tự làm mới JWT `roles` live + đồng bộ token xuyên tab (`storage` event) + `queryClient.clear()` khi đổi tài khoản. | Đơn hàng, số dư ví, danh mục, hồ sơ duyệt và quyền vai trò tự cập nhật tức thì trên giao diện mà không cần tải lại trang. |
| **CI Pipeline tự động** | `.github/workflows/ci.yml` chạy song song 3 job (`backend`, `ai-service`, `frontend`) trên mọi push/PR. | Chặn code lỗi biên dịch/test trước khi Render & Vercel auto-deploy. |

---

## 🧩 Điểm nổi bật về Kiến trúc & Design Patterns

| Cơ chế / Pattern | Triển khai trong mã nguồn | Vai trò |
|---|---|---|
| **Finite State Machine (FSM)** | `OrderStateMachine.cs`, `OrderAction.cs`, `ActorRole.cs` | Kiểm soát chặt chẽ mọi chuyển đổi trạng thái đơn hàng theo đúng vai trò. |
| **Concurrency & Idempotency** | `RowVersion`, `ExecuteUpdateAsync`, `pg_advisory_xact_lock`, `IdempotencyService.cs` | Chống nhận trùng đơn, chống trừ ví 2 lần và chống trùng yêu cầu tạo đơn/rút tiền. |
| **Strategy + Template Method** | `ShippingFeeCalculatorTemplate`, `StandardShippingCalculator`, `ExpressShippingCalculator` | Chuẩn hóa quy trình tính phí ship (*lộ trình → phí nền → phụ phí → làm tròn → trần phí*). |
| **Pipeline / Decorator** | `SurchargePipeline.cs` (`PeakHour`, `Night`, `FreeShipOverAmount`) | Tính phụ phí linh hoạt theo giờ cao điểm, ban đêm và ngưỡng miễn phí ship. |
| **Chain of Responsibility + Decorator** | `ModifierValidationChain.cs`, `ProductPriceCalculator.cs`, `ProductModifierResolver.cs` | Kiểm tra hợp lệ Topping/Modifiers (trùng lặp, thuộc món, còn hàng, min/max chọn) và cộng giá snapshot. |
| **Specification + Strategy Search** | `ProductSearchService.cs`, `PostgresLevel2SearchStrategy.cs`, `ProductFilterSpecifications.cs`, `ProductSortStrategies.cs` | Tìm kiếm món Level 2 chuẩn hóa tiếng Việt không dấu kết hợp lọc đa tiêu chí và sắp xếp. |
| **Multi-Party Finance & Settlement** | `OrderSettlementService.cs`, `PlatformFinanceService.cs`, `OnlinePartnerSettlementStrategy.cs`, `CodPartnerSettlementStrategy.cs`, `ShipperCodPolicyService.cs` | Đối soát tự động doanh thu sàn/nhà hàng/tài xế cho cả Online và COD, quản lý ví sàn, nạp tiền và duyệt rút tiền. |
| **Strategy (Payment / Voucher / Dispatch)** | `PaymentGatewayResolver` (`Cash`, `VnPay`, `Wallet`), `VoucherDiscountResolver`, `NearestShipperStrategy` | Tách biệt cổng thanh toán, quy tắc giảm giá và thuật toán tìm tài xế gần nhất. |
| **Proxy / Cache-Aside** | `CachedRoutingService.cs`, `OpenRouteServiceRoutingService.cs` | Cache khoảng cách lộ trình trong `IMemoryCache` và tự fallback Haversine khi ORS lỗi. |
| **Dynamic RBAC & Role Appeals** | `PermissionHandler.cs`, `PermissionPolicyProvider.cs`, `UserRoleAccessService.cs` | Phân quyền động theo permission, thu hồi quyền có lý do và khôi phục quyền qua quy trình khiếu nại (bao gồm trường hợp hồ sơ đã duyệt bị thiếu role). |

---

## 👥 Các phân hệ nghiệp vụ theo 4 vai trò

### 1. Khách hàng (Customer)
- Tìm kiếm món Level 2 (không dấu, lọc giá/danh mục/nhà hàng, sắp xếp đa tiêu chí) và trang chi tiết nhà hàng.
- Tùy chọn **Topping / Modifiers**, chọn địa chỉ giao hàng trực quan trên bản đồ **Leaflet**.
- **Trợ lý AI đặt món (`AiOrderChatWidget`)**: hỏi gợi ý món theo khẩu vị/ngân sách, tự dựng thẻ đơn nháp áp voucher tốt nhất, sửa đơn 0-token trên thẻ, đặt lại đơn cũ hoặc hỏi tình trạng đơn đang giao.
- Thanh toán **COD / VNPay / Ví nội bộ**, hỗ trợ **thanh toán lại VNPay trong 15 phút** kèm đếm ngược trực tiếp và tự kiểm tra món/quán trước khi mở cổng.
- Theo dõi GPS tài xế realtime (`OrderLiveTrackingModal`), xử lý đề xuất hết món (`OutOfStockProposalModal`), chat với Quán & Shipper trong đơn (`OrderChatModal`), đánh giá món, khiếu nại quyền và khôi phục mật khẩu bằng **OTP 6 số qua Email**.

### 2. Nhà hàng (Restaurant Owner & Staff)
- Đăng ký mở quán (hiển thị rõ trạng thái chờ duyệt / từ chối / bị thu hồi quyền kèm lối tắt gửi khiếu nại), cấu hình giờ mở/đóng cửa, tọa độ và quản lý nhân viên quán (`Staff`).
- Quản lý thực đơn & **Topping/Modifiers** (`RestaurantModifiersPage`): CRUD món/danh mục, nhiều ảnh, giá vốn (`CostPrice`), bật/tắt còn món và **nhập Excel hàng loạt** — tự đồng bộ vector tìm kiếm AI và làm mới cache khách hàng.
- Quản lý Voucher quán, vận hành đơn hàng realtime (báo hết món, thời gian chuẩn bị, tìm lại tài xế, chat với khách).
- **Dashboard phân tích doanh thu & lợi nhuận**: biểu đồ doanh thu/lợi nhuận, khung giờ cao điểm và **xuất báo cáo Excel (`.xlsx`) / PDF**.

### 3. Tài xế (Shipper)
- Đăng ký hồ sơ tài xế (CCCD, phương tiện, biển số; hỗ trợ theo dõi trạng thái hồ sơ & khiếu nại quyền), bật/tắt Online và phát tọa độ GPS trực tiếp.
- Nhận lời mời đơn 30 giây (`ShipperOfferModal`) ưu tiên tài xế gần nhất, từ chối kèm lý do để chuyển ngay cho tài xế tiếp theo.
- Quy trình giao nhận khép kín, kiểm soát hạn mức giữ tiền COD (`ShipperCodPolicyService`), chat với khách và rút tiền thu nhập.

### 4. Quản trị viên (Admin)
- Dashboard tổng quan realtime, duyệt hồ sơ Nhà hàng & Shipper, kiểm duyệt đánh giá, quản lý tài khoản/danh mục/món/đơn hàng và Voucher toàn sàn.
- Phân quyền động, thu hồi quyền (`UserRoleRestriction`) và xử lý khiếu nại khôi phục quyền (`AdminRoleAppealsPage`).
- **Quản trị Tài chính sàn (`AdminFinancePage`)**: theo dõi ví sàn, hoa hồng, công nợ COD shipper, đối soát đơn hàng và phê duyệt nạp/rút tiền.
- **Quản trị & Phân tích AI (`AdminAiAnalyticsPage`)**: theo dõi lượt chat, phễu chuyển đổi `Chat → Draft → Order`, GMV từ AI, độ trễ, phân bổ LLM provider, trạng thái `pgvector` và kích hoạt đồng bộ Embeddings thủ công.

---

## 🛠 Công nghệ sử dụng

| Tầng | Công nghệ chính |
|---|---|
| **Core Backend** | ASP.NET Core 8 Web API, Entity Framework Core 8, Dapper, SignalR, Rate Limiting Middleware, ClosedXML, Swagger/OpenAPI |
| **AI Microservice** | Python 3.12, FastAPI, Uvicorn, SQLAlchemy Async (`asyncpg`), HTTPX, Pydantic v2, `pgvector` |
| **LLM & Embeddings** | Google Gemini (`gemini-3.5-flash-lite`, `gemini-embedding-001`), Groq (`openai/gpt-oss-120b`), OpenAI (`gpt-4o-mini`, `text-embedding-3-small`) |
| **Frontend** | React 18, TypeScript 5, Vite 5, Tailwind CSS v4, TanStack Query v5, React Router v6, Axios, SignalR Client, Leaflet, Lucide React, Sonner |
| **Database & DevOps** | PostgreSQL 14+ / Neon (`pgvector`), Docker (Non-Root), GitHub Actions CI, Render, Vercel, Cloudinary, VNPay Sandbox, OpenRouteService, Google Apps Script Email Relay / SMTP |
| **Testing** | xUnit + Moq + EF Core SQLite In-Memory (`FoodDelivery.Tests`), Pytest + Pytest-Asyncio (`ai-service/tests`) |

---

## 📁 Cấu trúc thư mục

```text
FoodDelivery/
├── .github/workflows/ci.yml                 # CI 3 job song song (backend, ai-service, frontend)
├── start-dev.bat & start-dev.ps1            # Khởi chạy nhanh cả 3 server local trong 1 click
│
├── backend/                                 # ASP.NET Core 8 Web API (Core Platform)
│   ├── BackgroundServices/                  # OrderAutomationBackgroundService (tự hủy đơn VNPay quá 15p, điều phối...)
│   ├── Common/                              # Result, HttpErrors, PagedResponse, Options (Shipping, Vnpay, OrderAutomation, AiWebhook)
│   ├── Constants/                           # Enums, Permissions, RoleIds
│   ├── Controller/                          # 18 API Controllers (Auth, Orders, OrderChat, Modifier, AdminFinance, Shipper, Staff, Wallet, Voucher...)
│   ├── Data/                                # FoodContext, InitialAdminSeeder
│   ├── DTOs/ & Entities/                    # Domain Models, IdempotencyRecord & Request/Response DTOs
│   ├── Hubs/                                # NotificationHub (Notifications, Live GPS Tracking, In-Order Chat)
│   ├── Middlewares/                         # GlobalExceptionHandler, PermissionHandler/PolicyProvider
│   ├── Migrations/                          # EF Core PostgreSQL Migrations (gồm AddIdempotencyRecords)
│   ├── Repositories/                        # Repository Pattern & UnitOfWork
│   ├── Service/
│   │   ├── Interfaces/                      # Service contracts (IAiEmbeddingWebhookService, IIdempotencyService...)
│   │   └── Implements/
│   │       ├── Finance/                     # PlatformFinance, OrderSettlement, Cod/Online strategies, WalletTopUp, Withdrawal
│   │       ├── Modifiers/                   # ModifierValidationChain, ProductPriceCalculator, ProductModifierResolver
│   │       ├── Payment/                     # Cash, VNPay & Wallet payment gateways
│   │       ├── Search/                      # Level 2 Search (Vietnamese normalizer, Specifications, Sort & Text strategies)
│   │       ├── Shipping/                    # Fee calculators, Surcharge pipeline, Routing cache, NearestShipperStrategy
│   │       ├── StateMachine/                # OrderStateMachine
│   │       ├── Voucher/                     # Discount strategies
│   │       ├── IdempotencyService.cs        # Chống trùng đơn & trùng rút tiền theo Idempotency-Key
│   │       ├── UserRoleAccessService.cs     # Quản lý thu hồi/khôi phục quyền & khiếu nại
│   │       └── AiEmbeddingWebhookService.cs # Fire-and-forget webhook đồng bộ vector sang ai-service
│   ├── Dockerfile (non-root appuser) & appsettings.Example.json
│   └── Program.cs                           # Rate Limiter, Security Headers, Fail-fast JWT, Health Checks, JSON Logging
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
│   ├── Dockerfile (non-root appuser) & requirements.txt & .env.example
│   └── README.md
│
├── frontend/                                # React 18 + TypeScript + Vite
│   ├── src/
│   │   ├── components/
│   │   │   ├── ai/                          # AiOrderChatWidget, AiOrderDraftCard, AiProductSuggestionList
│   │   │   ├── account/                     # Profile, Orders (countdown retry VNPay), Addresses, Reviews, Wallet, Security tabs
│   │   │   ├── common/                      # ErrorBoundary fallback UI
│   │   │   ├── modals/                      # OrderChatModal, OrderLiveTrackingModal, ShipperOfferModal, OutOfStockProposalModal...
│   │   │   ├── notifications/               # NotificationBell & NotificationRealtime (SignalR + Live Role Refresh)
│   │   │   └── restaurant/                  # RevenueProfitChart, PeakHoursChart
│   │   ├── pages/                           # Lazy-loaded Public, Auth, Admin, Restaurant, Shipper pages
│   │   ├── services/                        # api (cross-tab token sync), realtimeSync (no-F5 bus), aiAssistant, order, chat, tracking, wallet, finance, modifier, voucher...
│   │   └── types/ & utils/ & routes/
│   └── vercel.json & vite.config.ts
│
├── FoodDelivery.Tests/                      # 24 xUnit test suites (118 test cases)
└── README.md
```

---

## 🚀 Cài đặt & Chạy Local (1-Click & Thủ công)

### Yêu cầu môi trường
- **.NET SDK**: `8.0+`
- **Python**: `3.12+` (cho `ai-service`)
- **Node.js**: `18.x` hoặc `20.x`
- **PostgreSQL**: `14+` (khuyến nghị bật sẵn extension `pgvector`, hoặc dùng **Neon PostgreSQL**)

### 1. Clone & cấu hình môi trường lần đầu
```bash
git clone https://github.com/chung7032004/FoodDelivery.git
cd FoodDelivery
```

- **Core Backend (`backend/appsettings.json`)**: copy từ [backend/appsettings.Example.json](backend/appsettings.Example.json), cấu hình PostgreSQL, `TokenSecretKey` (≥ 32 ký tự), VNPay, ORS, Email và block `AiService`:
  ```json
  "AiService": {
    "Enabled": true,
    "BaseUrl": "http://localhost:8001",
    "WebhookSecret": "your-shared-secret",
    "TimeoutSeconds": 5
  }
  ```
- **AI Service (`ai-service/.env`)**:
  ```powershell
  cd ai-service
  python -m venv .venv
  .\.venv\Scripts\Activate.ps1
  pip install -r requirements.txt
  Copy-Item .env.example .env
  ```
  Điền `BACKEND_API_URL=https://localhost:7147/api` (`BACKEND_VERIFY_SSL=false` cho dev local), `DATABASE_URL`, `GEMINI_API_KEY` (tùy chọn `GROQ_API_KEY`) và `AI_WEBHOOK_SECRET` *(trùng với `AiService:WebhookSecret` ở Backend)*.
- **Frontend (`frontend/.env`)**:
  ```env
  VITE_API_URL=https://localhost:7147/api
  VITE_AI_API_URL=http://localhost:8001
  ```
  Sau đó chạy `cd frontend && npm install`.

### 2. Khởi chạy nhanh cả 3 server (Windows 1-Click)
Sau khi đã cấu hình môi trường ở bước 1, chỉ cần nhấp đúp **`start-dev.bat`** hoặc chạy:
```powershell
.\start-dev.ps1
```
Script sẽ mở 3 cửa sổ riêng cho **Backend (.NET)**, **AI Service (FastAPI)** và **Frontend (Vite)**:
- Core Backend API: `https://localhost:7147` · Swagger UI (Dev only): `https://localhost:7147/swagger`
- AI Service: `http://localhost:8001` · Health check: `http://localhost:8001/health`
- Frontend Web App: `http://localhost:5173`

*(Tùy chọn — Chạy từng dịch vụ thủ công)*:
```powershell
# Terminal 1: Backend (.NET 8)
cd backend; dotnet run

# Terminal 2: AI Service (FastAPI)
cd ai-service; .\.venv\Scripts\uvicorn.exe app.main:app --reload --port 8001

# Terminal 3: Frontend (Vite)
cd frontend; npm run dev
```

*(Tùy chọn — Seed tài khoản Admin lần đầu)*: đặt đủ 4 biến môi trường `InitialAdmin__Email`, `InitialAdmin__Password` (≥ 12 ký tự), `InitialAdmin__FullName`, `InitialAdmin__Phone` (10 số, bắt đầu bằng `0`) trước khi chạy Backend.

---

## ☁️ Triển khai Production & CI/CD

### Continuous Integration (GitHub Actions)
Workflow [.github/workflows/ci.yml](.github/workflows/ci.yml) tự động chạy 3 job song song khi có `push` hoặc `pull_request` lên `main` / `dev`:
1. **`backend`**: `dotnet restore` → `dotnet build` → `dotnet test`
2. **`ai-service`**: cài `requirements.txt` → `pytest`
3. **`frontend`**: `npm ci` → `npx tsc --noEmit` → `npm run build`

### Môi trường triển khai (Render + Vercel + Neon)

| Dịch vụ | Nền tảng | Thư mục gốc | Cấu hình cốt lõi |
|---|---|---|---|
| **Database** | **Neon PostgreSQL** | — | Hỗ trợ sẵn `pgvector` + SSL (`SSL Mode=Require`). |
| **Core Backend** | **Render (Docker Non-Root)** | `backend` | `ConnectionStrings__Default`, `TokenSecretKey` (**bắt buộc ≥ 32 ký tự**, Fail-fast nếu thiếu), `Vnpay__ReturnUrl`, `Cors__AllowedOrigins`, `Cloudinary__*`, `Email__AppsScriptUrl`, `AiService__BaseUrl`, `AiService__WebhookSecret`. Health check path: `/health/ready`. |
| **AI Service** | **Render (Docker Non-Root)** | `ai-service` | `BACKEND_API_URL`, `BACKEND_VERIFY_SSL=true`, `DATABASE_URL`, `CORS_ALLOWED_ORIGINS`, `GEMINI_API_KEY`, `GROQ_API_KEY`, `AI_WEBHOOK_SECRET`, `EMBEDDING_BACKGROUND_SYNC_ENABLED=true`. Health check path: `/health`. |
| **Frontend** | **Vercel** | `frontend` | `VITE_API_URL=https://<backend>.onrender.com/api`, `VITE_AI_API_URL=https://<ai-service>.onrender.com` (SPA routing sẵn trong [frontend/vercel.json](frontend/vercel.json)). |

> **Lưu ý Webhook Production:** Đặt `AiService__WebhookSecret` trên Backend và `AI_WEBHOOK_SECRET` trên AI Service giống hệt nhau để kích hoạt đồng bộ vector tức thời khi chủ quán tạo/sửa/xóa món.

---

## 🧪 Kiểm thử tự động (137 Test Cases)

Dự án có tổng cộng **137 test cases tự động** phủ cả Backend `.NET` và AI Microservice `Python`:

### 1. Core Backend — 24 test suites (118 xUnit tests)
```bash
dotnet test FoodDelivery.Tests/FoodDelivery.Tests.csproj -c Release
```
Bao gồm: `DirectOrderTests`, `IdempotencyTests`, `OrderAutomationTests`, `OrderDispatchTests`, `OrderCancellationTests`, `OrderPaymentTests`, `OrderChatServiceTests`, `PlatformFinanceTests`, `WalletCashFlowTests`, `WalletPaymentTests`, `WalletServiceTests`, `ProductModifierTests`, `ProductSearchTests`, `VoucherServiceTests`, `ReviewServiceTests`, `RestaurantAnalyticsTests`, `RestaurantServiceTests`, `RestaurantRepositoryTests`, `PermissionAuthorizationTests`, `UserRoleAccessTests`, `EmailAndPasswordResetTests`, v.v.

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

## 📖 API, Health Check & SignalR Reference

### Core Backend
- **Swagger UI (chỉ bật ở Development)**: `/swagger`
- **Health Checks**:
  - `GET /health/live` — Liveness probe (`200 OK`, không truy vấn DB)
  - `GET /health/ready` — Readiness probe (kiểm tra kết nối PostgreSQL, trả `503 Service Unavailable` nếu DB lỗi)
- **Idempotency Header**: gửi kèm `Idempotency-Key: <uuid>` trên `POST /api/orders/checkout`, `/buy-now`, `/direct` và `POST /api/wallet/withdrawals` để đảm bảo an toàn khi gửi lặp request.
- **VNPay Retry**: `POST /api/orders/{orderId}/retry-vnpay` (kiểm tra quán mở cửa, còn món & còn hạn 15 phút trước khi cấp lại link thanh toán).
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
