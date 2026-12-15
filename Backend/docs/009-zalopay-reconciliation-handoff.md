# SCRUM-38 — Hồi quy và bàn giao đối soát ZaloPay

Phạm vi gồm TopUp, checkout ZaloPay và tiền đến sau khi đơn đóng. Nền kiểm tra là
`dev` tại `44620bc`, với adapter và settlement của S2-M-3. Điểm gọi ví/ledger thuộc
[hợp đồng ví](003-customer-wallet-contract.md). Nhánh riêng SCRUM-37 đang chờ duyệt,
nên lượt này sử dụng ledger dùng chung đã tích hợp vào dev.

## Hợp đồng dùng chung với checkout và hủy đơn

- API lưu intent với merchant ID, mục đích, chủ sở hữu và số tiền VND cố định.
  Checkout lưu Payment và thời hạn giữ chỗ trước khi gọi gateway. Redirect chỉ
  đưa khách quay lại UI. UI tải lại API và chỉ hiển thị đã ghi nhận khi có
  liên kết ledger hoặc Payment đã commit.
- Callback kiểm MAC, app, merchant ID, chủ sở hữu, thời điểm tạo và số tiền.
  Query độc lập phải khớp transaction ID và số tiền trước khi nhận receipt của
  callback. Callback và Query dùng chung lease SQL. Nếu callback tới khi Query
  đang giữ lease, callback chưa được ACK thành công. Worker sẽ tiếp tục trên
  intent đã lưu nếu notification bị mất. Replay khớp receipt đã áp dụng dùng
  cùng ledger hoặc Payment. Receipt lệch cần đối soát và giữ nguyên khả năng
  giải phóng tồn/voucher lúc đến hạn.
- TopUp hợp lệ cộng đúng VND vào một ledger `ZaloPayTopUp` và phát
  `WalletChanged` sau commit. Receipt TopUp được xác minh muộn sau hạn được đưa
  vào đối soát theo policy hiện hành. Order hợp lệ trong hạn ghi đúng một
  Payment và chuyển `AwaitingPayment → Pending`. Order ZaloPay không tạo ledger
  ví. Checkout phát `OrderChanged` cho chủ đơn và nhóm có `order.view` sau commit.
- Khi hết hạn, worker trả tồn và voucher dù gateway đang lỗi hoặc receipt bị
  giữ để đối soát. Worker vẫn nhận lại receipt đã lưu nếu API dừng trước
  settlement. Nếu Query xác nhận khoản thu cho đơn đã `Expired` hoặc
  `Cancelled`, giữ nguyên trạng thái đơn và nguồn đã trả. Ghi khoản thu thật
  cùng đúng một nghĩa vụ hoàn ZaloPay `Pending` chưa duyệt, gắn về Payment gốc.
  Chứng từ đã phát hành được cập nhật cùng transaction. Khi provider trả
  `Expired` cho intent Order, Query nền lùi một giờ để nhường lô kiểm tra cho
  các intent khác, callback hợp lệ và Sync chính chủ vẫn có thể kiểm tra ngay.
