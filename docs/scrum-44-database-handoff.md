# SCRUM-44 — Bàn giao ERD, DBML/SQL, Gói Seed và Hướng dẫn Dựng / Reset DB Thử

**Task:** `S3-T-2 — Finalize-Revenue-Database-Handoff` (Jira `SCRUM-44`)
**Owner:** Trường · **Reviewer:** Trưởng nhóm (Khang)
**Ngày cập nhật:** 08/12/2026 · **Nền schema hiện hành:** **45 bảng nghiệp vụ** / **29 EF migrations** (tới `20261205182443_AddPromotionConcurrencyVersion` trên nhánh `SCRUM-44` đồng bộ `dev` tại `2419fef`, đã tích hợp `SCRUM-35`).

> **Lưu ý Giai đoạn 2:** Đã tích hợp và đồng bộ xong 2 migration mới từ `SCRUM-35`. Khi `SCRUM-39` được merge vào `dev` (nếu phát sinh migration), chỉ cần kéo `dev`, chạy lại `--export-schema` / `--check-schema` và `--database-handoff-checks` một lượt chốt trước khi Trưởng nhóm duyệt Done.

---

## 1. Danh mục thành phần bàn giao

| Thành phần | Đường dẫn trong repo | Vai trò & Trạng thái kiểm chứng |
| --- | --- | --- |
| Lịch sử migration chính (EF Core) | `Backend/src/CyberManagement.Infrastructure/Migrations/` | **Nguồn chuẩn duy nhất** — 29 migrations, 0 pending model changes (`--session-schema` 17/17 PASS). |
| Schema mô tả DBML | [Backend/database/schema.dbml](../Backend/database/schema.dbml) | Khớp **100% 45/45 bảng và 100% cột** với EF `IDesignTimeModel` (được xuất bởi `SchemaExport` và xác minh bằng `--check-schema` + `--database-handoff-checks`). |
| Script SQL đầy đủ (idempotent) | [Backend/database/CyberManagement.sql](../Backend/database/CyberManagement.sql) | Áp đủ 29 migrations đúng thứ tự; `SchemaExport` tự bọc các câu `UPDATE` cùng batch với `ALTER TABLE ADD` (`20261114112818_CounterTopUpBonuses`, `20261205151719_AddTournamentCancellation`) trong `EXEC(N'...')` và kiểm chứng chạy sạch trên DB SQL Server rỗng mới (45 bảng, 29 rows `__EFMigrationsHistory`). |
| Seed menu NEXORA chính thức | [Backend/database/NexoraMenuSeed.sql](../Backend/database/NexoraMenuSeed.sql) | Nạp 7 danh mục & 62 món chuẩn ảnh/giá (`Stock = 0`); hỗ trợ `CyberManagement_Dev`, `CyberManagement_Trial*`, `CyberManagement_AuthChecks_*`; idempotent (chạy lặp thêm 0 dòng, giữ nguyên sửa đổi về sau). |
| Seed dữ liệu demo DB thử | [Backend/database/DemoTrialSeed.sql](../Backend/database/DemoTrialSeed.sql) | **Chỉ chạy trên `CyberManagement_Trial*` / `CyberManagement_AuthChecks_*`** (tự chặn trên `CyberManagement_Dev` và DB chung). Nạp idempotent 2 phòng, 2 loại máy, 6 máy, 1 nhà cung cấp, 2 voucher hoạt động (`NEXORA10K`, `NEXORA10P`) và nhập kho khởi tạo `+20` cho 6 món tiêu biểu (`InventoryTransactions.Type = 'Receive'`). Không tạo hóa đơn/Payment/ledger giả. |
| Seed đăng ký giải đấu mẫu | [Backend/database/seed/tournament-registrations-seed.csv](../Backend/database/seed/tournament-registrations-seed.csv) | Dữ liệu đầu vào kiểm thử giải đấu / chia đội ML. |
| Seed tài khoản & quyền (ứng dụng) | `IdentitySeeder` (`Backend/src/CyberManagement.Application/Services/IdentitySeeder.cs`) | Tạo idempotent 5 vai trò (`Admin`, `Manager`, `Cashier`, `Waiter`, `Technician`), toàn bộ catalog quyền và 5 tài khoản nhân viên với mật khẩu cấu hình qua biến môi trường / User Secrets (không hardcode mật khẩu trong Git). |
| Bảng nguồn số liệu & đối soát | [docs/scrum-44-revenue-reconciliation-handoff.md](scrum-44-revenue-reconciliation-handoff.md) | Bảng giải thích chỉ tiêu doanh thu/giảm/hoàn/nạp ví/tồn kho cho demo & xác nhận owner. |

