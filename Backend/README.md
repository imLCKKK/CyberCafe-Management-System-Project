# Backend CyberManagement

Quyết định của Trưởng nhóm ngày 02/11/2026: dùng **database SQL Server mới 35 bảng** và backend CyberManagement làm nền chung. Mở [CyberManagement.slnx](CyberManagement.slnx). `src/CyberManagement.API` là HTTP host duy nhất; adapter [OP.GG](integrations/opgg/README.md) vẫn chạy Node/Vite riêng.

| Project/thư mục | Trách nhiệm |
| --- | --- |
| `src/CyberManagement.Domain/Entities/` | 35 entity nghiệp vụ, C# thuần |
| `src/CyberManagement.Application/` | Use case, DTO, interface, validator; tham chiếu Domain |
| `src/CyberManagement.Infrastructure/Persistance/` | ApplicationDbContext, cấu hình EF và factory design-time |
| `src/CyberManagement.Infrastructure/Migrations/` | Bốn migration hiện có của schema 35 bảng |
| `src/CyberManagement.API/` | Controller, JWT/authorization, DI, `/health` |
| `tests/CyberManagement.API.Checks/` | Auth/seed regression, chế độ InMemory hoặc SQL thử riêng |

Owner triển khai module xuyên các tầng và UI. Application/Domain không dùng DbContext/HttpContext; interface được implementation ở tầng ngoài. [Hợp đồng identity](docs/001-monorepo.md) quy định EmployeeId/CustomerId kiểu int, năm role nhân viên và customer principal. Frontend còn demo; nối login và nghiệp vụ khác theo [41 task](../codex/SPRINT_TASKS.md).

SCRUM-5 đã nối tạo/đọc khách và đọc hồ sơ/ví chính chủ qua API/SQL; xem
[contract hồ sơ và ví](docs/003-customer-wallet-contract.md). Task này không thêm hoặc sửa schema/migration đã có trong base.
SCRUM-21 / S2-M-1 triển khai shared credit/debit/refund và nạp tại quầy qua transaction SQL chung;
writer không tự SaveChanges/commit. Hai migration bổ sung giữ ledger/Approved lịch sử, tính tiền tặng
cho Pending và tạo model 39 bảng/bảy migration trên base SCRUM-13. Bảng dự án bên trên mô tả nền gốc.
Quyết định phiên/đơn ngày 14/11 giữ nguyên; worker phiên đã triển khai tại SCRUM-24.

## SCRUM-24: máy, phiên, tiền giờ và Home API

Giữ API CRUD/bảo trì hiện có, gồm GET/POST `computers/{id}/maintenances`, PUT theo maintenanceId và POST `.../{maintenanceId}/complete`. Catalog dùng transaction ReadCommitted với application lock thống nhất để tránh deadlock khi tạo máy đồng thời ở các phòng/loại khác nhau.

`GET/POST /api/admin/sessions` đọc phiên chưa đóng/mở phiên; `POST /api/admin/sessions/{id}/close` đóng phiên với body `{}`. Mở/đóng dùng header `Idempotency-Key`; quyền tương ứng `session.view/start/end`, đóng cần thêm `invoice.create`. Server lấy actor từ JWT, từ chối giá, thời lượng, số tiền hoặc actor do browser tự gửi. `GET /api/client/home` chỉ đọc máy/loại/cấu hình, snapshot, phí và số dư của khách đăng nhập.

Server tính tổng phí `ceil(priceSnapshot * floor(elapsedSeconds) / 3600)`, thu chênh lệch theo khóa Customer → Computer → GamingSession. SessionCharge, ledger GamingCharge, Payment, số dư và mốc thu cùng transaction; đóng liên kết các khoản thu với hóa đơn tiền giờ riêng và giải phóng máy trong cùng transaction. Retry giữ kết quả đã lưu, không thu/phát hành lặp.

Worker chạy khi khởi động và mỗi 10 giây, dùng cùng quyết toán trước debit ví khác. Không đủ trả giây tiếp theo thì chốt tại mốc đủ ngân sách và ghi System, độc lập người mở. Event SessionChanged/WalletChanged/ComputerChanged chỉ phát sau commit, kể cả khi caller ví quyết toán phiên. Rollback không phát event.

Migration PrepareSessionBilling được giữ nguyên. Migration `20261118090000_ComputerSessionsBilling` chỉ bổ sung actor/kết quả đóng và unique hồ sơ bảo trì đang mở; không xóa snapshot, computed open slot hoặc metadata cũ. Phiên mới lưu cả snapshot tương thích cũ và PricePerHourSnapshot, khoản thu lưu OperationKey/liên kết ledger. Sau khi tích hợp SCRUM-22, model có 41 bảng, 18 migration. Không tự áp migration lên DB ứng dụng.

Kiểm tra từ repository root:

```powershell
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --sessions-only
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --session-schema
node --test frontend/tests/session-api.test.mjs frontend/tests/computer-api.test.mjs
node frontend/tests/run.mjs computers-management sessions-billing realtime
```

SQL suite dùng `AUTH_CHECKS_SQL_CONNECTION`, luôn tạo/dọn DB thử riêng; gồm 32 tạo máy đồng thời, retry, rollback giữa debit và hóa đơn, nhiều worker/System, outer rollback không event và hai kết nối SignalR. Browser dùng HTTP/SDK fixtures; chưa thay thế kiểm chứng hai máy LAN thật.

