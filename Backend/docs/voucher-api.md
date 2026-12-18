# Voucher API — SCRUM-32

Rule chung: [contract kho/chứng từ/voucher](../../docs/contracts/inventory-invoice-voucher.md#4-quy-tắc-voucher).
Dùng Promotions, PromotionUsages và snapshot Order/OrderDetail hiện có; migration
`AddPromotionConcurrencyVersion` bổ sung rowversion trên Promotions để tránh ghi đè
thay đổi voucher của nhân viên khác.

## UI quản trị — SCRUM-19 / S2-D-3

Menu **Voucher**, route `/admin/promotions`, dùng API bên dưới; không lưu voucher
vào localStorage và không fallback dữ liệu demo. Quyền `promotion.view` cho phép
xem/tìm/lọc; `promotion.manage` cho phép tạo/sửa/bật–tắt khi có quyền xem.
Không xóa cứng; server vẫn là nơi kiểm tra mã trùng, mã đã có lịch sử và rule.

Ngày trên form/list là giờ Việt Nam UTC+07:00, gửi UTC về server; kết thúc là
mốc loại trừ. Trần giảm/hạn mức để trống gửi `null`, không gửi `0`.
UI chỉ nhận tiền nguyên đồng trong giới hạn số nguyên an toàn JavaScript
(`9,007,199,254,740,991`), không tự làm tròn số vượt giới hạn.

Sau khi service quản trị commit, controller phát `PromotionChanged` bằng
envelope [realtime chung](003-realtime-contract.md) tới **permission:promotion.view**.
Không gửi rule, tên khách hoặc dữ liệu lượt dùng trong event. Khách và nhân viên
không có quyền xem không nhận event này. Request thất bại không phát event.
UI refetch khi nhận event và khi kết nối/reconnect; bộ lọc và nội dung form đang
nhập được giữ. Thông báo best effort dùng publisher chung; chưa có outbox.
GET/list và các phản hồi ghi trả `version` Base64. PUT sửa voucher và bật/tắt
phải gửi `expectedVersion` đang hiển thị; version cũ trả 409 và không ghi đè
thay đổi của yêu cầu mới hơn. Sau 409, người dùng tải lại dữ liệu mới nhất trước
khi chỉnh sửa và gửi lại.

## Endpoint và quyền

| Method | Route | Quyền | Thành công |
| --- | --- | --- | --- |
| GET | /api/admin/vouchers | promotion.view | 200 danh sách |
| GET | /api/admin/vouchers/{id} | promotion.view | 200 chi tiết |
| POST | /api/admin/vouchers | promotion.manage | 201, Location tới chi tiết |
| PUT | /api/admin/vouchers/{id} | promotion.manage | 200 |
| PUT | /api/admin/vouchers/{id}/status | promotion.manage | 200 |
| POST | /api/client/vouchers/preview | Customer, ID từ JWT | 200 tính thử |

Admin/Manager quản lý; Cashier chỉ đọc theo catalog hiện tại. Waiter/Technician không có quyền voucher.
Role tùy chỉnh quyết định theo permission. Controller kiểm tra thêm `Employee.IsActive` và quyền hiện tại trực tiếp trong SQL trên từng request, nên nhân viên bị khóa hoặc bị thu quyền nhận `403` ngay và không phát sự kiện `PromotionChanged`. Không có DELETE; tắt voucher để giữ lịch sử.
400: dữ liệu sai; 401: chưa đăng nhập; 403: thiếu quyền; 404: không có voucher/món; 409: mã trùng hoặc không đủ điều kiện.

Body tạo (POST; null là không đặt giới hạn tương ứng):

```json
{
  "code": "SALE10", "name": "Giảm 10% tiền món",
  "discountType": "Percent", "discountValue": 10,
  "minOrderAmount": 0, "maxDiscountAmount": null,
  "startDate": "2026-11-01T00:00:00+07:00",
  "endDate": "2026-12-01T00:00:00+07:00",
  "totalUsageLimit": null, "perCustomerUsageLimit": null,
  "isActive": true
}
```

PUT sửa gửi đủ trường như POST và thêm `expectedVersion` từ response GET/gần nhất.
Body bật/tắt: `{ "isActive": false, "expectedVersion": "AAAAAAAAB9E=" }`.
Preview (thay productId bằng món thật):

```json
{ "code": "SALE10", "items": [{ "productId": 1, "quantity": 2 }] }
```

Preview đọc giá/trạng thái món và danh mục từ SQL, không nhận giá/tổng tiền/CustomerId từ body.
Preview không giữ lượt; hết lượt sau preview thì đặt đơn vẫn có thể bị từ chối.
Nếu `items` của preview chứa trùng `productId`, server cộng dồn các dòng để tính `subtotal` (riêng checkout đơn của Khang vẫn theo rule không trùng `productId`).
Hiệu lực `StartDate <= now < EndDate` (dùng `TimeProvider`, mốc `+07:00` quy đổi chính xác sang UTC). Percent tối đa hai chữ số thập phân; Fixed và tiền VND nguyên đồng. Làm tròn nguyên đồng dùng `MidpointRounding.AwayFromZero` (`.49` xuống, `.50` lên). `MaxDiscountAmount` (nếu có) áp cho cả `Percent` và `Fixed`. `PerCustomerUsageLimit > TotalUsageLimit` được giữ hợp lệ khi tạo/sửa; hạn mức hiệu lực khi áp vẫn bị chặn bởi giới hạn nhỏ hơn.
Phân bổ giảm theo tỷ lệ; đồng dư ưu tiên phần lẻ lớn, hòa theo `LineNumber` tăng dần rồi `OrderDetailId` tăng dần.

## Điểm gọi cho đặt/hủy đơn

Inject IVoucherService và dùng cùng scoped DbContext/transaction với đơn, ví và kho.
Thứ tự khóa: Customer → nguồn phiên/đơn → Product tăng dần → Promotion → nguồn tiền/chứng từ theo contract chung.
Caller giữ các khóa nguồn trước khi gọi rule; không mở transaction voucher độc lập để ghi lượt cho đơn.

1. Khóa và kiểm tra khách/nguồn, đọc giá server; tạo đơn (`Pending` hoặc `AwaitingPayment` cho ZaloPay) và dòng món.
2. SaveChanges trong transaction chung để có ID và lưu hết thay đổi nguồn.
3. Gọi `ValidateAndUseAsync(orderId, code, customerId, cancellationToken)`.
4. Service khóa lại đơn/dòng món và voucher, kiểm tra quota, lưu snapshot/giảm phân bổ/tổng sau giảm và một usage.
5. Hoàn tất các thay đổi nghiệp vụ còn lại theo thứ tự khóa đã chốt; lỗi thì caller rollback toàn bộ.
6. Chỉ caller commit; service không commit transaction của đơn.

Không thay đổi entity nguồn trước khi gọi lại rule mà chưa SaveChanges.
Repository đọc dữ liệu mới dưới khóa, từ chối thay đổi chưa lưu trước khóa để tránh dùng dữ liệu cũ/ghi đè ngầm.
Retry cùng OrderId/mã trả snapshot đã lưu, không tính lại rule hoặc thêm usage; đơn đã hoàn lượt, `Cancelled` hoặc `Expired` bị từ chối áp lại.
Đơn đã ở trạng thái `Confirmed` không được áp thêm voucher mới.
Có usage (kể cả đã hoàn) thì mã voucher bất biến; sửa tên/rule không sửa đơn cũ.

Khi hủy hoặc hết hạn toàn đơn, caller khóa nguồn, xác minh chính sách hủy/tiền/tồn,
hủy toàn bộ dòng và lưu Status=Cancelled hoặc Expired trong transaction chung,
rồi gọi `ReleaseForCancelledOrderAsync(orderId, cancellationToken)`.
Lần đầu true, gọi lại false. Hoàn lượt cập nhật SQL trực tiếp trong transaction, không cần SaveChanges riêng cho ReleasedAt.
AwaitingPayment chưa hết hạn không được hoàn lượt. Checkout/worker xác minh điều kiện hết hạn và hủy toàn bộ dòng;
service voucher chỉ kiểm tra trạng thái nguồn đã lưu, không tự quyết định hết hạn hoặc hủy dòng.
Hủy một phần không gọi hoàn lượt; snapshot và giảm phân bổ giữ nguyên. Retry Expired không đổi ReleasedAt lần đầu;
đơn khác có thể dùng lượt đã trả, còn đơn Expired đã hoàn lượt không được áp lại voucher.
Thu muộn không khôi phục đơn hoặc lượt đã hoàn; phần thu/hoàn tiền tiếp tục theo contract checkout.
Rule voucher không thu/hoàn tiền, trừ/trả tồn hoặc đổi trạng thái đơn thay caller.
Task checkout nối đường đặt/hủy đơn thực tế; bộ kiểm tra này xác minh điểm gọi qua service.

## Kiểm tra tự động

Chạy từ gốc repository sau khi bật MSSQLLocalDB:

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION='Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --voucher-only
```

Chỉ dùng database GUID do fixture tạo, migrate mới và tự dọn; không sửa database ứng dụng.
Kiểm tra quyền HTTP và kiểm tra quyền live từ SQL (khóa tài khoản/thu quyền role chặn 403 ngay và không phát event), validation, giá server, trần/làm tròn/phân bổ, hạn mức toàn hệ thống/từng khách,
retry, snapshot sau sửa rule, áp/giữ lượt trực tiếp trên đơn `AwaitingPayment`, hoàn lượt một lần khi `Cancelled`/`Expired`, trả lại hạn mức,
rollback cả trạng thái hết hạn và lượt dùng, cùng bộ test biên & đồng thời cho Đại/Khang:
- Ranh giới thời gian chính xác từng tick (`StartDate - 1 tick`, `StartDate`, `EndDate - 1 tick`, `EndDate`) và quy đổi `+07:00` ↔ `UTC`.
- Làm tròn `.49` xuống / `.50` lên (`AwayFromZero`), `12.5%`, `33.33%`, `MinOrderAmount - 1` vs `==`, `Fixed` có `MaxDiscountAmount`, đơn `0đ` (`100%`), preview trùng `productId`, tie-break phân bổ theo `LineNumber` trước `OrderDetailId`.
- Đồng thời: hai khách tranh `TotalUsageLimit = 1`, cùng một khách tranh `PerCustomerUsageLimit = 1`, tắt voucher song song với `ValidateAndUseAsync`, hoàn lượt song song với đơn mới tranh lượt vừa nhả.
Các checks cũng kiểm tra create/update/status phát event sau commit cho Admin
và Cashier chỉ đọc; Waiter/khách không nhận event, request lỗi không phát event.

Kiểm tra trình duyệt UI → Vite → Kestrel/SignalR → SQL thật, vẫn dùng DB GUID
fixture và tự dọn, từ gốc repository sau khi đặt `AUTH_CHECKS_SQL_CONNECTION`:

```powershell
npm.cmd --prefix frontend run test:vouchers
npm.cmd --prefix frontend run test:vouchers:sql
```

Suite live cần Chrome/Edge (hoặc `CHROME_PATH`), không dùng DB nghiệp vụ.
Bao phủ tạo %; sửa cố định; null hạn mức; lưu sau reload; bật/tắt; thay đổi từ
HTTP client khác hiện trên UI qua event; lỗi trùng mã giữ form; lỗi mạng/thử lại;
layout mobile; Cashier chỉ đọc và API ghi 403; Waiter bị chặn; anonymous 401.
Đây là kiểm tra local, không thay nghiệm thu hai máy vật lý LAN.
