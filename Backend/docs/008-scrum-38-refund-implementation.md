# SCRUM-38 — Sửa tích hợp hoàn tiền ZaloPay với dev

## Phạm vi

Bản tích hợp `f25910a` chứa `dev` tại `0eb3059` và phần hoàn tiền của SCRUM-38. Tái sử dụng DTO trong `DTOs/Orders/OrderCancellationDtos.cs` và route trong `OrdersController` qua `OrderRefundManagement`. Gateway, worker và `RefundAttempts` nối vào cùng luồng duyệt của dev.

- Hủy đơn/món đã thanh toán tạo nghĩa vụ Pending chưa duyệt. Server lưu snapshot bất biến của ID dòng và net VND có tiền hoàn trong Payments.RefundSourceSnapshot cùng transaction hủy. Hủy toàn đơn giữ khóa OrderRefund:{orderId}:All; hủy từng nhóm dòng dùng khóa ổn định theo dòng đầu tiên trong nhóm. Các nhóm rời nhau được giữ riêng, không bỏ qua lần hủy sau chỉ vì có khoản Pending trước đó.
- Duyệt theo quyền order.view và payment.refund, version và idempotency; kiểm tra nguồn đã hủy, hạn mức gốc và nguồn đang giữ. Replay trả đúng khoản hoàn, không chọn khoản mới nhất. Worker chỉ gửi khoản đã duyệt, khớp receipt đã áp dụng, nguồn và số tiền. Query cuối mới xác nhận thành công và cập nhật Payment/attempt/chứng từ trong một transaction, không ghi ledger ví; event sau commit.
- Khoản thay thế dùng route dev, sao chép nguồn và amount, kiểm tra tiền nhiệm Failed và không còn attempt chưa chốt, dùng mã mới chỉ sau duyệt. Bản sửa giữ giới hạn một thay thế trực tiếp của dev. Không tự chuyển Failed thành Pending/Succeeded.
- Migration cộng thêm 20261211190000_AddRefundSourceSnapshot (nullable), không chỉnh migration cũ, không xóa dữ liệu. Snapshot/designer cập nhật thủ công từ model hiện có, phải kiểm bằng EF và SQL fixture trước merge. Script SQL tổng hợp hiện tại đã thiếu một số migration nền; dùng EF MigrateAsync trên DB thử thay vì tự chạy script cũ.
- Dữ liệu lịch sử không có snapshot: dòng có OrderDetailId xác định rõ nguồn; full late/All chỉ được worker chấp nhận nếu toàn bộ đơn đã đóng, mọi dòng Cancelled, đúng toàn khoản thu và không trùng nguồn. Khoản aggregate từng phần cũ không có snapshot phải đối soát thủ công (không đoán source theo tổng tiền hoặc các dòng hiện tại). GET của aggregate cũ không tự bịa sourceItems. Khoản thay thế aggregate cũ thiếu snapshot bị chặn. Không backfill đại trà.
- Cấu hình Sandbox, chứng cứ giao dịch thực tế và LAN không được tạo giả; NU1903 là vấn đề thư viện nền, cần báo owner.

## Phục hồi attempt sau restart

- Worker lưu `Created` trước khi claim gửi HTTP. Sau restart, attempt còn `Created` tiếp tục gửi
  với cùng dòng attempt. Worker chỉ đổi ngày trong mã khi attempt chưa được claim và ngày Việt Nam
  đã đổi. Claim `Submitted` commit trước HTTP và chỉ một worker có quyền gửi.
- Với `Submitted`, hệ thống không thể biết tiến trình dừng ngay trước HTTP hay sau khi ZaloPay
  đã nhận. Worker giữ hạn mức và truy vấn mã cũ. `NotFound` lặp không đủ để đánh dấu thất bại
  hoặc tạo mã mới. Khoản từng được provider báo đang xử lý tiếp tục được theo dõi bằng mã đã lưu.