## SCRUM-27 / S2-K-1: đặt món, voucher và thanh toán

API đơn món dùng SQL thật: `POST/GET /api/client/orders`, `GET /api/client/orders/{id}`;
nhân viên dùng các route tương ứng tại `/api/admin/orders`. Tạo đơn chỉ nhận ID món/số lượng,
phương thức `Wallet` hoặc `Cash`, phiên và mã voucher tùy chọn. Server lấy giá, snapshot tên/giá/giảm,
trừ tồn qua InventoryService và dùng lượt qua VoucherService trong cùng transaction.
Wallet quyết toán phí phiên qua ISessionSettlement trước debit và ghi Payment; Cash chờ thực thu.
Nếu quyết toán buộc đóng phiên, checkout trả 409 và rollback toàn bộ, kể cả số dư lẻ còn đủ trả món.
Áp dụng cả đơn tại quầy không truyền phiên; worker tính tiền giờ xử lý độc lập sau đó.

Nhân viên xác nhận tiền mặt tại `POST /api/admin/orders/{id}/cash-collections` với
`{"expectedVersion":"<base64 từ GET>","cashReceived":true}` và quyền `payment.create`.
Nhận món tại `POST /api/admin/orders/{id}/items/{detailId}/confirm` với `expectedVersion` và
`order.status.update`; server chặn khi chưa thanh toán đủ. Waiter chỉ được đặt Cash và nhận món đã trả tiền.
Mọi POST cần `Idempotency-Key` 8–100 ký tự ASCII chữ/số hoặc `._:-`; retry giữ nguyên body/key.
Replay trả 200, cùng OrderId và header `Idempotency-Replayed: true`; payload khác trả 409.
Cash phải giữ bằng chứng tiếp nhận tại quầy theo contract mục 7.1.1, không thu lại chỉ vì timeout.

Migration `20261119050701_ImplementFoodOrderCheckout` thêm rowversion, phương thức/actor,
audit nhận món và bảng OrderOperations (model sau tích hợp SCRUM-22/SCRUM-24 có 42 bảng/19 migration,
trên nền CyberManagement 35 bảng).
EmployeeId/ChangedBy nullable cho khách, ledger Customer chỉ cho debit OrderPayment; không dùng nhân viên giả.
Đơn lịch sử giữ PaymentMethod null, tiền và người thực hiện cũ; không tự suy phương thức thanh toán.
SQL/DBML được xuất lại từ EF; downgrade bị chặn nếu đã có lịch sử checkout mới.

Hóa đơn tiếp tục phát hành riêng qua module hóa đơn: checkout lưu Payment theo OrderId,
ApplyFinancialChange cập nhật hóa đơn đã có cùng transaction, không tự phát hành hoặc thu thêm.
Event OrderChanged/WalletChanged gửi sau commit tới nhóm được phép. UI đặt món thuộc S2-K-3,
ZaloPay/giữ chỗ được bổ sung ở S2-K-2 bên dưới; hủy/hoàn tiền thuộc S3-K-1.
Adapter gateway SCRUM-22 từ chối tạo bill ZaloPay cho đơn đã chọn Cash/Wallet; phương thức đơn không đổi sau tạo.