---

## 2. Sơ đồ ERD tổng quan (45 bảng nghiệp vụ — khớp `schema.dbml` & EF Migrations)

> **Quy tắc định danh:** `Employees.EmployeeId` (nhân viên) và `Customers.CustomerId` (khách hàng) kiểu `int`, không có bảng Account chung. Chi tiết kiểu cột, CHECK constraint và filtered unique index xem tại [schema.dbml](../Backend/database/schema.dbml).

### 2.1. Định danh, Quyền, Khách hàng, Ví & ZaloPay (11 bảng)

```mermaid
erDiagram
    Roles ||--o{ RolePermissions : has
    Permissions ||--o{ RolePermissions : granted_by
    Roles ||--o{ Employees : assigned_to
    Employees ||--o{ Shifts : works
    Employees ||--o{ AuditLogs : records
    Customers ||--o{ CustomerStatusHistory : tracks
    Employees ||--o{ CustomerStatusHistory : changes
    Customers ||--o{ WalletTransactions : owns
    WalletTransactions ||--o{ WalletTransactions : original_debit
    Employees ||--o{ WalletTransactions : actor
    Customers ||--o{ CounterTopUpRequests : requests
    Employees ||--o{ CounterTopUpRequests : approves
    WalletTransactions ||--o| CounterTopUpRequests : credits
    Customers ||--o{ ZaloPayIntents : initiates
    WalletTransactions ||--o| ZaloPayIntents : topup_ledger
    Orders ||--o{ ZaloPayIntents : order_intent
    Payments ||--o{ ZaloPayIntents : settles
```

### 2.2. Máy tính, Bảo trì, Phiên chơi & Tính tiền giờ (6 bảng)

```mermaid
erDiagram
    ComputerRooms ||--o{ Computers : contains
    ComputerTypes ||--o{ Computers : classifies
    Computers ||--o{ ComputerMaintenance : maintains
    Employees ||--o{ ComputerMaintenance : performs
    Computers ||--o{ GamingSessions : hosts
    Customers ||--o{ GamingSessions : plays
    Employees ||--o{ GamingSessions : opens_or_closes
    Invoices ||--o| GamingSessions : closing_invoice
    GamingSessions ||--o{ SessionCharges : bills
    WalletTransactions ||--o| SessionCharges : debits
```

### 2.3. Danh mục, Kho, Đơn món, Hủy đơn, Voucher, Thanh toán & Hóa đơn (20 bảng)

```mermaid
erDiagram
    Categories ||--o{ Products : groups
    Suppliers ||--o{ StockReceipts : supplies
    Employees ||--o{ StockReceipts : receives
    StockReceipts ||--o{ StockReceiptDetails : items
    Products ||--o{ StockReceiptDetails : stocked
    Products ||--o{ InventoryTransactions : moves
    StockReceipts ||--o{ InventoryTransactions : receipt_ref
    Orders ||--o{ InventoryTransactions : order_ref
    OrderDetails ||--o{ InventoryTransactions : line_ref
    Employees ||--o{ InventoryTransactions : actor

    Customers ||--o{ Orders : places
    GamingSessions ||--o{ Orders : during
    Employees ||--o{ Orders : handles
    Orders ||--o{ OrderDetails : contains
    Products ||--o{ OrderDetails : ordered
    Orders ||--o{ OrderStatusHistory : history
    Orders ||--o{ OrderOperations : idempotency
    Orders ||--o{ OrderCancellationRequests : cancel_requests
    OrderCancellationRequests ||--o{ OrderCancellationRequestItems : targets
    OrderDetails ||--o{ OrderCancellationRequestItems : line

    Promotions ||--o{ PromotionUsages : used_in
    Orders ||--o| PromotionUsages : applies
    Customers ||--o{ PromotionUsages : redeems

    Orders ||--o{ Payments : paid_or_refunded
    OrderDetails ||--o{ Payments : line_refund
    SessionCharges ||--o{ Payments : session_payment
    WalletTransactions ||--o| Payments : wallet_mirror
    Payments ||--o{ Payments : refund_or_replacement
    Payments ||--o{ RefundAttempts : gateway_attempts

    Customers ||--o{ Invoices : billed_to
    GamingSessions ||--o{ Invoices : session_bill
    Employees ||--o{ Invoices : issued_by
    Invoices ||--o{ InvoiceOrders : links_order
    Orders ||--o| InvoiceOrders : billed_once
    Invoices ||--o{ InvoiceDetails : snapshot_lines
    OrderDetails ||--o| InvoiceDetails : food_line
    SessionCharges ||--o| InvoiceDetails : gaming_line
    Invoices ||--o{ Payments : attached_payments
    Invoices ||--o| InvoiceIssueRequests : idempotency_key
```