- Việc gửi Refund và đóng thủ công sử dụng chung khóa phiên SQL theo Refund Payment ID.
  Worker lấy khóa và đọc lại attempt ngay trước HTTP. Nếu bị dừng sau commit claim rồi khoản cũ
  đã đóng, worker cũ bỏ lệnh gửi khi chạy tiếp. Nếu worker đang giữ khóa để gửi, API đóng trả
  409. Khóa phiên được giữ qua HTTP. Transaction ghi dữ liệu chỉ mở ở từng bước SQL.
- QueryRefund xác nhận mã `-32` khiến khoản hoàn từng phần chuyển Failed. API thay thế
  trả `409 RefundReplacementNotAllowed` và giữ nguyên nghĩa vụ cần đối soát.
  API danh sách và chi tiết trả `canReplace=false`. Nếu khoản hoàn từng phần khác
  của cùng khoản thu chưa được claim gửi, worker ghi Failed và audit mà không gửi
  Refund. Nghĩa vụ hủy còn lại vẫn xuất hiện trong số tiền chưa hoàn.
- Nhân viên có `order.view` và `payment.refund` đọc
  `GET /api/admin/orders/{orderId}/refunds/{refundId}` để lấy `reconciliation`, gồm attempt,
  AppId và mã hoàn để đối chiếu trong Merchant Portal và với hỗ trợ ZaloPay. Chỉ dùng điểm gọi
  dưới đây sau khi ZaloPay xác nhận mã cũ **đã đóng, tiền chưa được hoàn và yêu cầu không thể
  được thực hiện muộn**. Lưu hồ sơ xác nhận trong kênh đối soát của nhóm.

  ```http
  POST /api/admin/orders/{orderId}/refunds/{refundId}/reconciliation/not-executed
  Idempotency-Key: <khóa của lần đối soát>
  Content-Type: application/json

  {
    "expectedVersion": "<orderVersion từ GET>",
    "attemptId": 123,
    "providerCaseReference": "<mã hồ sơ hỗ trợ ZaloPay>",
    "providerConfirmedNotExecuted": true
  }
  ```

  API kiểm tra attempt đúng khoản hoàn, Query gần nhất đã trả `NotFound`, chưa có mã giao dịch
  hoàn của provider và Query không đang chạy. Người thực hiện chịu trách nhiệm về xác nhận của
  ZaloPay vì API không truy cập nội dung hồ sơ hỗ trợ. Quyết định, người thực hiện và mã hồ sơ
  được ghi audit. Khoản cũ đóng `Failed`; route thay thế hiện có có thể tạo một khoản chờ duyệt
  riêng theo policy. Nếu chưa có xác nhận cuối, giữ nguyên nghĩa vụ, hạn mức và mã cũ.