Kiểm tra SQL/API, harness chỉ tạo và dọn DB `CyberManagement_AuthChecks_<ngẫu nhiên>`:

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --orders-only
```

Contract: [004-order-checkout-contract.md](docs/004-order-checkout-contract.md).

## S2-K-2: checkout ZaloPay và giữ chỗ

Triển khai local trên base `f238d5f`, ngày 20/11/2026; backend CyberManagement, không đổi luồng Wallet/Cash.
`POST /api/client/orders` và `/api/admin/orders` nhận thêm `paymentMethod: "ZaloPay"`.
Nhân viên cần cả `order.create` và `payment.create`; khách phải dùng phiên Active của mình.
Server snapshot giá/voucher, ghi Sale và usage như các phương thức khác. Đơn có tiền tạo
`AwaitingPayment`, `ReservedUntilUtc` và Payment Pending với mã merchant bền vững trong cùng transaction.
Hạn 15 phút cố định theo contract; `Checkout:ReservationMinutes` nếu cấu hình phải bằng `15`.
Đơn 0 đồng dùng Pending/NotRequired, không có hạn giữ chỗ hay lời gọi provider.

Sau commit mới gọi adapter ZaloPay. `OrderDto.payment` trả `paymentUrl`, `expiresAtUtc`, `paymentId`
và `requiresReconciliation`. Provider chưa sẵn sàng/thiếu URL vẫn giữ đơn đã lưu; retry cùng key
trả cùng đơn/hạn, không tạo bill mới. Client đọc lại GET khi đang chờ, không dùng redirect để đánh dấu Paid.
URL không trả sau hạn; giao diện menu/giỏ tích hợp các trường này thuộc S2-K-3.

`IOrderZaloPaySettlement.ApplyAsync(orderId)` là điểm nối server phía Order: tự đọc receipt bền vững
của SCRUM-22, đối chiếu purpose, khách, đơn, merchant và số tiền. Callback/Query gọi điểm nối sau khi
receipt commit; callback chỉ ACK thành công sau settlement/replay. Trong hạn chuyển Payment Succeeded,
đơn về Pending để nhân viên nhận món; không trừ tồn/lượt lần hai hoặc ghi ví.

`OrderCheckoutWorker` quét ngay khi startup và mỗi 15 giây, xử lý hết hạn/receipt còn chưa áp dụng.
`OrderGatewayRecoveryWorker` phục hồi bước tạo bill bị gián đoạn trong vòng HTTP riêng để không chặn
quét hết hạn. Worker query gateway tiếp tục đối soát cả intent Failed/Expired của đơn có giữ chỗ.
Expiry và callback dùng chung khóa Customer → phiên liên quan → Order → Payment → Product → Promotion;
trả từng dòng đúng một lần và giải phóng usage cùng transaction. Event OrderChanged chỉ gửi sau commit.

Tiền xác minh tại/sau hạn vẫn được ghi nhận, đơn giữ Expired/Cancelled; tạo Refund Pending toàn khoản thu
với ApprovedByEmployeeId/ApprovedAtUtc null và audit hệ thống. Không khôi phục món, không cộng ví, không
tự gửi hoàn. API duyệt/gửi hoàn thuộc S3-K-1/S3-M-2; TopUp và nghiệm thu sandbox thật thuộc S2-M-3.
Receipt đã lưu mà settlement lỗi được worker/callback retry phục hồi; không yêu cầu provider thu lại.
Đơn lịch sử không có ReservedUntilUtc tiếp tục theo adapter cũ, không bị suy diễn thành reservation mới.

Migration mới `20261120081752_AddZaloPayOrderReservations` thêm hạn giữ chỗ và cột duyệt hoàn nullable;
giữ dữ liệu lịch sử, model 42 bảng/20 migration trên nền 35 bảng. Down bị chặn khi đã có lịch sử mới.
Chỉ áp migration vào DB triển khai sau khi Trưởng nhóm xem xét; bộ kiểm tra tự tạo/dọn DB thử riêng:

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
dotnet build Backend/tests/CyberManagement.API.Checks --no-restore -m:1 -p:UseSharedCompilation=false
dotnet run --no-build --project Backend/tests/CyberManagement.API.Checks -- --order-zalopay-only
dotnet run --no-build --project Backend/tests/CyberManagement.API.Checks -- --orders-only
dotnet run --no-build --project Backend/tests/CyberManagement.API.Checks -- --gateway-only
```

Suite mới dùng gateway fixture và SQL thật: xác minh deadline, giữ/trả tồn/lượt, retry, sai số tiền,
callback không hợp lệ, Failed→Succeeded qua Query, thu muộn, rollback, worker startup và cạnh tranh.
Đây chưa phải bằng chứng gọi/thanh toán ZaloPay sandbox chính thức hoặc hai máy LAN.

## SCRUM-22: adapter gateway và callback

[Hợp đồng gateway](docs/007-zalopay-gateway-callbacks.md) mô tả API TopUp/Order, intent/receipt,
HMAC/callback/Query, cấu hình secret và cách phân biệt fixture với gọi sandbox thật.
Create lưu ID/số tiền trước HTTP; callback/Query ghi receipt chống lặp. S2-K-2 bổ sung điểm nối Order
có giữ chỗ ở trên; cộng ví TopUp và nghiệm thu provider thật thuộc S2-M-3; luồng tiền mặt SCRUM-21 giữ nguyên.

Từ repository root, chạy `.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --zalopay-gateway-checks`;
chế độ SQL `--gateway-only` yêu cầu `AUTH_CHECKS_SQL_CONNECTION`
và tạo/dọn DB thử riêng. Chi tiết các lệnh nằm trong hợp đồng; không ghi keys hoặc URL token vào log.

## SCRUM-21: nạp tiền mặt và tiền tặng

Khách chọn tám mức nạp tại `/client/wallet`; admin có `wallet.topup` thu đủ tiền mặt rồi duyệt tại
`/admin/topups`. Server lưu riêng Amount/BonusAmount/TotalAmount, cộng tổng bằng một ledger.
Mỗi khách chỉ có một Pending, key/retry/duyệt đồng thời không cộng ví lần nữa. Chi tiết API, bảng tiền tặng,
source/actor/refund, migration và điểm nối các module: [hợp đồng ví](docs/003-customer-wallet-contract.md).

Từ repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-counter-topup.ps1
```

Script dùng DB riêng, API 5094/frontend 5176 và giữ dữ liệu demo. Tài khoản fixture và thao tác thử ở
[mục 7 hợp đồng ví](docs/003-customer-wallet-contract.md#71-demo-nạp-tiền-mặt-trên-db-riêng).
Kiểm tra SQL không thay DB demo; mỗi runner tạo và dọn DB ngẫu nhiên riêng:

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=127.0.0.1\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --wallet-only
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --wallet-migration-checks
Remove-Item Env:AUTH_CHECKS_SQL_CONNECTION
```

Writer/money checks yêu cầu SQL thật; InMemory bỏ qua ca ghi tiền. Đây là hướng dẫn chạy, không phải
kết quả pass. Realtime hai máy LAN và quyết định duyệt/Done cần bằng chứng và Trưởng nhóm xác nhận.



## SCRUM-17: audit thay đổi nhân viên