- Khang có thể dùng `IOrderZaloPaySettlement.ApplyAsync(orderId)` **sau khi**
  commit trạng thái hủy và việc trả nguồn. Settlement tự khóa và đọc lại
  nguồn; nếu receipt đến sau, callback/Query tự gọi cùng điểm xác nhận. Luồng
  duyệt hoàn cần quyền `payment.refund` và version theo
  [hợp đồng checkout](004-order-checkout-contract.md#72-zalopay-sandbox).
  Nếu chưa rõ kết quả lệnh hoàn, đối chiếu attempt đã lưu thay vì phát lệnh
  mới. Chỉ ghi `Refund Succeeded` khi provider xác nhận, hoàn về phương thức
  gốc. Dev hiện có nghĩa vụ hoàn và bảng attempt. Kết quả route hủy/duyệt
  S3-K-1 và lệnh hoàn Sandbox chưa có để nghiệm thu chung.

## Chạy thử bằng Sandbox chính thức

1. Dùng SQL Server thử, .NET SDK theo `global.json` và Node/npm. Cấu hình server
   theo [hợp đồng Sandbox](005-zalopay-sandbox-contract.md). Đặt `Enabled`,
   `AppId`, `Key1`, `Key2` trong User Secrets của API hoặc biến môi trường
   `Payments__ZaloPaySandbox__...`. Provider hardcode Create/Query trên
   `https://sb-openapi.zalopay.vn`, chỉ cho bật ở Development/Testing/Test.
   Dùng app và số dư ZaloPay Sandbox.
2. Mở một địa chỉ HTTPS port 443 tới listener callback-only
   `127.0.0.1:5100`. Chỉ chuyển tiếp
   `POST /api/payments/zalopay/callback`. Giữ API 5099 và frontend 5177 cục bộ.
   Kiểm tra HTTPS bằng fixture MAC sai, kỳ vọng `return_code=2`, và đường dẫn
   `/health` qua tunnel trả 404. Đây là probe truy cập, còn callback thanh toán
   của provider cần xác minh trên log Sandbox.
3. Từ root của checkout:

   ```powershell
   dotnet build Backend/CyberManagement.slnx --artifacts-path ../a38
   npm.cmd --prefix frontend ci --include=dev
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-zalopay-integration.ps1 -ArtifactsPath ../a38 -CallbackUrl 'https://YOUR-TUNNEL/api/payments/zalopay/callback'
   ```

   SQL Express tích hợp Windows là mặc định. Nếu dùng máy SQL thử khác, truyền
   `-SqlConnection` vào script. Demo tạo cơ sở dữ liệu riêng và lưu đường dẫn
   DB và AppID trong `.tools/integration-sandbox/state.json`. Khi restart,
   giữ nguyên DB, state và bộ cấu hình tương ứng. Demo kiểm tra AppID đã lưu
   và AppID của giao dịch cũ trong SQL trước khi mở listener hoặc ghi state;
   file state từ bản cũ vẫn được kiểm qua SQL.

   Nếu thử AppID mới, mở một checkout riêng để demo tạo DB mới. Giữ demo cũ
   chạy với bộ cấu hình cũ để tiếp tục QueryRefund. Đặt cấu hình AppID và khóa
   mới trong tiến trình gọi script của checkout mới, rồi dùng bộ cổng riêng:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-zalopay-integration.ps1 -ArtifactsPath ../a38 -ApiPort 5199 -CallbackPort 5200 -FrontendPort 5187 -CallbackUrl 'https://YOUR-TUNNEL/api/payments/zalopay/callback'
   ```

   Tunnel của lượt mới trỏ tới listener callback-only `127.0.0.1:5200`.
   Frontend dùng `http://localhost:5187`, API 5199 nghe loopback.
4. **TopUp:** đăng nhập tài khoản fixture theo thông tin script in ra, vào
   `http://localhost:5177/client/wallet`, tạo mã 20.000đ. Ghi snapshot trước khi
   quét và đợi API báo đã cộng ví. Kiểm tra SQL có một ledger cùng số tiền.
5. **Order:** dùng nhân viên thử tạo sản phẩm 30.000đ, nhập tồn qua Kho, rồi tạo
   checkout bằng `POST /api/admin/orders` với
   `{ customerId, items: [{ productId, quantity: 1 }], paymentMethod: "ZaloPay" }`.
   Giữ `Idempotency-Key` cố định cho lượt gửi lại. Có thể tạo chứng từ trước khi
   quét bằng `POST /api/admin/invoices` với
   `{ kind: "Orders", orderIds: [orderId] }` và khóa riêng. Mã thanh toán của
   đơn xuất hiện trong mục **Thanh toán đơn bằng ZaloPay** ở Ví của khách. Sau
   khi quét, đối chiếu số tiền receipt, Payment và chứng từ. Kiểm tra số dư ví
   giữ nguyên khi chỉ thanh toán Order.
6. Với trạng thái chờ, dùng **Kiểm tra trạng thái** trên giao dịch đã có. Khi
   gateway lỗi hoặc kết quả chưa rõ, giữ nguyên intent, merchant ID và chứng
   từ. Trước khi tạo lượt thay thế, xác nhận lượt cũ hết hạn/chưa thu và không
   còn khoản cần đối soát. Với đơn hết hạn, kiểm thêm số dòng trả tồn và trạng
   thái chứng từ. Khi chênh số tiền/ID, giữ nguyên cờ đối soát và lưu bằng
   chứng trước khi xử lý thủ công.
7. Xuất ảnh chụp SQL trước và sau mỗi ca. Script dùng DB demo của checkout,
   chỉ đọc và chỉ xuất trường cần đối chiếu. Giữ ảnh quét/URL checkout, MAC,
   token và khóa ở máy chạy thử. Bằng chứng chia sẻ gồm thời gian, mục đích,
   intent ID nội bộ, số tiền, trạng thái và kết quả liên kết.

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/read-zalopay-sandbox-evidence.ps1
   ```

## Kiểm tra đã chạy

| Bộ kiểm tra | Kết quả |
| --- | --- |
| .NET solution | Build thành công. NuGet audit báo NU1900 do không truy cập feed kiểm tra. |
| API/SQL tổng | 1.331 ca pass. |
| `--gateway-only` | 369 ca pass, gồm sai MAC/ID/tiền, lỗi provider, lease và khôi phục Create. |
| `--settlement-only` | 374 ca pass, gồm callback/Query cạnh tranh, ledger/Payment, sở hữu và SignalR. |
| `--order-zalopay-only` | 45 ca pass, gồm checkout API/SQL với gateway fixture, hết hạn khi provider lỗi/receipt giữ, restart từ receipt muộn, đối chiếu chứng từ và race callback/Query với đơn đã hủy fixture. |
| Frontend | Build và 12 test ZaloPay API/QR pass. |

Các suite có phần trùng nhau. Chạy lại SQL với biến
`AUTH_CHECKS_SQL_CONNECTION` trỏ SQL Server thử và truyền chế độ ở bảng trên
vào `CyberManagement.API.Checks.dll` trong
`../a38/bin/CyberManagement.API.Checks/debug/`. Chạy không truyền chế độ để
lấy bộ API tổng. Chạy frontend bằng `npm.cmd --prefix frontend run test:zalopay-payments`
và `npm.cmd --prefix frontend run build`.

### Bằng chứng Sandbox 01/12/2026

- Sandbox chính thức đã cấp mã cho TopUp #1, 20.000đ, và checkout Order #2,
  30.000đ. Order đi qua API checkout, kho giữ một món, Payment #1 và chứng từ
  #1 thuộc cùng đơn. Probe HTTPS lúc 16:26 giờ Việt Nam trả
  `return_code=2` cho fixture MAC sai, `/health` qua tunnel trả HTTP 404.
- Ảnh chụp SQL lúc 16:29 cho thấy cả hai intent `Pending`, chưa có receipt
  hoặc `AppliedAtUtc`. Số dư 0đ, ledger TopUp có 0 dòng, Order chờ thanh toán
  và chứng từ chưa thu. Log cục bộ đã lọc nằm trong
  `.tools/integration-sandbox/`.
- Lúc 16:30, khởi động lại API trên DB giữ nguyên. Đăng nhập lại và Sync hai
  lần cho từng intent qua Vite. Cả hai giữ nguyên ID, số tiền và trạng thái
  `Pending`, chưa có xác minh hoặc áp dụng tiền.
- Query Sandbox xác nhận TopUp hết hạn lúc 16:37 và Order hết hạn lúc 16:40.
  Snapshot lúc 17:25 trong `live-expired.json` ghi số dư 0đ, 0 ledger TopUp,
  Order và Payment hết hạn, đúng một lần trả tồn, chứng từ `Cancelled` và
  0đ hoàn chờ/đã hoàn. Hai mã này đã hết hạn, lần thử tiếp cần tạo lượt mới.
- Lượt 01/12 kết thúc khi các mã hết hạn. Xem [kết quả Sandbox 14/12](008-scrum-38-refund-implementation.md)
  cho các lượt TopUp, Checkout và đối soát hoàn tiếp theo. Ca trễ/lặp,
  quyền và nhóm nhận SignalR đã qua fixture SQL. Callback thanh toán thật, Refund
  thành công và số đo SignalR hai máy LAN còn chờ nghiệm thu.

Đặc tả provider: [Create Order](https://docs.zalopay.vn/docs/specs/order-create/),
[Query Order Status](https://docs.zalopay.vn/docs/specs/order-query/) và
[Callback](https://docs.zalopay.vn/docs/developer-tools/knowledge-base/callback/).