Tham chiếu [Refund](https://docs.zalopay.vn/vi/docs/specs/order-refund/) và
[mã trạng thái QueryRefund](https://docs.zalopay.vn/vi/docs/developer-tools/knowledge-base/status-codes/#query-refund-orders-status).

## Hồi quy trên cây tích hợp

Chỉ chạy các suite SQL khi được phép tạo/áp migration/xóa DB thử độc lập. AuthCheckDatabase luôn tạo DB CyberManagement_AuthChecks_<guid> riêng, dọn đúng DB đó sau test. Không chạy trên DB production. Chạy từ root:

```powershell
dotnet build Backend/CyberManagement.slnx
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --zalopay-gateway-checks
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True'
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --order-zalopay-only
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --order-cancellations-only
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --settlement-only
npm.cmd --prefix frontend ci --include=dev
npm.cmd --prefix frontend run test:zalopay-payments
```

OrderZaloPayChecks mới đi qua HTTP cancellation/list/detail/approve (không chỉnh DB để giả hủy), hai worker cùng gửi, query bằng mã đã lưu, replay approve, đối chiếu hóa đơn tiền net bằng 0 sau hoàn đủ và không ghi ví, trả tồn đúng một lần. Có thêm hai lần hủy riêng khi khoản đầu Pending; kiểm nguồn, hạn mức, replay đúng ID và hai khoản hoàn riêng. Gateway trong các suite này là fixture, không phải giao dịch thật.

## Sandbox và bằng chứng nghiệm thu

Dùng môi trường chính thức của nhóm; xem 009-zalopay-reconciliation-handoff.md và 005-zalopay-sandbox-contract.md. Không cần chạy lại S1 probe-only để thay cho callback thực. Script start-zalopay-integration.ps1 và listener callback-only 5100 đã có; cần merchant/URL HTTPS thật do nhóm thống nhất và app Sandbox có số dư. Không mở toàn bộ API ra Internet. Dùng retained DB của harness, chỉ migrate sau duyệt và giữ nguyên bằng chứng cũ. Không đưa Key1/Key2/token/QR/URL checkout vào Git hay log chia sẻ.

Dùng script read-zalopay-sandbox-evidence.ps1 đã mở rộng để đọc trước/sau các thao tác khi trạng thái ổn định (chỉ SELECT trên DB demo thuộc checkout; cần migration mới). Script xuất ID nội bộ, ledger, số tiền Payment và invoice đã liên kết, snapshot nguồn, trạng thái attempt, LastApi và mã kết quả; không xuất mã gateway đầy đủ hay secret. Số liệu invoice của script là tổng SQL thô, cần đối chiếu API InvoiceDto và chứng từ của đơn. Không xem snapshot trước/sau là bằng chứng gateway nếu chưa có receipt hoặc QueryRefund thực tế.

1. TopUp: snapshot trước, thực hiện nạp 20.000 VND bằng app Sandbox, xác minh thành công, snapshot sau và replay/query/restart; delta ví 20.000, đúng một ledger và intent.AppliedAtUtc; lần lặp delta 0.
2. Order: tạo đơn 30.000 VND, phát hành invoice, snapshot trước, thanh toán Sandbox thành công, snapshot sau; đúng một Payment Succeeded, amount bằng receipt, ví không đổi; restart/query/replay không thêm tiền hay Payment.
3. Refund: hủy đơn đã Paid còn Pending, snapshot nghĩa vụ chưa duyệt, GET refundId/orderVersion rồi POST approve với Idempotency-Key riêng; snapshot sau gửi nhưng trước xác nhận nếu quan sát được. Chỉ khi QueryRefund xác nhận mới chụp snapshot Succeeded (đúng amount/attempt, Payment gốc, invoice net, tồn trả một lần và ví không đổi). Nếu provider từ chối hoặc chưa rõ, ghi đúng trạng thái và blocker. Ca hủy một phần/thu muộn giữ bằng chứng riêng.
4. LAN: phối hợp owner đo hai máy trên cùng LAN theo 004-realtime-lan-checks.md; ghi event, nhóm nhận và độ trễ thực, không dùng fixture thay số đo.

## Kiểm chứng ngày 13/12/2026

| Bộ kiểm tra | Kết quả |
| --- | --- |
| Build solution tích hợp | 0 lỗi. Có NU1903 cho `Microsoft.Bcl.Cryptography` 10.0.2 và CS8604 trong kiểm thử hủy đơn của dev. |
| API/SQL tổng | 1.647 ca HTTP, persistence và contract pass. |
| `--order-zalopay-only` | 100 ca SQL/API pass. Có ca worker cũ chạy tiếp sau khi đóng và gửi khoản thay thế, ca khóa dispatch khi đang gửi, và ca `-32` chặn thay thế trên API đồng thời chặn gửi lượt hoàn từng phần khác của cùng khoản thu. |
| `--order-cancellations-only` | 84 ca SQL/API pass. |
| `--settlement-only` | 391 ca HTTP/SQL pass, gồm kiểm tra migration giữ dữ liệu tài chính khi downgrade. |
| `--zalopay-gateway-checks` | 77 ca cấu hình/chữ ký và 128 ca giao thức pass với fixture. |
| Frontend | Build và 12/12 test ZaloPay pass. |

Ca kiểm tra tương thích lịch sử tạo đơn qua API, thanh toán với gateway fixture, hủy qua route dev,
rồi bỏ snapshot trong DB thử để tái hiện dòng cũ `OrderRefund:{orderId}:All` có `OrderDetailId = null`.
Ca này kiểm tra duyệt thành công, Refund đúng một lần, QueryRefund cùng mã hoàn và số tiền chờ về 0.
SQL Server Express dùng database thử riêng và dọn sau mỗi suite.

Sandbox chính thức đã cấp QR cho TopUp #4 20.000đ và Order #3 30.000đ, chứng từ #2.
Snapshot trước thanh toán trong `.tools/integration-sandbox/review-dec13/before-payment.json`
ghi ví 0đ, không có ledger mới, đơn chờ và chứng từ chưa thu. Lượt này dùng Query vì
yêu cầu mở tunnel HTTPS bị chính sách môi trường chặn. Bằng chứng callback thanh toán thật
và số đo realtime trên hai máy LAN vẫn cần kiểm chứng.
Lần kiểm tra sau đó trong `review-dec13/latest.json` xác nhận hai mã đã hết hạn khi chưa trả tiền,
không có receipt thành công, ledger hoặc khoản hoàn.

### TopUp thành công trên ZaloPay Sandbox

Người dùng quét thêm hai lượt ngày 13/12/2026. Lượt kiểm tra lại ngày 14/12 đọc
receipt, ledger và số dư từ database SQL của demo dùng gateway Sandbox chính thức.

| Intent nội bộ | Giờ xác nhận UTC+7 | Số tiền xác minh | Ledger | Số dư sau cộng |
| --- | --- | --- | --- | --- |
| #5 | 22:41:43 | 50.000đ | #1, một dòng | 50.000đ |
| #6 | 22:42:43 | 100.000đ | #2, một dòng | 150.000đ |

Sync lại ba lần mỗi intent giữ nguyên đúng một dòng ledger, ledger ID và số dư 150.000đ.
Snapshot đã lọc nằm trong `.tools/integration-sandbox/review-dec14/topups-before-replay.json`
và `topups-after-replay.json`. Script đối chiếu khóa nguồn TopUp theo merchant ID lưu ở
intent; bản cũ đếm theo intent ID nên đã báo sai số dòng.
Đây là bằng chứng TopUp và replay. Kết quả checkout ngày 14/12 ở phần bên dưới.

Lượt thử Order #4 ngày 14/12/2026 dùng intent #8, 30.000đ và hóa đơn #3.
API trả URL Sandbox và trình tạo QR đọc được URL đó. Sau hạn lúc 18:16 giờ Việt Nam,
Query xác nhận intent `Expired` và chưa có khoản thu. SQL ghi Order và Payment hết hạn,
hóa đơn hủy và đúng một dòng trả tồn. Lượt này chưa tạo khoản hoàn. Snapshot cục bộ
`before-order-payment.json` và `after-order-query.json` nằm cùng thư mục `review-dec14`.

Sau đó, hai lượt **TopUp** mới cũng được Query Sandbox xác nhận ngày 14/12/2026.

| Intent nội bộ | Giờ xác nhận UTC+7 | Số tiền xác minh | Ledger | Số dư sau cộng |
| --- | --- | --- | --- | --- |
| #9 | 18:20:43 | 10.000đ | #3, một dòng | 160.000đ |
| #10 | 18:21:42 | 20.000đ | #4, một dòng | 180.000đ |

Sync lại ba lần mỗi intent giữ nguyên ledger, thời điểm ghi có và số dư 180.000đ.
Snapshot cục bộ `topups-9-10-before-replay.json` và `topups-9-10-after-replay.json`
không chứa secret hoặc URL thanh toán.

### Checkout và đối soát hoàn trên ZaloPay Sandbox 14/12/2026

Demo dùng DB SQL riêng của SCRUM-38 và assembly API mang mã `080775b`. Bản
`d2610a2` đã qua build và hồi quy riêng. Các ID bên dưới là ID nội bộ.

| Bước | Kết quả đối chiếu |
| --- | --- |
| Checkout Order #6, intent #12 | Trước quét, hóa đơn #5 chưa thu. Lúc 23:30:20 giờ Việt Nam, Query Sandbox xác minh 30.000đ và tạo liên kết với đúng một Payment #5 `Succeeded`. Hóa đơn ghi thu 30.000đ. Hai lần Sync giữ nguyên Payment và số tiền. |
| Hủy và duyệt hoàn | Order chuyển `Cancelled`, tồn được trả một lần. Duyệt và gửi lại cùng khóa cùng trả Refund #6, 30.000đ, một nghĩa vụ và một attempt. |
| QueryRefund | Trả `return_code=2`, `sub_return_code=-101` cho attempt #1. Refund giữ `Pending`, hóa đơn ghi thu 30.000đ, đã hoàn 0đ. Ví vẫn 180.000đ với bốn dòng ledger. |

Probe không dùng mã giao dịch thanh toán nhận HTTP 403 với trang HTML từ
`/v2/refund` ở cả dạng form và JSON. Probe tới `/v2/query_refund` nhận HTTP 200.
Chưa xác định nguyên nhân 403 của endpoint. Tiếp tục đối chiếu mã hoàn đã lưu
với ZaloPay trước khi duyệt khoản thay thế.
[Mã trạng thái ZaloPay](https://docs.zalopay.vn/vi/docs/developer-tools/knowledge-base/status-codes/)

Snapshot cục bộ trong `.tools/integration-sandbox/acceptance/` có tên
`order-6-before-payment.json`, `order-6-after-payment.json`,
`order-6-after-sync-replay.json` và `order-6-refund-status.json`.
Callback thanh toán thật và phép đo SignalR trên hai máy LAN vẫn chờ nghiệm thu.

### Đối chiếu trước khi xác nhận owner ngày 15/12/2026

Đọc API đơn, hóa đơn, ví, kho, báo cáo doanh thu và báo cáo đối soát trên
DB Sandbox giữ nguyên. Báo cáo kỳ 14–15/12 ghi thu dịch vụ 30.000đ, hoàn
0đ, thu ròng 30.000đ và tách riêng 30.000đ tiền nạp ví trong kỳ.
Báo cáo đối soát vẫn báo `ClosedOrderMoneyUnresolved` và `InvoiceRefundUnresolved`.
Snapshot đã lọc nằm trong `.tools/integration-sandbox/acceptance/order-6-owner-reconciliation-dec15.json`.

| Owner | Dữ liệu đã đối chiếu | Xác nhận |
| --- | --- | --- |
| Minh | Payment #5 thu 30.000đ. Refund #6 chờ 30.000đ, QueryRefund trả `-101`. Ví có 180.000đ và bốn dòng ledger. | Chờ kết quả Sandbox và xác nhận owner. |
| Khang | Order #6 đã hủy. API đơn ghi thu 30.000đ, đã hoàn 0đ và còn chờ hoàn 30.000đ. | Chờ xác nhận owner. |
| Trường | Hóa đơn #5 ghi thu 30.000đ, đã hoàn 0đ. Tồn của đơn giảm 1 và trả 1. Báo cáo giữ khoản thu đến khi khoản hoàn được xác nhận. | Chờ xác nhận owner. |

Probe ngày 15/12 vẫn nhận HTTP 403 HTML từ `/v2/refund`. Checkout thử mới
Order #7, hóa đơn #6, 30.000đ được tạo để tiếp tục kiểm tra khi Sandbox nhận
yêu cầu hoàn. Snapshot lúc tạo ghi chờ thanh toán. Kết quả này chưa thay đổi
trạng thái Refund #6 của Order #6.

#### Bàn giao hóa đơn và bước đối soát tiếp theo

- Hóa đơn #5 của Order #6 là chứng từ cần đối chiếu. Mở mục **Hóa đơn** ở trang
  quản trị, chọn #5 và in từ dữ liệu đã lưu. Bản PDF cục bộ hiện ghi thu ròng
  30.000đ, đã hoàn 0đ và Refund #6 đang chờ 30.000đ.
- Intent #12 dùng AppID Sandbox dùng thử công khai `554`. Người phụ trách
  Sandbox tra đúng giao dịch trong Merchant Portal và xác minh quyền gọi
  `POST /v2/refund` với ZaloPay. Giữ nguyên khoản hoàn đang chờ cho tới khi có
  kết luận về mã hoàn đã gửi.
  [Hướng dẫn Merchant Sandbox](https://developer.zalopay.vn/start/)
- Nếu ZaloPay yêu cầu AppID Sandbox riêng có quyền hoàn, dùng checkout, DB và bộ
  cổng riêng để tạo đơn thử mới. Giữ tiến trình cũ trên AppID gốc để đối soát
  Refund #6. Demo kiểm AppID đã lưu và cả giao dịch cũ trong SQL trước khi khởi
  động. [Cách chạy hai demo Sandbox](009-zalopay-reconciliation-handoff.md#chạy-thử-bằng-sandbox-chính-thức)
- Khi Sandbox trả HTTP ngoài 200 cho lần gửi Refund, API ghi cảnh báo với mã
  HTTP trong log. Demo bật riêng cảnh báo của adapter này. Log không ghi nội
  dung phản hồi, chữ ký, khóa hay mã giao dịch. Khoản hoàn tiếp tục được
  kiểm tra qua QueryRefund.
- Sau khi QueryRefund xác nhận thành công, kiểm tra Refund #6 ghi đúng 30.000đ,
  hóa đơn #5 có đã hoàn 30.000đ và thu ròng 0đ. Báo cáo của kỳ bao trùm ngày thu
  và ngày hoàn phải khớp khoản thu và hoàn đó. Ví giữ 180.000đ với bốn dòng
  ledger, tồn Order #6 vẫn chỉ có một lượt trả. Ghi kết quả thực tế và ngày
  xác nhận của từng owner vào bảng trên.

Kiểm tra bản bổ sung trên SQL Server thử ngày 15/12 đạt build .NET/frontend,
12 test frontend, 77 fixture cấu hình/chữ ký, 129 fixture adapter, 100 ca
checkout ZaloPay, 84 ca hủy/hoàn, 392 ca settlement và 1.648 ca API/SQL tổng.
Các bộ có ca trùng. Ca HTTP 403 xác nhận khoản hoàn vẫn chờ và cảnh báo chỉ
chứa mã HTTP. Các phép thử hoàn tiền dùng fixture.

Lượt kiểm tra sau review `c90d7fa` xác nhận 103 ca checkout ZaloPay trên SQL thử.
Các ca AppID kiểm dữ liệu cũ, xác nhận worker bỏ qua lượt hoàn bằng cấu hình
khác và truy vấn lại đúng mã hoàn khi trả cấu hình gốc. Thử khởi động demo bằng
AppID khác với state đã lưu cũng bị dừng trước khi kết nối SQL và giữ nguyên
state. Refund #6 trên Sandbox vẫn `Pending` sau QueryRefund `-101`. Probe gửi
Refund vẫn nhận HTTP 403, nên ca hoàn thành công trên Sandbox còn chờ.

### Kiểm tra SignalR trên một máy ngày 14/12/2026

Bộ `frontend/tests/run-realtime-live.mjs` chạy trên bản `d2610a2`, hai phiên
trình duyệt tách riêng, SDK SignalR, Kestrel và SQL Server thử. Mỗi luồng có 10
lượt. Từ lúc gửi thao tác đến lúc nhận sự kiện và đọc lại API, ví mất tối đa
176 ms và đơn mất tối đa 267 ms. Các ca phân quyền, reconnect và đọc bù sau
restart đều đạt. Artifact ghi `lanAccepted: false`; phép đo dành cho hai máy
vật lý được thực hiện riêng theo [kịch bản LAN](004-realtime-lan-checks.md).

Migration `AddRefundSourceSnapshot` từ chối xóa snapshot nguồn đã lưu (SQL 51026).
Bộ settlement đã kiểm cả guard của migration receipt cũ (51023) lẫn downgrade thật về migration
liền trước `AddRefundSourceSnapshot`. Lịch sử, snapshot nguồn và receipt đã áp dụng được giữ nguyên.
Trưởng nhóm duyệt cuối.