Các thao tác tạo/sửa/khóa/mở khóa/đổi mật khẩu ghi `AuditLogs` cùng transaction với
Employee. `EmployeeId` trong audit là actor lấy từ JWT; `EntityType=Employee`,
`EntityId` là nhân viên bị thay đổi, `CreatedAt` là thời gian UTC server.
`Action` lần lượt là `Created`, `Updated` (gồm đổi role), `Locked`, `Unlocked`,
`PasswordChanged`. Không ghi request, mật khẩu hoặc hash vào audit.
Tạo mới lấy ID do SQL sinh trong cùng transaction; lỗi ghi audit rollback cả nhân viên.
Audit dùng bảng `AuditLogs` hiện có.

PUT `/api/employees/{id}` bắt buộc `expectedVersion` là token Base64 8 byte lấy
từ `version` trong GET/list/create/update. Thiếu/sai token trả 400; token cũ hoặc
cập nhật cạnh tranh trả 409 ProblemDetails với `VersionConflict`, không đổi nhân viên
và không thêm audit. Client phải tải lại rồi mới gửi chỉnh sửa với token mới;
không tự retry bằng version mới trên dữ liệu form cũ.

Migration `AddEmployeeRowVersion` thêm `Employees.Version` kiểu SQL Server
`rowversion NOT NULL`; SQL tự cấp token cho bản ghi hiện có và sau mỗi UPDATE,
kể cả khóa/mở khóa/đổi mật khẩu. Áp migration theo quy trình EF bên dưới trước
khi chạy API mới; không sửa migration đã áp, không cần reset dữ liệu.
InMemory không mô phỏng bộ sinh rowversion; kiểm tra version cạnh tranh cần SQL.

Tạo nhân viên (`password`) và đổi mật khẩu (`newPassword`) được kiểm tra tại
Application service: 12–72 ký tự, ít nhất một chữ và một số. Đổi mật khẩu yêu cầu
`currentPassword` đúng, `newPassword` khác mật khẩu cũ và `confirmNewPassword`
khớp chính xác (phân biệt hoa/thường, không trim mật khẩu).
Vi phạm trả 400 trước khi hash/lưu; không tạo Employee, không đổi hash/version
và không thêm audit. Policy này không thay đổi đăng nhập, tài khoản seed hoặc khách hàng.
Request tạo nhân viên giữ trường `password`; confirmation chỉ bắt buộc ở đổi mật khẩu.

GET list/detail nhân viên yêu cầu `employee.view`; tạo/sửa/khóa/mở khóa yêu cầu
`employee.manage`. Không còn điều kiện Admin chung cho controller: theo catalog,
Manager được xem nhưng không được quản lý.

Controller nhân viên và catalog role còn yêu cầu policy `ActiveAccount`: mỗi request
đọc `Employees.IsActive` từ DB; role Admin trong JWT đã cấp không bỏ qua kiểm tra này.
Admin bị khóa dùng token cũ vẫn nhận 403 khi đọc, tạo/sửa/khóa hoặc tự mở khóa,
kể cả JWT chưa hết hạn; request bị chặn không đổi Employee/hash/version hay audit.
Một Admin khác đang hoạt động phải mở khóa. Khi được mở khóa, token cũ còn hạn
có thể dùng lại theo trạng thái DB; đây không phải cơ chế thu hồi JWT.

`POST /api/auth/change-password` dành cho năm role nhân viên đang hoạt động,
không yêu cầu `employee.view/manage`. ID đích và actor đều lấy từ `sub` của JWT;
token Customer bị từ chối kể cả khi CustomerId trùng EmployeeId. Sai mật khẩu hiện tại
trả 400; chưa đăng nhập trả 401; không phải nhân viên hoặc bị vô hiệu hóa trả 403.
Route cũ `/api/employees/{id}/change-password` giữ làm alias chỉ cho chính chủ:
khác ID JWT luôn 403, kể cả Admin; đây không phải thao tác reset mật khẩu quản trị.
Đổi thành công trả 204, ghi một audit với actor bằng đối tượng, không thu hồi JWT.
UI nhân viên có nút đổi mật khẩu riêng ở sidebar, không phụ thuộc quyền xem nhân viên.

Chạy kiểm tra HTTP/persistence riêng:

```powershell
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --employees-only
```

InMemory kiểm tra nội dung audit và request bị từ chối, không chứng minh rollback.
Đặt `AUTH_CHECKS_SQL_CONNECTION` như phần kiểm tra SQL bên trên để chạy thêm các ca
cố ý làm audit thất bại cho cả năm thao tác, PUT stale và hai PUT cùng version
(một 200, một 409), và policy mật khẩu (thiếu/yếu/biên 12–72 ký tự/xác nhận/tái sử dụng).
Harness tạo và dọn database ngẫu nhiên
riêng, không sửa database được chỉ định trong connection string.

## Build từ repository root

```powershell
.\scripts\dotnet-local.cmd build Backend\CyberManagement.slnx
```

Cần .NET 10 SDK; `global.json` chọn bản ổn định. Wrapper tìm SDK portable ở `.tools/` nếu có rồi dùng bản đã cài. Tên thư mục chuẩn là `Backend` (B hoa). `bin/obj`, `.tools/` và override development là dữ liệu cục bộ, không đưa lên Git.

## Cấu hình DB mới và secret

`ConnectionStrings:DefaultConnection` phải trỏ đúng server/DB của môi trường đang chạy; file chung hiện có giá trị cục bộ từ dev. Dùng cấu hình Development, User Secrets hoặc biến môi trường để ghi đè và cấp JWT signing key riêng. `appsettings.Development.json` nếu dùng chỉ là file local được ignore; không đặt signing key dùng chung trong repo.

