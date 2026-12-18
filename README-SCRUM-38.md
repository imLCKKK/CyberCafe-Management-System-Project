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
  tạo một khoản thay thế chờ duyệt. Khi QueryRefund trả `-32`, API hiển thị
  `canReplace=false`, trả `409 RefundReplacementNotAllowed` và worker giữ nghĩa vụ
  đối soát cho các lượt hoàn từng phần chưa gửi của cùng khoản thu.
- Migration `20261211190000_AddRefundSourceSnapshot` thêm cột nullable để lưu nguồn
  hoàn. Bản sửa phục hồi không thêm migration. Cập nhật database bằng EF migrations
  trên DB thử trước khi ghép. Script SQL tổng hợp cũ còn thiếu migration nền.

## Kiểm tra trên máy người review

Xem phần Files changed của PR #57 trên GitHub. Để chạy, checkout đúng nhánh
SCRUM-38 thay vì dùng bản tải từ `main` hoặc `dev`:

```powershell
git clone --branch SCRUM-38-Finalize-ZaloPay-Reconciliation-Handoff --single-branch https://github.com/imLCKKK/CyberCafe-Management-System-Project.git
cd CyberCafe-Management-System-Project
git rev-parse --short HEAD
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-scrum38.ps1
```

Lệnh review cần .NET 10 SDK, Node.js 22+ và truy cập NuGet/npm. Lệnh này build hai
phần, chạy fixture ZaloPay, test frontend và API InMemory. Dòng `SQL suites skipped`
chỉ ra phần chưa chạy. Không cần account ZaloPay hay User Secrets để chạy fixture.

Để kiểm thử transaction, migration và chống gửi hoàn lặp, chạy lại với kết nối SQL
thử của máy review. Ví dụ sau dùng SQL Express và tài khoản Windows hiện tại:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-scrum38.ps1 -SqlConnection 'Server=127.0.0.1\SQLEXPRESS;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=10'
```

Đổi instance và thông tin xác thực theo máy. Tài khoản SQL cần quyền tạo, áp migration
và dọn các database thử `CyberManagement_AuthChecks_<guid>`. Có thể truyền
`-ArtifactsPath` để chọn đường dẫn build ngắn trên Windows.

### Demo Sandbox chính thức

File trong `.tools`, database demo, User Secrets và tiến trình đang chạy trên máy
người làm là dữ liệu cục bộ. Máy review cần cấu hình merchant Sandbox và chạy
`scripts/start-zalopay-integration.ps1` bằng artifact cùng checkout. Dùng app ZaloPay
Sandbox để quét QR mới. Luồng hoàn tiền duyệt qua API `/api/admin/orders/{id}/refunds`
trong kịch bản chi tiết. Nút **Duyệt hủy** trên web hoàn tất yêu cầu hủy món và tạo
nghĩa vụ hoàn. QueryRefund của worker mới xác nhận kết quả hoàn.

Build .NET và frontend đã thành công trên checkout sạch. Đã chạy pass 100 ca checkout ZaloPay,
84 ca hủy/hoàn, 391 ca settlement, 77 fixture cấu hình/chữ ký, 128 fixture
giao thức, 1.647 ca API/SQL tổng và 12 test frontend ZaloPay. Các bộ có ca trùng.
Build còn cảnh báo `NU1903` của `Microsoft.Bcl.Cryptography` 10.0.2 và
`CS8604` ở test hủy đơn. Cảnh báo NuGet có trong nền `dev`; phần nâng phiên bản .NET
và gói dùng chung cần được nhóm xử lý trước khi phát hành.
[Thông báo bảo mật của Microsoft](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)

## Nghiệm thu và ghép vào main

1. Review diff PR #57 trên `dev`, chạy các kiểm tra phía trên và thử migration trên
   SQL riêng. `main` hiện còn thiếu nhiều thay đổi từ `dev`; ghép trực tiếp nhánh
   SCRUM-38 vào `main` sẽ kéo theo các thay đổi đó.
2. Sau khi duyệt PR #57, ghép vào `dev` trước. Khi nhánh tích hợp được duyệt để
   phát hành, dùng PR `dev → main`. Khi chạy bản mới trên môi trường dùng chung,
   dừng các worker hoàn của bản cũ trước khi cho dùng API đóng và thay thế khoản
   hoàn. Các worker cũ chưa dùng khóa phiên mới.
3. Đã xác minh bốn lượt TopUp thật, 50.000đ, 100.000đ, 10.000đ và 20.000đ. Mỗi lượt
   có đúng một ledger, số dư cuối là 180.000đ. Ngày 14/12, Sandbox xác nhận Order #6
   thu 30.000đ, ghi đúng một Payment và hóa đơn #5 ghi đủ 30.000đ. Sync hai lần giữ
   nguyên khoản thu. Demo chạy với assembly mang mã `080775b`, còn kết quả build và
   SQL ở trên thuộc bản review mới hơn.
4. Hủy Order #6 trả tồn một lần và tạo một khoản hoàn 30.000đ. Khoản hoàn đã duyệt
   vẫn `Pending` vì QueryRefund trả `-101`. Còn thiếu Refund thành công, callback
   thật và số đo SignalR hai máy LAN. Trưởng nhóm duyệt Done sau khi có bằng chứng.

[Chi tiết API đối soát và kịch bản Sandbox](Backend/docs/008-scrum-38-refund-implementation.md) ·
[Cấu hình Sandbox](Backend/docs/005-zalopay-sandbox-contract.md) ·
[Script đọc snapshot đã lọc](scripts/read-zalopay-sandbox-evidence.ps1)