### 2.4. Giải đấu, OP.GG & Chia đội ML (8 bảng)

```mermaid
erDiagram
    Games ||--o{ GameRanks : defines
    Games ||--o{ Tournaments : hosts
    Employees ||--o{ Tournaments : creates
    Tournaments ||--o{ TournamentTransitions : transitions
    Employees ||--o{ TournamentTransitions : executes
    Tournaments ||--o{ TournamentRegistrations : registers
    Customers ||--o{ TournamentRegistrations : joins
    GameRanks ||--o{ TournamentRegistrations : rank
    WalletTransactions ||--o| TournamentRegistrations : fee_ledger
    TournamentRegistrations ||--o{ RegistrationStatsSnapshots : opgg_snapshots
    Tournaments ||--o{ Teams : forms
    Teams ||--o{ TeamMembers : roster
    TournamentRegistrations ||--o| TeamMembers : assigned
```

*(Tổng cộng `11 + 6 + 20 + 8 = 45` bảng nghiệp vụ — trùng khớp 100% danh sách bảng trong `schema.dbml`: `AuditLogs`, `Categories`, `ComputerMaintenance`, `ComputerRooms`, `Computers`, `ComputerTypes`, `CounterTopUpRequests`, `Customers`, `CustomerStatusHistory`, `Employees`, `GameRanks`, `Games`, `GamingSessions`, `InventoryTransactions`, `InvoiceDetails`, `InvoiceIssueRequests`, `InvoiceOrders`, `Invoices`, `OrderCancellationRequestItems`, `OrderCancellationRequests`, `OrderDetails`, `OrderOperations`, `Orders`, `OrderStatusHistory`, `Payments`, `Permissions`, `Products`, `Promotions`, `PromotionUsages`, `RefundAttempts`, `RegistrationStatsSnapshots`, `RolePermissions`, `Roles`, `SessionCharges`, `Shifts`, `StockReceiptDetails`, `StockReceipts`, `Suppliers`, `TeamMembers`, `Teams`, `TournamentRegistrations`, `Tournaments`, `TournamentTransitions`, `WalletTransactions`, `ZaloPayIntents`.)*

---

## 3. Thứ tự 29 EF Migrations đã tích hợp

1. `20261102065247_InitialCreate` (nền 35 bảng CyberManagement)
2. `20261102073816_CustomerPasswordAuthentication`
3. `20261102083200_RemoveCustomerLoginLockout`
4. `20261102084459_RemoveEmployeeLoginLockout`
5. `20261107071954_IntegrateInventoryInvoiceVoucherContracts`
6. `20261114071953_AddInventoryMovementOperationKey`
7. `20261114104346_PrepareSessionBilling`
8. `20261114112809_WalletLedgerCounterTopUps`
9. `20261114112818_CounterTopUpBonuses`
10. `20261114115920_AddTournamentRegistrationRiotId`
11. `20261115041906_AddTournamentConcurrencyAndCreateIdempotency`
12. `20261115113051_AddTournamentWalletSettlement`
13. `20261115115310_AddTournamentTransitionIdempotency`
14. `20261115142815_AddInvoiceIssuingSnapshots`
15. `20261115145716_TrackOrderDetailCancellation`
16. `20261115162202_ZaloPayGatewayIntents`
17. `20261117130111_AddProductImageUrl`
18. `20261118090000_ComputerSessionsBilling`
19. `20261118094500_RegistrationStatsSnapshots`
20. `20261119050701_ImplementFoodOrderCheckout`
21. `20261120081752_AddZaloPayOrderReservations`
22. `20261130095249_ZaloPayReceiptSettlement`
23. `20261202103000_AddEmployeeRowVersion`
24. `20261202103100_AddEmployeeIdempotency`
25. `20261202103200_AddEmployeeMutationIdempotency`
26. `20261203090000_ConfirmTournamentTeams`
27. `20261205105243_AddOrderCancellationRequests`
28. `20261205151719_AddTournamentCancellation`
29. `20261205182443_AddPromotionConcurrencyVersion`