Ví dụ với SQL Server cục bộ, dùng **tên DB mới của bạn**, từ repository root:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = 'Server=localhost;Database=CyberManagement_Dev;Trusted_Connection=True;TrustServerCertificate=True'
```

Đặt key riêng đủ ít nhất 32 byte bằng .NET User Secrets:

```powershell
.\scripts\dotnet-local.cmd user-secrets set 'Authentication:Jwt:SigningKey' '<your-random-secret-at-least-32-bytes>' --project Backend\src\CyberManagement.API
```

Cũng có thể cấp `Authentication__Jwt__SigningKey` từ môi trường/secret manager. Giá trị signing key và mật khẩu seed từng được commit phải được coi là đã lộ: tạo key/mật khẩu mới và thay chúng ở mọi môi trường hoặc DB nơi đã dùng. Thay file cấu hình không xóa các giá trị khỏi lịch sử Git; đổi signing key sẽ làm token cũ không còn hợp lệ.

Seed tài khoản Development yêu cầu cấu hình đủ cả năm `SeedAccounts:<Role>:Password` (ít nhất 12 ký tự mỗi mật khẩu) hoặc không cấu hình account seed nào. Dùng mật khẩu riêng, mạnh cho từng role:

```powershell
.\scripts\dotnet-local.cmd user-secrets set 'SeedAccounts:Admin:Password' '<unique-password-12+-chars>' --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set 'SeedAccounts:Manager:Password' '<unique-password-12+-chars>' --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set 'SeedAccounts:Cashier:Password' '<unique-password-12+-chars>' --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set 'SeedAccounts:Waiter:Password' '<unique-password-12+-chars>' --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set 'SeedAccounts:Technician:Password' '<unique-password-12+-chars>' --project Backend\src\CyberManagement.API
```

Môi trường có thể dùng `SeedAccounts__<Role>__Password` thay cho User Secrets. Seeder chỉ tạo tài khoản còn thiếu; thay mật khẩu trong cấu hình không đổi mật khẩu tài khoản seed đã tồn tại, nên các tài khoản đó cần được reset riêng qua quy trình được phép. Xem thêm [các lệnh seed](docs/001-monorepo.md). Role/permission vẫn được đồng bộ khi seed mà không tạo account mẫu.

## Chạy API

```powershell
.\scripts\dotnet-local.cmd run --project Backend\src\CyberManagement.API --no-launch-profile --urls http://127.0.0.1:5088
```

Mặc định `Database:InitializeOnStartup=true`: API áp migration và seed vào DB đã cấu hình khi khởi động. Kiểm tra đúng server/tên DB mới trước khi chạy. `/health` là liveness, không chứng minh kết nối SQL; Development có Swagger tại `/swagger` và OpenAPI `/openapi/v1.json`.

Để kiểm tra host mà không migrate/seed, đặt `Database__InitializeOnStartup=false`; vẫn cần connection string hợp lệ về cú pháp và signing key. Trạng thái flag này không tự chứng minh DB đã sẵn sàng.

## EF từ repository root

Cài CLI đúng phiên bản package của backend nếu máy chưa có:

```powershell
.\scripts\dotnet-local.cmd tool install dotnet-ef --version 10.0.14 --tool-path .tools\dotnet-tools
.\scripts\ef-local.cmd migrations list --no-connect --project Backend\src\CyberManagement.Infrastructure --startup-project Backend\src\CyberManagement.API
.\scripts\ef-local.cmd migrations has-pending-model-changes --project Backend\src\CyberManagement.Infrastructure --startup-project Backend\src\CyberManagement.API
```

Factory design-time đọc **`ConnectionStrings__DefaultConnection`**. Khi không có biến này, nó dùng fallback cục bộ cổng 1 để xây model/sinh SQL offline; không đọc key JWT hay phụ thuộc thư mục đang chạy. Lệnh cần truy cập SQL phải cấp biến môi trường connection string đúng DB mới, kể cả khi API dùng User Secrets.

```powershell
.\scripts\ef-local.cmd database update --project Backend\src\CyberManagement.Infrastructure --startup-project Backend\src\CyberManagement.API
```

Đây là chuỗi migration cho **DB mới 35 bảng**, không phải đường nâng cấp DB CyberCafe 19 bảng. Giữ DB cũ riêng nếu có; không reset/xóa/chuyển dữ liệu cũ trong đợt sửa này. Khi Task sau thay schema, owner phối hợp Trường rồi thêm migration mới vào Infrastructure; không sửa lịch sử đã áp. Bản SQL/DBML bổ sung phải được xuất/đối chiếu từ schema này.

## Kiểm tra auth và seeder

Mặc định không cần SQL Server:

```powershell
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks
```

Chế độ SQL dùng connection string để lấy server/auth; chương trình luôn thay database bằng tên `CyberManagement_AuthChecks_<guid>` mới, từ chối dùng DB trùng, áp migrations, chạy cùng bộ kiểm tra và dọn đúng DB thử cả khi test thất bại. Tài khoản SQL cần quyền tạo/xóa DB thử:

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks
Remove-Item Env:AUTH_CHECKS_SQL_CONNECTION
```

