# Đề tài 10 - Hệ Thống Đấu Giá Trực Tuyến (Online Auction System)

> **Công nghệ sử dụng:** C# (.NET 10 / .NET 9), ASP.NET Core Web API, gRPC, RabbitMQ (Fanout Pub/Sub), SignalR (Real-time WebSockets), Entity Framework Core (SQLite), Scalar OpenAPI, HTML5/TailwindCSS Dashboard.

---

## 1. Mô tả đề tài & Kiến trúc hệ thống

Hệ thống đấu giá trực tuyến cho phép nhiều người dùng theo dõi một phiên đấu giá trong thời gian thực và gửi mức giá mới. 
- **Auction API** tiếp nhận yêu cầu từ client.
- **Bid Validation Service** hoạt động độc lập qua **gRPC** để kiểm tra tính hợp lệ của từng lượt trả giá.
- Các thay đổi hợp lệ được phát qua **RabbitMQ (Fanout Exchange)** đến **Auction Hub** (đẩy realtime cho client qua **SignalR**) và **Audit Worker** (ghi nhận lịch sử và kết quả đấu giá vào Database).

### Sơ đồ kiến trúc (Architecture Diagram)

```
        Bidder Clients (Web / Mobile / REST)
          |                           ^
     (1) REST API                 (6) SignalR
          v                           |
    +-------------+             +------------+
    | Auction API |             | Auction Hub|
    +-------------+             +------------+
          |                           ^
     (2) gRPC                         |
          v                    (5) RabbitMQ
+----------------------+        Fanout Exchange
| BidValidation Service|       ("auction.events")
+----------------------+              |
          |                           v
     (3) Validated?             +--------------+
          v                     | Audit Worker |
    (4) Save to DB              +--------------+
          &                           |
     Publish Event                    v
                                (7) Database (SQLite)
```

---

## 2. Cấu trúc Solution & Các Microservices

Solution gồm 5 project phân tách rõ ràng theo kiến trúc Microservices / SOA:

| Project | Loại dịch vụ | Nhiệm vụ chính | Cổng (Port) |
| :--- | :--- | :--- | :--- |
| **`Auction.Api`** | REST Web API & Host UI | Tiếp nhận các request từ client (`/auctions`), gọi gRPC để kiểm tra giá, lưu DB, phát sự kiện RabbitMQ, chạy worker tự động chốt phiên khi hết giờ. | `http://localhost:5000` |
| **`Auction.BidValidation.Grpc`** | gRPC Service | Dịch vụ kiểm tra lượt trả giá độc lập: kiểm tra phiên mở/đóng, khoảng thời gian hiệu lực, bước giá tối thiểu, chặn tự trả giá đè lên chính mình. | `http://localhost:50051` (HTTP/2) |
| **`Auction.Hub`** | SignalR WebSocket Service | Nhận sự kiện `BidAcceptedEvent` và `AuctionEndedEvent` từ RabbitMQ (`auction.hub.queue`) và phát realtime đến các nhóm client theo dõi phiên. | `http://localhost:5002` |
| **`Auction.AuditWorker`** | Background Worker Service | Tiêu thụ sự kiện từ RabbitMQ (`auction.audit.queue`), ghi nhật ký kiểm toán và kết quả kết thúc phiên vào SQLite Database (`AuditLogs`). | Background Console |
| **`Auction.Shared`** | Shared Class Library | Chứa Entities, DTOs, DbContext (EF Core SQLite), Proto contract (`bid_validation.proto`), RabbitMQ connection & Resilient EventBus. | Class Library |

---

## 3. Các chức năng chính đã hoàn thành

1. **Tạo và tra cứu phiên đấu giá:**
   - Tạo phiên với tên sản phẩm, mô tả, giá khởi điểm, bước giá, thời gian kết thúc.
   - Tra cứu danh sách và lọc theo trạng thái (`Active`, `Upcoming`, `Ended`).
   - Tra cứu chi tiết từng phiên đấu giá.
