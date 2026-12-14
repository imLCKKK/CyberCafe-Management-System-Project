# SCRUM-38 — Bàn giao đối soát và hoàn tiền ZaloPay

Nhánh `SCRUM-38-Finalize-ZaloPay-Reconciliation-Handoff` cập nhật
[PR #57 vào dev](https://github.com/imLCKKK/CyberCafe-Management-System-Project/pull/57).
Luồng đối soát ban đầu đã vào dev qua PR #46. PR #57 bổ sung xử lý hoàn tiền,
tích hợp với luồng hủy và duyệt hoàn của dev, rồi phục hồi worker sau restart.

## Phạm vi bản sửa

- API hủy, xem và duyệt hoàn dùng DTO và route của dev. Worker xử lý khoản hoàn toàn
  đơn tạo theo khóa `OrderRefund:{orderId}:All`, kể cả dữ liệu cũ thiếu `OrderDetailId`
  và snapshot khi xác minh được toàn bộ nguồn.
- Attempt còn `Created` có thể tiếp tục sau restart. Attempt đã `Submitted` được
  QueryRefund theo mã đã lưu. Worker chỉ gửi một lần cho mỗi attempt và chỉ xác
  nhận hoàn thành công sau kết quả QueryRefund cuối. Worker đọc lại claim dưới
  khóa SQL theo khoản hoàn trước HTTP. Cùng khóa bảo vệ đường đóng thủ công.
- Khi QueryRefund trả `NotFound`, khoản hoàn giữ hạn mức. Nhân viên cần quyền
  `order.view` và `payment.refund` cùng xác nhận khoản cũ đã đóng từ ZaloPay để ghi
  kết quả đối soát qua API. Quyết định được ghi audit. Sau đó luồng hiện có có thể
  tạo một khoản thay thế chờ duyệt. Khi QueryRefund trả `-32`, API từ chối
  thay thế khoản hoàn từng phần với `409 RefundReplacementNotAllowed`.
- Migration `20261211190000_AddRefundSourceSnapshot` thêm cột nullable để lưu nguồn
  hoàn. Bản sửa phục hồi không thêm migration. Cập nhật database bằng EF migrations
  trên DB thử trước khi ghép. Script SQL tổng hợp cũ còn thiếu migration nền.

## Chạy lại trước khi duyệt

Chạy từ thư mục gốc của nhánh. Cần .NET 10 SDK, Node.js 22+ và SQL Server thử.
Đổi `SQLEXPRESS` theo instance nếu cần. Bộ SQL tạo và dọn database riêng
`CyberManagement_AuthChecks_<guid>`.

```powershell
dotnet build Backend/CyberManagement.slnx --artifacts-path ../a38-review
npm.cmd --prefix frontend ci --include=dev
npm.cmd --prefix frontend run build
npm.cmd --prefix frontend run test:zalopay-payments

$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=127.0.0.1\SQLEXPRESS;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=10'
$checks = '../a38-review/bin/CyberManagement.API.Checks/debug/CyberManagement.API.Checks.dll'
dotnet $checks --order-zalopay-only
dotnet $checks --order-cancellations-only
dotnet $checks --settlement-only
dotnet $checks --zalopay-gateway-checks
dotnet $checks
```

Build .NET và frontend đã thành công. Đã chạy pass 98 ca checkout ZaloPay,
84 ca hủy/hoàn, 391 ca settlement, 77 fixture cấu hình/chữ ký, 128 fixture
giao thức, 1.647 ca API/SQL tổng và 12 test frontend ZaloPay. Các bộ có ca trùng.
Build còn cảnh báo `NU1903` của `Microsoft.Bcl.Cryptography` 10.0.2 và
`CS8604` ở test hủy đơn.

## Nghiệm thu và ghép vào main

1. Review diff PR #57 trên `dev`, chạy các kiểm tra phía trên và thử migration trên
   SQL riêng. `main` hiện còn thiếu nhiều thay đổi từ `dev`; ghép trực tiếp nhánh
   SCRUM-38 vào `main` sẽ kéo theo các thay đổi đó.
2. Sau khi duyệt PR #57, ghép vào `dev` trước. Khi nhánh tích hợp được duyệt để
   phát hành, dùng PR `dev → main`. Khi chạy bản mới trên môi trường dùng chung,
   dừng các worker hoàn của bản cũ trước khi cho dùng API đóng và thay thế khoản
   hoàn. Các worker cũ chưa dùng khóa phiên mới.
3. Đã xác minh bốn lượt TopUp thật, 50.000đ, 100.000đ, 10.000đ và 20.000đ. Mỗi lượt
   có đúng một ledger, số dư cuối là 180.000đ. Còn thiếu Order thanh toán thành công, Refund được
   QueryRefund xác nhận, callback thật và số đo SignalR hai máy LAN. Đối chiếu
   khoản thu/hoàn và hóa đơn trước khi Trưởng nhóm duyệt Done.

[Chi tiết API đối soát và kịch bản Sandbox](Backend/docs/008-scrum-38-refund-implementation.md) ·
[Cấu hình Sandbox](Backend/docs/005-zalopay-sandbox-contract.md) ·
[Script đọc snapshot đã lọc](scripts/read-zalopay-sandbox-evidence.ps1)