---

## 4. Hướng dẫn dựng DB SQL Server thử mới từ Migrations + Seed

> **CẢNH BÁO AN TOÀN:** Luôn đặt tên DB thử bắt đầu bằng **`CyberManagement_Trial`** (ví dụ `CyberManagement_Trial` hoặc `CyberManagement_Trial_SCRUM44`). **TUYỆT ĐỐI KHÔNG** chạy lệnh drop/reset hoặc `DemoTrialSeed.sql` lên database dùng chung (như `CyberManagement_Dev`) hay database 19 bảng cũ.

### Yêu cầu môi trường
- SQL Server đang chạy (`localhost`, `SQLEXPRESS` hoặc LocalDB `(localdb)\MSSQLLocalDB`) và công cụ `sqlcmd`.
- .NET 10 SDK (theo `global.json`) và script nội bộ `.\scripts\dotnet-local.cmd`, `.\scripts\ef-local.cmd`.

### Bước 1 — Build solution & áp toàn bộ 29 EF migrations lên DB thử mới

Chạy trong PowerShell từ thư mục gốc repository:

```powershell
$TrialDb = 'CyberManagement_Trial'
$SqlServer = 'localhost'
$env:ConnectionStrings__DefaultConnection = "Server=$SqlServer;Database=$TrialDb;Integrated Security=True;TrustServerCertificate=True"

.\scripts\dotnet-local.cmd build Backend\CyberManagement.slnx
.\scripts\ef-local.cmd database update `
  --project Backend\src\CyberManagement.Infrastructure `
  --startup-project Backend\src\CyberManagement.API `
  --context ApplicationDbContext `
  --no-build
```

*(Tuỳ chọn dùng file SQL thay EF CLI: tạo trước database rỗng `CREATE DATABASE [CyberManagement_Trial];` rồi chạy `sqlcmd -S localhost -d CyberManagement_Trial -E -C -b -I -i Backend\database\CyberManagement.sql`.)*

### Bước 2 — Nạp menu NEXORA và dữ liệu demo DB thử (idempotent)

```powershell
# 1. Nạp 7 danh mục & 62 sản phẩm chuẩn NEXORA (chạy lặp an toàn)
sqlcmd -S $SqlServer -d $TrialDb -E -C -b -I -i Backend\database\NexoraMenuSeed.sql

# 2. Nạp 2 phòng, 2 loại máy, 6 máy, 1 nhà cung cấp, 2 voucher và tồn khởi tạo cho 6 món tiêu biểu
sqlcmd -S $SqlServer -d $TrialDb -E -C -b -I -i Backend\database\DemoTrialSeed.sql
```

### Bước 3 — Khởi chạy API trỏ DB thử để nạp tài khoản/quyền qua `IdentitySeeder` và kiểm tra luồng đọc

Đặt signing key và mật khẩu seed qua biến môi trường hoặc `dotnet user-secrets` (không đưa vào Git):

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = "Server=$SqlServer;Database=$TrialDb;Integrated Security=True;TrustServerCertificate=True"
$env:Authentication__Jwt__SigningKey = 'dev-trial-signing-key-at-least-32-bytes-long!'
$env:Database__InitializeOnStartup = 'true'
$env:Seed__Enabled = 'true'
$env:Seed__RolePasswords__Admin = 'TrialAdmin@2026!'
$env:Seed__RolePasswords__Manager = 'TrialManager@2026!'
$env:Seed__RolePasswords__Cashier = 'TrialCashier@2026!'
$env:Seed__RolePasswords__Waiter = 'TrialWaiter@2026!'
$env:Seed__RolePasswords__Technician = 'TrialTech@2026!'