2. **Tham gia theo dõi phiên đấu giá đang mở:**
   - Client kết nối SignalR Hub tại `/hubs/auction` và gọi method `JoinAuction(auctionId)`.
3. **Gửi mức giá mới qua REST API:**
   - Endpoint `POST /auctions/{id}/bids` tiếp nhận lượt trả giá.
4. **Auction API gọi Bid Validation Service qua gRPC:**
   - Sử dụng Protobuf contract `bid_validation.proto` để kiểm tra độc lập:
     - Phiên có đang mở không?
     - Thời gian hiện tại có nằm trong khoảng `[StartTime, EndTime]` không?
     - Mức giá trả có lớn hơn hoặc bằng `CurrentPrice + StepPrice` không?
     - Người trả giá có hợp lệ không (chặn tự đấu giá đè lên chính mình)?
5. **Lưu mức giá hợp lệ và phát sự kiện `BidAccepted` qua RabbitMQ:**
   - Sau khi gRPC xác nhận hợp lệ, cập nhật `CurrentPrice` và `HighestBidder` trong Database.
   - Phát sự kiện `BidAcceptedEvent` vào Fanout Exchange `auction.events`.
6. **Auction Hub nhận sự kiện và gửi mức giá mới đến client bằng SignalR:**
   - Consumer lắng nghe queue `auction.hub.queue`, broadcast `ReceiveNewBid` tới Group phòng đấu giá và `ReceiveBidUpdate` tới trang chủ.
7. **Audit Worker lưu lịch sử lượt trả giá và sự kiện kết thúc phiên:**
   - Consumer lắng nghe queue `auction.audit.queue`, ghi lại toàn bộ nhật ký thay đổi giá và sự kiện kết thúc phiên vào bảng `AuditLogs`.
8. **Kết thúc phiên đấu giá và xác định người thắng:**
   - Tự động kết thúc khi hết giờ (Background Worker) hoặc thủ công qua `POST /auctions/{id}/end`.
   - Xác định người trả giá cao nhất là người chiến thắng, cập nhật `WinnerName` và `WinningBid`.
   - Phát sự kiện `AuctionEndedEvent` qua RabbitMQ.

---

## 4. Hướng dẫn khởi chạy hệ thống

### Bước 1: Khởi chạy RabbitMQ (Khuyến nghị dùng Docker)

