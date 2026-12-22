# 🍔 EatRush — FoodDelivery Platform

Hệ thống đặt & giao đồ ăn trực tuyến đa vai trò (**Full-stack Food Ordering & Delivery Platform**), xây dựng theo kiến trúc **Layered / Clean Architecture** trên nền tảng **ASP.NET Core 8 Web API**, **PostgreSQL (EF Core 8)**, **SignalR Realtime** và **React 18 + TypeScript + Vite + Tailwind CSS**.

Hệ thống vận hành khép kín cho 4 nhóm tác nhân: **Khách hàng (Customer)**, **Chủ nhà hàng & Nhân viên (Restaurant Owner / Staff)**, **Tài xế (Shipper)** và **Quản trị viên (Admin)**.

---

## 📑 Mục lục
1. [Điểm nổi bật về Kiến trúc & Design Patterns](#-điểm-nổi-bật-về-kiến-trúc--design-patterns)
2. [Công nghệ sử dụng](#-công-nghệ-sử-dụng)
3. [Các phân hệ nghiệp vụ](#-các-phân-hệ-nghiệp-vụ)
4. [Cấu trúc thư mục](#-cấu-trúc-thư-mục)
5. [Yêu cầu môi trường](#-yêu-cầu-môi-trường)
6. [Cài đặt & Chạy Local](#-cài-đặt--chạy-local)
7. [Triển khai Production (Render + Vercel + Neon)](#-triển-khai-production-render--vercel--neon)
8. [Kiểm thử tự động (59 Unit Tests)](#-kiểm-thử-tự-động-59-unit-tests)
9. [API & SignalR Hub Reference](#-api--signalr-hub-reference)

---

## 🧩 Điểm nổi bật về Kiến trúc & Design Patterns

| Cơ chế / Pattern | Triển khai trong mã nguồn | Vai trò |
|---|---|---|
| **Finite State Machine (FSM)** | `OrderStateMachine.cs`, `OrderAction.cs`, `ActorRole.cs` | Kiểm soát chặt chẽ mọi chuyển đổi trạng thái đơn (`Pending` → `WaitingCustomerDecision` → `Confirmed` → `Preparing` → `ReadyForPickup` → `Shipping` → `Completed` / `Cancelled`) theo đúng vai trò thực hiện. |
| **Concurrency & Race Condition Control** | `OrderDetail.RowVersion`, `Wallet.RowVersion`, `TryAssignAvailableOrderAsync` (`ExecuteUpdateAsync` + `pg_advisory_xact_lock`) | Đảm bảo chỉ 1 tài xế nhận được đơn khi nhiều tài xế bấm cùng lúc, mỗi tài xế chỉ xử lý 1 đơn hoạt động, chặn tự nhận đơn của chính mình và chống ghi đè số dư ví. |
| **Strategy + Template Method** | `ShippingFeeCalculatorTemplate.cs`, `StandardShippingCalculator.cs`, `ExpressShippingCalculator.cs` | Chuẩn hóa tính phí ship (*lộ trình → phí nền → phụ phí → làm tròn → trần phí*) cho giao tiêu chuẩn và giao hỏa tốc. |
| **Pipeline / Decorator** | `SurchargePipeline.cs` (`PeakHour`, `Night`, `FreeShipOverAmount`) | Tính phụ phí linh hoạt theo khung giờ cao điểm, ban đêm và ngưỡng miễn phí ship. |
| **Strategy (Voucher & Payment & Dispatch)** | `VoucherDiscountResolver.cs`, `PaymentGatewayResolver.cs`, `NearestShipperStrategy.cs` | Tách biệt chiến lược giảm giá (`Percentage`, `FixedAmount`, `FreeShip`), cổng thanh toán (`Cash`, `VnPay`) và chọn tài xế gần quán nhất theo GPS. |
| **Proxy / Cache-Aside** | `CachedRoutingService.cs`, `OpenRouteServiceRoutingService.cs` | Cache khoảng cách lộ trình trong `IMemoryCache` và tự fallback bằng công thức Haversine ($\times 1.33$) khi OpenRouteService gặp sự cố. |
| **Dynamic RBAC & Permissions** | `PermissionHandler.cs`, `PermissionPolicyProvider.cs`, `UserRoleAccessService.cs` | Phân quyền chi tiết theo từng permission, hỗ trợ thu hồi quyền có lý do (`UserRoleRestriction`) và quy trình gửi/duyệt khiếu nại (`UserRoleAppeal`). |
| **Background Worker & Realtime Hub** | `OrderAutomationBackgroundService.cs`, `NotificationHub.cs` | Tự động hủy đơn VNPay quá hạn, điều phối lời mời 30 giây cho shipper, phát GPS trực tiếp và phòng chat riêng theo từng đơn hàng. |

---

## 🛠 Công nghệ sử dụng

### Backend
- **Framework**: ASP.NET Core 8 Web API (`.NET 8.0`)
- **Database & ORM**: PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL`), Entity Framework Core 8, Dapper
- **Xác thực & Bảo mật**: JWT Bearer Access Token + HttpOnly Refresh Token Cookie (`SameSite=None; Secure`), mã hóa mật khẩu `HMACSHA512`, phân quyền động theo Permission
- **Realtime**: ASP.NET Core SignalR (`NotificationHub`)
- **Thanh toán & Tích hợp**: VNPay Sandbox, OpenRouteService (Routing API), Cloudinary (lưu ảnh đám mây), Google Apps Script HTTPS Relay / SMTP (gửi email OTP)
- **Xuất báo cáo**: ClosedXML (Excel `.xlsx`), tự dựng PDF (`RestaurantAnalyticsPdfBuilder`)
- **Tài liệu API**: Swagger / OpenAPI (`Swashbuckle.AspNetCore`)
- **Kiểm thử**: xUnit, Moq, EF Core SQLite In-Memory

### Frontend
- **Core**: React 18, TypeScript, Vite 5
- **Routing & Data Fetching**: React Router v6, TanStack Query v5 (`@tanstack/react-query`)
- **UI & Styling**: Tailwind CSS v4, Lucide React, Sonner (Toast thông báo)
- **Bản đồ**: Leaflet & React-Leaflet (OpenStreetMap)
- **Giao tiếp**: Axios (interceptor tự động refresh token, cấu hình timeout cho cold start), `@microsoft/signalr`

---

## 👥 Các phân hệ nghiệp vụ

### 1. Khách hàng (Customer)
- Duyệt danh mục, tìm kiếm/lọc món ăn, xem chi tiết món và trang công khai của từng nhà hàng.
- Quản lý sổ địa chỉ kèm chọn vị trí trực quan trên bản đồ Leaflet.
- Giỏ hàng, mua ngay (`Buy Now`), ước tính phí ship & khoảng cách thực tế, áp dụng mã giảm giá **Platform / Restaurant Voucher**.
- Thanh toán **Tiền mặt (COD)** hoặc **VNPay**; tích hợp **Ví điện tử nội bộ (Wallet)** tự động hoàn tiền khi hủy đơn đã thanh toán hoặc giao thất bại.
- **Theo dõi trực tiếp trên bản đồ (`OrderLiveTrackingModal`)**: cập nhật tọa độ GPS của tài xế theo thời gian thực qua SignalR.
- **Xử lý hết món (`OutOfStockProposalModal`)**: xác nhận tiếp tục với các món còn lại hoặc hủy đơn khi nhà hàng báo hết món.
- **In-Order Chat thời gian thực (`OrderChatModal`)**: trao đổi riêng với **Nhà hàng** (đặc biệt khi hết món) và **Tài xế** (hỏi đường, hẹn nhận hàng); tự động khóa chat (chỉ đọc lịch sử) khi đơn hoàn tất hoặc bị hủy.
- Đánh giá từng món sau khi hoàn tất đơn, quản lý hồ sơ, đổi mật khẩu và khôi phục mật khẩu bằng **OTP 6 số qua Email**.

### 2. Nhà hàng (Restaurant Owner & Staff)
- Đăng ký mở quán (chờ Admin xét duyệt), quản lý thông tin quán, giờ mở/đóng cửa và tọa độ.
- Quản lý thực đơn: CRUD món ăn/danh mục, tải nhiều ảnh, quản lý giá vốn (`CostPrice`), bật/tắt trạng thái còn món, sắp xếp thứ tự và **nhập món hàng loạt (Bulk Import)**.
- Quản lý mã giảm giá riêng của nhà hàng (`Restaurant Voucher`).
- Vận hành đơn hàng theo thời gian thực: xác nhận đơn kèm thời gian dự kiến nấu (`prepMinutes`), báo hết món (`WaitingCustomerDecision`), chuyển trạng thái chế biến (`Preparing` → `ReadyForPickup`), kích hoạt **Tìm lại tài xế** khi `NoDriverFound`, hủy đơn.
- **Chat trực tiếp với khách hàng** ngay trên thẻ đơn (nổi bật ở trạng thái hết món).
- **Dashboard phân tích doanh thu & lợi nhuận**: biểu đồ doanh thu/lợi nhuận, khung giờ cao điểm và **xuất báo cáo Excel (`.xlsx`) / PDF**.
- Quản lý nhân viên quán (`Staff`).

### 3. Tài xế (Shipper)
- Nộp hồ sơ đăng ký tài xế (CCCD, loại xe, biển số), chờ Admin phê duyệt.
- Bật/tắt trạng thái sẵn sàng nhận đơn (Online/Offline) và phát tọa độ **GPS trực tiếp** về hệ thống.
- **Điều phối mời đơn 30 giây (`ShipperOfferModal`)**: nhận lời mời realtime cho đơn gần nhất với đồng hồ đếm ngược 30 giây, chấp nhận hoặc từ chối kèm lý do để hệ thống lập tức chuyển sang tài xế tiếp theo.
- Quy trình giao hàng: nhận đơn → lấy món tại quán (`Shipping`) → giao thành công (`Completed`) hoặc báo giao thất bại (`Cancelled` + hoàn tiền ví cho khách); hỗ trợ trả đơn trước khi lấy hàng (`Release`).
- **Chat trực tiếp với khách hàng** trên đơn đang nhận và xem lại lịch sử đơn hoàn tất/thu nhập.

### 4. Quản trị viên (Admin)
- Dashboard tổng quan hệ thống.
- Xét duyệt hồ sơ đăng ký nhà hàng và hồ sơ đăng ký tài xế.
- Quản lý người dùng, phân quyền, thu hồi quyền (`UserRoleRestriction`) và xét duyệt khiếu nại khôi phục quyền (`RoleAppeals`).
- Quản lý Voucher toàn sàn (`Platform Voucher`), danh mục, sản phẩm, đơn hàng, phân công tài xế thủ công và kiểm duyệt đánh giá.

---

## 📁 Cấu trúc thư mục

```text
FoodDelivery/
├── backend/                                 # ASP.NET Core 8 Web API
│   ├── BackgroundServices/                  # OrderAutomationBackgroundService
│   ├── Common/                              # Result, HttpErrors, PagedResponse, Options, VnPayLibrary
│   ├── Constants/                           # Enums, Permissions, RoleIds
│   ├── Controller/                          # 16 API Controllers (Auth, Orders, OrderChat, Shipper, Staff, Wallet, Voucher...)
│   ├── Data/                                # FoodContext, InitialAdminSeeder
│   ├── DTOs/                                # Request / Response DTOs theo từng phân hệ
│   ├── Entities/                            # Domain Entities (Order, OrderChatMessage, Wallet, Voucher, Shipper...)
│   ├── Extensions/                          # ClaimsPrincipalExtensions, ResultExtensions
│   ├── Hubs/                                # NotificationHub (user group, order tracking group, order chat groups)
│   ├── Middlewares/                         # GlobalExceptionHandler, PermissionHandler/PolicyProvider
│   ├── Migrations/                          # EF Core PostgreSQL Migrations
│   ├── Repositories/                        # Repository Pattern & UnitOfWork
│   ├── Service/
│   │   ├── Interfaces/                      # Service contracts
│   │   └── Implements/
│   │       ├── Payment/                     # Cash & VNPay gateways
│   │       ├── Shipping/                    # Fee calculators, Surcharge pipeline, Routing cache, NearestShipperStrategy
│   │       ├── StateMachine/                # OrderStateMachine
│   │       └── Voucher/                     # Discount strategies
│   ├── appsettings.Example.json             # Mẫu cấu hình đầy đủ (không chứa secret thật)
│   ├── Dockerfile & .dockerignore           # Multi-stage Docker build (hỗ trợ $PORT động của Render)
│   └── Program.cs                           # DI, CORS, ForwardedHeaders, Auto-Migrate, SignalR
│
├── frontend/                                # React 18 + TypeScript + Vite
│   ├── src/
│   │   ├── components/
│   │   │   ├── account/                     # Profile, Orders, Addresses, Reviews, Wallet, Security tabs
│   │   │   ├── modals/                      # OrderChatModal, OrderLiveTrackingModal, ShipperOfferModal, OutOfStockProposalModal...
│   │   │   ├── notifications/               # NotificationBell & NotificationRealtime (SignalR + global chat host)
│   │   │   └── restaurant/                  # RevenueProfitChart, PeakHoursChart
│   │   ├── contexts/                        # AuthContext
│   │   ├── pages/                           # Public, Auth, Admin, Restaurant, Shipper pages
│   │   ├── routes/                          # AppRoutes, ProtectedRoute, RestaurantApprovalRoute
│   │   ├── services/                        # Axios clients (api, auth, order, chat, tracking, shipper, staff, wallet, voucher...)
│   │   ├── types/                           # TypeScript definitions
│   │   └── utils/                           # image, jwt, toast, mappers
│   ├── .env.example & .env.production
│   ├── vercel.json                          # SPA rewrite fallback cho Vercel
│   └── vite.config.ts
│
├── FoodDelivery.Tests/                      # 12 test suites (59 xUnit tests)
└── README.md
```

---

## 💻 Yêu cầu môi trường

- **.NET SDK**: `8.0` trở lên
- **Node.js**: `18.x` hoặc `20.x`
- **PostgreSQL**: `14+`

---

## 🚀 Cài đặt & Chạy Local

### 1. Clone dự án
```bash
git clone https://github.com/chung7032004/FoodDelivery.git
cd FoodDelivery
```

### 2. Cấu hình & Chạy Backend
1. Tạo `backend/appsettings.json` dựa trên mẫu [backend/appsettings.Example.json](backend/appsettings.Example.json) và điền chuỗi kết nối PostgreSQL, `TokenSecretKey` (≥ 32 ký tự), `Smtp` (cho local) hoặc `Email:AppsScriptUrl`, `Vnpay`, `Ors`.
2. Khởi chạy backend (`Program.cs` tự động chạy `Database.MigrateAsync()` khi khởi động; hoặc chạy tay `dotnet ef database update`):
```bash
cd backend
dotnet run
```
- API chạy tại: `https://localhost:7147` (HTTP: `http://localhost:5147`)
- Swagger UI: `https://localhost:7147/swagger`

#### Khởi tạo tài khoản Admin lần đầu (tùy chọn)
Đặt đủ 4 biến môi trường sau trước khi chạy `dotnet run` (nếu bỏ trống hoặc không cấu hình, hệ thống sẽ tự bỏ qua bước seed):
```powershell
$env:InitialAdmin__Email = "admin@fooddelivery.local"
$env:InitialAdmin__Password = "AdminPassword@123"   # Tối thiểu 12 ký tự
$env:InitialAdmin__FullName = "System Admin"
$env:InitialAdmin__Phone = "0901234567"             # Đúng 10 số, bắt đầu bằng 0
dotnet run
```

### 3. Cấu hình & Chạy Frontend
1. Tạo `frontend/.env`:
```env
VITE_API_URL=https://localhost:7147/api
```
2. Cài đặt dependencies và khởi chạy:
```bash
cd frontend
npm install
npm run dev
```
- Ứng dụng chạy tại: `http://localhost:5173`

---

## ☁️ Triển khai Production (Render + Vercel + Neon)

Dự án đã được cấu hình sẵn cho mô hình **Backend Docker trên Render + PostgreSQL trên Neon + Frontend trên Vercel**:

### 1. Backend trên Render (Docker)
- **Root Directory**: `backend` (sử dụng `backend/Dockerfile` & `backend/.dockerignore`, tự đọc cổng động `$PORT` của Render và tự chạy EF Core Migrations khi boot).
- **Cấu hình bảo mật (khuyên dùng Secret File)**:
  - Trong **Render → Environment → Secret Files**, thêm file `appsettings.Production.json` dựa trên [backend/appsettings.Example.json](backend/appsettings.Example.json) (hoặc khai báo bằng biến môi trường với dấu `__`, ví dụ `ConnectionStrings__Default`, `TokenSecretKey`).
  - **Các cấu hình bắt buộc trên Production**:
    - `ConnectionStrings:Default`: chuỗi kết nối Neon PostgreSQL (`SSL Mode=Require`).
    - `TokenSecretKey`: chuỗi ngẫu nhiên ≥ 32 ký tự.
    - `Vnpay:ReturnUrl`: đổi sang `https://<domain-vercel-cua-ban>/payment/callback`.
    - `Cors:AllowedOrigins`: domain Vercel production (hệ thống tự hỗ trợ thêm preview URL `https://food-delivery-*.vercel.app`).
    - **Lưu trữ ảnh bền vững (tránh mất ảnh khi Render restart)**: điền 3 khóa `Cloudinary:CloudName`, `Cloudinary:ApiKey`, `Cloudinary:ApiSecret` (hoặc `Storage:UploadsRootPath` nếu dùng Render Persistent Disk).
    - **Gửi Email OTP trên Render Free (không bị chặn cổng SMTP 587/465)**: triển khai Google Apps Script Web App (`Execute as: Me`, `Who has access: Anyone`) rồi điền `Email:AppsScriptUrl` và `Email:AppsScriptSecret`.

### 2. Frontend trên Vercel
- **Root Directory**: `frontend`
- **Build Command**: `npm run build` · **Output Directory**: `dist`
- **SPA Routing**: đã cấu hình sẵn trong [frontend/vercel.json](frontend/vercel.json).
- **Environment Variable**:
  ```env
  VITE_API_URL=https://<your-backend>.onrender.com/api
  ```
  *(Lưu ý không để khoảng trắng thừa ở cuối URL; Axios mặc định đặt timeout 60s để xử lý Render Free cold start).*

---

## 🧪 Kiểm thử tự động (59 Unit Tests)

Chạy toàn bộ bộ kiểm thử bằng lệnh:
```bash
dotnet test FoodDelivery.Tests/FoodDelivery.Tests.csproj -c Release
```

Bao gồm **12 bộ test (59 test cases)**:
- `OrderChatServiceTests`: chat Khách↔Nhà hàng (`WaitingCustomerDecision`), Khách↔Shipper, cô lập quyền theo kênh, tự động khóa chat khi `Completed`/`Cancelled`, thông báo chat không spam trùng.
- `EmailAndPasswordResetTests`: Google Apps Script HTTPS relay, chặn lỗi im lặng khi chưa cấu hình mail, chuẩn hóa email/OTP, cooldown 60 giây và dọn OTP khi gửi mail lỗi.
- `OrderAutomationTests`: tự hủy đơn VNPay quá hạn & nhả voucher, chọn shipper gần nhất bằng GPS, lời mời 30s & chuyển tài xế kế tiếp.
- `OrderDispatchTests`: chống race condition khi nhiều shipper cùng nhận đơn, kiểm soát chuyển trạng thái giao nhận.
- `OrderCancellationTests` & `OrderPaymentTests`: hủy đơn, hoàn tiền VNPay vào ví và chống hoàn trùng.
- `WalletServiceTests`, `VoucherServiceTests`, `ReviewServiceTests`, `RestaurantAnalyticsTests`, `RestaurantServiceTests`, `RestaurantRepositoryTests`.

---

## 📖 API & SignalR Hub Reference

- **Swagger UI**: `/swagger`
- **SignalR Hub Endpoint**: `/notificationHub?access_token={JWT_TOKEN}`
  - **Hub Methods**:
    - `JoinOrderTracking(orderId)` / `LeaveOrderTracking(orderId)` — theo dõi GPS trực tiếp theo nhóm `order:{orderId}`
    - `JoinOrderChat(orderId, channel)` / `LeaveOrderChat(orderId, channel)` — tham gia phòng chat riêng theo nhóm `order:{orderId}:chat:{channel}` (`1`: Khách↔Nhà hàng, `2`: Khách↔Shipper)
  - **Server → Client Events**:
    - `ReceiveNotification` — thông báo chung theo người dùng (`user:{userId}`)
    - `OrderOfferReceived` / `OrderOfferExpired` — lời mời nhận đơn 30 giây cho shipper
    - `ShipperLocationUpdated` — cập nhật tọa độ GPS tài xế realtime
    - `ReceiveOrderChatMessage` — tin nhắn mới trong phòng chat đơn hàng
    - `OrderChatStateChanged` — đồng bộ trạng thái khóa/mở phòng chat khi đơn hoàn tất, hủy hoặc thay đổi tài xế
    - `OrderChatIncomingAlert` — cảnh báo realtime khi có tin nhắn mới ở phòng chat chưa mở