Test gồm login đúng/sai/khóa, quyền nhân viên/khách, JWT sai chữ ký/issuer/audience/hết hạn, seed lặp và giữ permission của role ngoài catalog. Key/password trong project checks chỉ phục vụ TestServer; không phải cấu hình để chạy API. Logout stateless giữ token hợp lệ tới lúc hết hạn theo contract đã có.

Kết quả review/bàn giao mới gửi trong chat; chỉ tạo file báo cáo khi được yêu cầu. [Quy trình nhóm](../planning/team-workflow.md) quy định Trưởng nhóm review rồi mới merge `dev`.

## SCRUM-13: schema contract và luồng đọc kho

Sau bốn migration nền, SCRUM-13 bổ sung `20261107071954_IntegrateInventoryInvoiceVoucherContracts`: 38 bảng theo contract SCRUM-12; không sửa migration đã áp. Migration mới dừng nếu dữ liệu lịch sử cần đối soát hoặc tiền có phần lẻ, không tự reset/backfill giả.
GET `/api/admin/inventory` đọc Products bằng JWT + `stockreceipt.view`.
Seed test nằm trong `src/CyberManagement.Infrastructure/DataTest/InventoryReadSeed.sql`.
SQL/DBML được xuất từ migrations/model hiện tại ở [database](database/).
Hướng dẫn DB thử, seed, đăng nhập, màn hình và kiểm thử: [SCRUM-13](../docs/scrum-13-inventory-setup.md).

## SCRUM-24 bước 2: schema phiên và khóa quyết toán

`20261114104346_PrepareSessionBilling` bổ sung snapshot giá/actor, khóa mở/đóng/thu, liên kết ledger và unique slot phiên chưa đóng theo máy/khách; giữ 38 bảng tại baseline bước 2. Metadata lịch sử giữ null, không backfill giá hoặc nhân viên giả. Migration dừng nếu có phiên chưa đóng trùng hoặc khoản thu trùng mốc; downgrade dừng khi đã có metadata tiền mới. API phiên/thu tiền hiện đã triển khai ở mục SCRUM-24 phía trên; không tự áp migration lên DB chung.

Kiểm tra schema offline, không cần connection string và không mở kết nối SQL:

```powershell
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --session-schema
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.Inventory.Checks -- --check-schema
```

Đối chiếu trường/ràng buộc và giới hạn tích hợp tại [contract máy/phiên](docs/002-computer-session-contract.md). Cần phê duyệt DB thử cụ thể trước khi áp migrations/chạy ca SQL; kết quả offline/InMemory không thay thế kiểm chứng SQL Server hoặc hai máy LAN.

## S1-K-1 / SCRUM-10: danh mục, sản phẩm và menu

Module dùng `Categories`/`Products` và DbContext CyberManagement hiện có, bao gồm migration
SCRUM-13 đã có trong base. Task này không tạo/sửa migration, không ghi tồn qua API danh mục.

| Route | Quyền | Kết quả |
| --- | --- | --- |
| GET `/api/admin/categories` | Staff + `product.view` | Mảng `{id, name, isActive}` |
| GET `/api/admin/products` | Staff + `product.view` | Mảng `{id, name, categoryId, currentPrice, stockQuantity, isActive}` |
| POST `/api/admin/categories` | Staff + `product.manage` | Tạo danh mục, 201 |
| PUT `/api/admin/categories/{id}` | Staff + `product.manage` | Sửa tên/trạng thái, 200 |
| DELETE `/api/admin/categories/{id}` | Staff + `product.manage` | Ngừng dùng, 204; giữ bản ghi và quan hệ |
| POST `/api/admin/products` | Staff + `product.manage` | Tạo sản phẩm tồn 0, 201 |
| PUT `/api/admin/products/{id}` | Staff + `product.manage` | Sửa tên/danh mục/giá/trạng thái, 200; giữ tồn |
| DELETE `/api/admin/products/{id}` | Staff + `product.manage` | Ngừng bán, 204; giữ lịch sử |
| GET `/api/menu` | Customer JWT | `{categories: [...], products: [...]}` chỉ gồm danh mục và sản phẩm đang hoạt động |

POST/PUT yêu cầu đủ các trường; trường ngoài DTO (kể cả tồn/tổng tiền) bị từ chối 400.
Body danh mục: `{"name":"Đồ ăn","isActive":true}`.
Body sản phẩm: `{"name":"Mì bò","categoryId":1,"currentPrice":30000,"isActive":true}`.
Tên sau trim dài 1–150 ký tự, giá nguyên VND từ 0 đến 999.999.999. Danh mục phải còn hoạt động;
không tồn tại/ngừng dùng trả 409. ID không tồn tại khi sửa/ngừng dùng trả 404; ID không dương trả 400.
Thiếu đăng nhập trả 401; sai quyền/loại tài khoản trả 403. Quyền mặc định: Admin/Manager quản lý,
Cashier/Waiter đọc, Technician không đọc danh mục. PUT có thể kích hoạt lại bản ghi đã ngừng dùng.

`Products.Stock` là tồn khả dụng đã do SQL ghi nhận; menu vẫn hiển thị món hết hàng với nút thêm
bị khóa, gợi ý và giỏ loại món hết tồn/ngừng bán/danh mục ngừng dùng. Không trừ tồn lần nữa từ đơn demo.
Sản phẩm mới chưa có hàng vẫn xuất hiện trên menu; nhập/điều chỉnh tồn thuộc task kho.