.\scripts\dotnet-local.cmd run --project Backend\src\CyberManagement.API
```

Sau khi API khởi chạy (`http://127.0.0.1:5088`), kiểm tra nhanh các luồng đọc chính bằng tài khoản `admin` / mật khẩu vừa cấu hình:
- `GET /health`
- `POST /api/auth/login` → lấy `accessToken`
- `GET /api/admin/computers` (6 máy: `PC-01`..`PC-04`, `VIP-01`, `VIP-02`)
- `GET /api/admin/categories` (7 danh mục), `GET /api/admin/products` (62 món)
- `GET /api/admin/inventory` (62 món, 6 món có tồn `20`), `GET /api/admin/inventory/movements` (6 phiếu `Receive`)
- `GET /api/admin/vouchers` (2 voucher `NEXORA10K`, `NEXORA10P`)
- `GET /api/admin/invoices` (`[]`, không có hóa đơn giả)
- `GET /api/admin/reports` (`netRevenue = 0`, `operations.totalComputersCount = 6`, `operations.stockReceiveUnits = 120`)
- `GET /api/admin/reports/reconciliation` (`isBalanced = true`)

---

## 5. Hướng dẫn Reset DB thử an toàn (CHỈ áp dụng cho `CyberManagement_Trial*`)

> **KHÔNG CHẠY** lệnh này với tên `CyberManagement_Dev` hoặc bất kỳ database dùng chung nào. Đoạn lệnh dưới có khóa kiểm tra tên bắt buộc bắt đầu bằng `CyberManagement_Trial`.

```powershell
$TrialDb = 'CyberManagement_Trial'
$SqlServer = 'localhost'

if ($TrialDb -notmatch '^CyberManagement_Trial(_[A-Za-z0-9]+)?$') {
    throw "Tu choi reset: chi cho phep reset DB thu co ten CyberManagement_Trial hoac CyberManagement_Trial_*."
}

sqlcmd -S $SqlServer -d master -E -C -b -Q "IF DB_ID(N'$TrialDb') IS NOT NULL BEGIN ALTER DATABASE [$TrialDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$TrialDb]; END"
```

Sau khi drop xong, chạy lại **Bước 1 → Bước 2 → Bước 3** ở Mục 4 để dựng mới sạch sẽ.

---

## 6. Kết quả xác minh thực tế trên SQL Server (08/12/2026 — sau khi gộp SCRUM-35)

1. **Bộ kiểm tra tự động `--database-handoff-checks`** (`Backend/tests/CyberManagement.API.Checks/DatabaseHandoffChecks.cs`) & **`--check-schema`** (`Backend/tests/CyberManagement.Inventory.Checks/SchemaExport.cs`): **20/20 PASS** trên SQL Server `localhost`:
   - `0` pending model changes; `29` EF migrations (tới `AddPromotionConcurrencyVersion`); `45` bảng nghiệp vụ.
   - `schema.dbml` khớp **100% 45 bảng và toàn bộ cột** với EF `IDesignTimeModel` (`--check-schema` PASS).
   - `CyberManagement.sql` khớp đủ 29 migrations theo thứ tự và **thực thi thành công từ đầu** trên DB SQL Server rỗng cô lập (`45` bảng, `29` rows `__EFMigrationsHistory`).
   - DB thử dựng bằng EF migrations + chạy lặp 2 lần `IdentitySeeder`, `NexoraMenuSeed.sql`, `DemoTrialSeed.sql`: hoàn toàn idempotent (0 trùng lặp).
   - Toàn bộ luồng đăng nhập (`login`) và 9 luồng đọc API (`computers`, `categories`, `products`, `inventory`, `inventory/movements`, `vouchers`, `invoices`, `reports`, `reports/reconciliation`) đều trả `200 OK`, dữ liệu khớp seed và `isBalanced = true`.
2. **Thử nghiệm CLI thực tế với `CyberManagement_Trial_SCRUM44`:**
   - `ef-local.cmd database update`: áp đủ migrations thành công.
   - `sqlcmd -i NexoraMenuSeed.sql` (2 lần): lần 1 thêm `7` danh mục / `62` sản phẩm; lần 2 thêm `0` / `0`.
   - `sqlcmd -i DemoTrialSeed.sql` (2 lần): lần 1 thêm `6` máy / `6` phiếu nhập tồn; lần 2 thêm `0` / `0`.
   - Đã chạy reset sạch `CyberManagement_Trial_SCRUM44` sau kiểm tra, không ảnh hưởng dữ liệu chung.
3. **Lệnh chạy lại bộ xác minh DB bàn giao:**

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.Inventory.Checks -- --check-schema
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.API.Checks -- --session-schema
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.API.Checks -- --menu-seed-only
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.API.Checks -- --database-handoff-checks
Remove-Item Env:AUTH_CHECKS_SQL_CONNECTION
```