Chạy lệnh Docker Compose để bật RabbitMQ cùng giao diện quản lý:
```powershell
docker compose up -d
```
*Giao diện quản trị RabbitMQ Management: [http://localhost:15672](http://localhost:15672) (User: `guest` / Pass: `guest`).*

> **Lưu ý Resilient Fallback:** Nếu máy chưa cài Docker/RabbitMQ, hệ thống vẫn tích hợp sẵn cơ chế **Resilient Local Bus Fallback**, tự động chuyển sang event dispatcher nội bộ để bạn có thể kiểm thử toàn bộ 100% chức năng mà không bị lỗi crash!

---

### Bước 2: Khởi chạy toàn bộ hệ thống bằng 1 click

Chạy script PowerShell tự động mở 4 cửa sổ tương ứng 4 microservices:
```powershell
.\run-all.ps1
```

Hoặc bạn có thể tự khởi chạy từng service ở 4 terminal riêng:
```powershell
# Terminal 1: gRPC Service
cd src\Auction.BidValidation.Grpc
dotnet run

# Terminal 2: SignalR Hub
cd src\Auction.Hub
dotnet run

# Terminal 3: Audit Worker
cd src\Auction.AuditWorker
dotnet run

# Terminal 4: Auction API & Web UI
cd src\Auction.Api
dotnet run
```

---

### Bước 3: Truy cập và trải nghiệm

- **Giao diện Web Đấu Giá Trực Tuyến:** [http://localhost:5000](http://localhost:5000)
  - Xem danh sách phiên đấu giá theo thời gian thực.
  - Tạo phiên đấu giá mới.
  - Tham gia phòng đấu giá, đặt giá trực tiếp và quan sát giá nhảy tức thì qua SignalR.
  - Nút **"Test Lỗi gRPC"** để kiểm chứng phản hồi từ gRPC khi đặt giá không hợp lệ.
  - Xem nhật ký do **Audit Worker** ghi nhận.
- **Tài liệu API (Scalar OpenAPI Docs):** [http://localhost:5000/scalar/v1](http://localhost:5000/scalar/v1)

---

## 5. Kiểm thử tự động (Automated End-to-End Tests)

Hệ thống đi kèm file script kiểm thử tự động toàn diện:
```powershell
powershell -ExecutionPolicy Bypass -File .\test-system.ps1
```

**Kịch bản kiểm thử tự động bao gồm 10 bước:**
1. `GET /auctions`: Kiểm tra danh sách phiên đấu giá.
2. `POST /auctions`: Tạo phiên đấu giá sản phẩm "Honda SH 150i ABS 2024".
3. `GET /auctions/{id}`: Tra cứu chi tiết phiên vừa tạo.
4. `POST /auctions/{id}/bids` (Giá thấp): Kiểm tra **gRPC phát hiện vi phạm** và trả về mã `BID_AMOUNT_TOO_LOW`.
5. `POST /auctions/{id}/bids` (Giá hợp lệ): Kiểm tra gRPC phê duyệt, cập nhật giá mới và phát RabbitMQ.
6. `POST /auctions/{id}/bids` (Tự trả giá đè): Kiểm tra **gRPC chặn người đang giữ giá cao nhất tự đặt đè**.
7. `POST /auctions/{id}/bids` (Người thứ 2 trả giá cao hơn): Chấp nhận lượt trả giá hợp lệ tiếp theo.
8. `GET /auctions/{id}/bids`: Kiểm tra danh sách lịch sử tất cả các lượt trả giá đã lưu vào DB.
9. `POST /auctions/{id}/end`: Chốt phiên đấu giá, kiểm tra xác định người chiến thắng chính xác.
10. `GET /auctions/{id}/audit`: Kiểm tra các bản ghi kiểm toán do Audit Worker ghi vào DB.

---

## 6. Danh sách API Endpoints tối thiểu

| Phương thức | Endpoint | Mô tả |
| :--- | :--- | :--- |
| `POST` | `/auctions` | Tạo phiên đấu giá mới |
| `GET` | `/auctions` | Lấy danh sách các phiên đấu giá (hỗ trợ filter `?status=Active`) |
| `GET` | `/auctions/{id}` | Lấy chi tiết phiên đấu giá (giá hiện tại, người giữ giá, thời gian còn lại) |
| `POST` | `/auctions/{id}/bids` | Gửi mức giá mới (gọi gRPC kiểm tra -> lưu DB -> phát RabbitMQ) |
| `GET` | `/auctions/{id}/bids` | Lấy lịch sử các lượt trả giá của phiên |
| `POST` | `/auctions/{id}/end` | Kết thúc phiên đấu giá ngay lập tức và xác định người chiến thắng |
| `GET` | `/auctions/{id}/audit` | Tra cứu lịch sử kiểm toán của một phiên đấu giá |
| `GET` | `/audit-logs` | Lấy danh sách kiểm toán toàn hệ thống (hỗ trợ lọc `?auctionId=...` và `?limit=...`) |

---

## 7. Định nghĩa gRPC Proto (`bid_validation.proto`)

```protobuf
syntax = "proto3";

option csharp_namespace = "Auction.BidValidation.Grpc";

package auction.bidvalidation;

service BidValidationService {
  rpc ValidateBid (ValidateBidRequest) returns (ValidateBidResponse);
}

message ValidateBidRequest {
  string auction_id = 1;
  string bidder_name = 2;
  double bid_amount = 3;
  double current_price = 4;
  double starting_price = 5;
  double step_price = 6;
  int64 start_time_unix = 7;
  int64 end_time_unix = 8;
  string current_highest_bidder = 9;
  string status = 10;
}

message ValidateBidResponse {
  bool is_valid = 1;
  string message = 2;
  string error_code = 3;
  double minimum_required_bid = 4;
}
```