Admin `/admin/products`, phần món ở Home, `/client/ordering`, vòng quay và giỏ dùng API này.
Có tìm/lọc, tải lại và tải lại khi cửa sổ nhận focus; lỗi/response sai không trả dữ liệu demo.
Giỏ chỉ lưu lựa chọn tạm trong màn hình; reload toàn trang làm trống giỏ. Lịch sử demo còn được gắn nhãn riêng.
Đường đặt ví/tiền mặt demo đã được gỡ khỏi menu SQL: nút gửi đơn chưa khả dụng cho đến khi
task checkout triển khai; không dùng ProductId thật để tạo đơn/trừ tiền localStorage.

### SCRUM-34 — ảnh sản phẩm

Migration mới `20261117130111_AddProductImageUrl` thêm `Products.ImageUrl` nullable `nvarchar(500)`;
không sửa migration cũ. GET sản phẩm/menu trả thêm `imageUrl`. POST/PUT nhận trường ảnh tùy chọn:

```json
{"name":"Mì xào bò","categoryId":1,"currentPrice":32000,"isActive":true,"imageUrl":"/food/mi-xao-bo-v1.640.jpg"}
```

Ảnh cho phép đường dẫn từ gốc frontend (`/food/…`) hoặc URL HTTP/HTTPS không chứa thông tin đăng nhập,
tối đa 500 ký tự sau trim; từ chối URL kiểu `javascript:`, `data:`, `file:`, đường dẫn `//`, ký tự điều khiển và dấu gạch chéo ngược.
PUT không gửi `imageUrl` giữ nguyên ảnh cũ; gửi `null`, chuỗi trống hoặc toàn khoảng trắng xóa ảnh.
Thay ảnh không ghi tồn hoặc giá lịch sử. Form admin có trường đường dẫn ảnh không bắt buộc và thumbnail.

[Menu đã chốt](../docs/nexora-menu.md) và [bảng URL ảnh](../docs/nexora-menu-assets.json) phục vụ đối chiếu
sản phẩm SQL; chúng không phải nguồn sản phẩm thay API. Backend không tự tải hoặc upload ảnh;
đường dẫn `/food/…` được frontend phục vụ. Áp migration trên DB đúng đích theo quy trình cấu hình ở trên.

### Nạp menu NEXORA vào Development

Ngày 17/11/2026, nhánh SCRUM-34 đã đồng bộ `origin/dev` tại `490303a` (21 commit mới), giữ phần ảnh/menu local. API/web dùng DB Development đã cập nhật schema; chức năng nạp tại quầy từ SCRUM-21 hiện có tại `/client/wallet` và `/admin/topups`. Đăng nhập lại sau cập nhật để nhận phiên/quyền mới.

Theo yêu cầu ngày 17/11/2026, đã tạo DB **`localhost / CyberManagement_Dev`**, áp đủ 15 migration
và nạp **7 danh mục, 62 sản phẩm** cùng giá/ảnh theo menu đã chốt. Tất cả món mới có tồn bằng 0;
nhập/điều chỉnh tồn vẫn thuộc nghiệp vụ kho. Combo và món thêm là các dòng danh mục;
script này chưa triển khai cấu thành combo, trừ tồn thành phần hay lựa chọn cấp cay.

Cấu hình máy hiện tại nằm trong `src/CyberManagement.API/appsettings.Development.json` (được Git ignore).
File chứa connection string Windows Authentication, signing key riêng và mật khẩu ngẫu nhiên cho năm
tài khoản Development do seeder hiện có tạo. Đăng nhập admin bằng `admin`; lấy mật khẩu tại
`SeedAccounts:Admin:Password` trong file local, không copy file hoặc các secret lên Git.

Script [NexoraMenuSeed.sql](database/NexoraMenuSeed.sql) chạy thủ công sau migration;
không được gọi tự động trong API startup. Từ repo root:

```powershell
$env:ConnectionStrings__DefaultConnection = 'Server=localhost;Database=CyberManagement_Dev;Integrated Security=True;TrustServerCertificate=True'
.\scripts\ef-local.cmd database update --project Backend\src\CyberManagement.Infrastructure --startup-project Backend\src\CyberManagement.API
sqlcmd -S localhost -E -C -d CyberManagement_Dev -b -f 65001 -i Backend/database/NexoraMenuSeed.sql
```

Script chỉ nhận `CyberManagement_Dev` hoặc DB thử riêng `CyberManagement_AuthChecks_*`, kiểm tra migration
ảnh đã áp, dừng nếu tên bị trùng/mapping danh mục mơ hồ. Chạy lại chỉ thêm dòng thiếu, giữ nguyên ID,
giá, ảnh, trạng thái và tồn đã sửa; không xóa dữ liệu ngoài danh sách. Giá/ảnh của sản phẩm đã có cần
được cập nhật qua form quản lý nếu muốn thay đổi. Bộ ảnh không thay nguồn dữ liệu API.

Kiểm tra seed bằng SQL Server trong DB thử riêng do harness tự tạo và dọn:

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --menu-seed-only
```
Checkout tương lai phải lấy lại giá/tồn tại server theo [contract đơn](docs/004-order-checkout-contract.md).
Không có event SignalR mới trong task catalog.

Kiểm tra từ repo root (SQL checks luôn tạo và tự dọn DB ngẫu nhiên riêng; không áp vào DB ứng dụng):

```powershell
.\scripts\dotnet-local.cmd build Backend\CyberManagement.slnx -m:1
.\scripts\npm-local.cmd --prefix frontend run build
.\scripts\npm-local.cmd --prefix frontend run test:catalog
.\scripts\npm-local.cmd --prefix frontend run test:frontend:render
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks --no-build -- --catalog-only
.\scripts\npm-local.cmd --prefix frontend run test:catalog:sql
Remove-Item Env:AUTH_CHECKS_SQL_CONNECTION
```

`--catalog-only` chạy auth/seed + catalog, tách các ca máy tính ngoài phạm vi task. Không có flag này,
API.Checks vẫn chạy cả máy tính. Browser SQL suite cần Chrome/Edge, có thể cấu hình `CHROME_PATH`;
CRUD/auth/menu dùng host SQL thật, riêng loading/empty/error được tiêm response để kiểm tra giao diện.

## SCRUM-5: kiểm tra khách hàng và ví

Chạy riêng auth/seed và hồ sơ/ví khách trên cùng cơ chế DB thử:

```powershell
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks -- --customer-only
```

`--customer-only` tách các ca khách hàng khỏi máy tính/realtime/catalog; `--catalog-only` giữ phạm vi auth/seed
và catalog như trước. Không truyền flag thì chạy máy tính, realtime, catalog và khách hàng; lỗi của suite đầy đủ
vẫn được trả về, không được coi kết quả focused là toàn bộ suite pass. Dùng `AUTH_CHECKS_SQL_CONNECTION`
như hướng dẫn trên để chạy lại cùng các ca khách hàng với SQL Server thử riêng.

## S1-M-2: ZaloPay sandbox

S1-M-2 có [contract ZaloPay sandbox](docs/005-zalopay-sandbox-contract.md), validation cấu hình server và
HMAC create/query/callback. Khóa dùng User Secrets/environment; tham khảo tên biến tại
[zalopay-sandbox.env.example](zalopay-sandbox.env.example), file này không tự được .NET nạp.

Để chạy riêng 77 kiểm tra fixture, từ repository root:

```powershell
.\scripts\dotnet-local.cmd build Backend\tests\CyberManagement.API.Checks --artifacts-path .tools\scrum6\artifacts
.\scripts\dotnet-local.cmd .tools\scrum6\artifacts\bin\CyberManagement.API.Checks\debug\CyberManagement.API.Checks.dll --zalopay-checks
```

Probe HTTPS S1 cần `cloudflared` từ [nguồn chính thức](https://developers.cloudflare.com/tunnel/downloads/),
trên PATH hoặc ở `.tools/scrum6/cloudflared.exe`. Sau đó:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-zalopay-demo.ps1 -UseOfficialDemo
# Dừng đúng listener/tunnel S1 đã ghi nhận:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/stop-zalopay-demo.ps1
```

Khi chạy lại, dừng probe/tunnel cũ trước rồi mới start. Quick tunnel có thể hết hiệu lực;
start script sẽ cấp URL HTTPS mới, cập nhật User Secrets và kiểm tra lại Query/4 fixture HTTPS.

Script đọc merchant dùng thử đang được ZaloPay công bố, không hard-code keys; lưu vào User Secrets
API và ghi bằng chứng không chứa khóa tại `.tools/scrum6/`. Chạy bằng bộ merchant riêng thì cấu hình
các trường trong contract bằng User Secrets, bật `Enabled=true`, rồi chạy start script không có
`-UseOfficialDemo`. Script chỉ cập nhật CallbackUrl theo tunnel vừa được cấp, giữ nguyên keys của bạn;
nếu cấu hình chưa bật hoặc không hợp lệ thì dừng và không báo HTTPS đã được xác minh.
Probe chỉ kiểm tra HTTPS/chữ ký, không có SQL/ghi tiền hoặc acknowledgment thanh toán thành công.
`Enabled=true` chỉ là cờ cấu hình, không xác nhận provider đã chấp nhận khóa.
Ngày 09/11/2026 Query sandbox bằng AppId 554/Key1 dùng thử đã đạt controls chữ ký đúng/sai
(`2/-101` và `2/-402`), gỡ blocker kết nối trước đó. Xem phạm vi và bằng chứng trong contract;
Create, callback từ khoản thanh toán thật và ghi tiền vẫn thuộc luồng tích hợp S2.

## Tích hợp ZaloPay SCRUM-23

[Atomic ví/ledger, bridge Order, API, migration và cách kiểm tra](docs/008-zalopay-wallet-order-integration.md).
Chạy `--settlement-only` với AUTH_CHECKS_SQL_CONNECTION để kiểm tra SQL/realtime tập trung;
không truyền flag vẫn chạy suite tổng. Provider trong SQL checks là fixture nội bộ.
Demo Sandbox riêng dùng `scripts/start-zalopay-integration.ps1`; còn chờ thanh toán lại trên bản S23.

## Hóa đơn SCRUM-31

[API, phát hành/in và điểm gọi transaction](docs/invoice-api.md).

## SCRUM-33: doanh thu và đối soát

API, quyền, nguồn tính tiền và cách chạy kiểm tra nằm trong [hướng dẫn doanh thu](docs/revenue-api.md).
