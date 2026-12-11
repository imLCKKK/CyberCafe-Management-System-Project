# SCRUM-44 — Bàn giao ERD, DBML/SQL, Gói Seed và Hướng dẫn Dựng / Reset DB Thử

**Task:** `S3-T-2 — Finalize-Revenue-Database-Handoff` (Jira `SCRUM-44`)
**Owner:** Trường · **Reviewer:** Trưởng nhóm (Khang)
**Ngày cập nhật:** 09/12/2026 · **Nền schema chốt:** **45 bảng nghiệp vụ** / **29 EF migrations** (tới `20261205182443_AddPromotionConcurrencyVersion` trên nhánh `SCRUM-44` đồng bộ `dev` tại `0eb3059`, đã tích hợp đầy đủ `SCRUM-35`, `SCRUM-37`, `SCRUM-38`, `SCRUM-39`, `SCRUM-40`, `SCRUM-41`, `SCRUM-42`, `SCRUM-43`).

> **Trạng thái Giai đoạn 2:** Toàn bộ các thẻ nguồn (`SCRUM-35` và `SCRUM-39` PR #53) đã merge vào `dev` và đồng bộ lên `SCRUM-44` (`SCRUM-39` không phát sinh thêm migration). Schema chốt ở **45 bảng / 29 migrations**, sẵn sàng trình Trưởng nhóm (Khang) review và duyệt Done.

---

## 1. Danh mục thành phần bàn giao

| Thành phần                                  | Đường dẫn trong repo                                                                                                  | Vai trò & Trạng thái kiểm chứng                                                                                                                                                                                                                                                                                                                                          |
| ------------------------------------------- | --------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Lịch sử migration chính (EF Core)           | `Backend/src/CyberManagement.Infrastructure/Migrations/`                                                              | **Nguồn chuẩn duy nhất** — 29 migrations, 0 pending model changes (`--session-schema` 17/17 PASS).                                                                                                                                                                                                                                                                       |
| Schema mô tả DBML                           | [Backend/database/schema.dbml](../Backend/database/schema.dbml)                                                       | Khớp **100% 45/45 bảng và 100% cột** với EF `IDesignTimeModel` (được xuất bởi `SchemaExport` và xác minh bằng `--check-schema` + `--database-handoff-checks`).                                                                                                                                                                                                           |
| Bộ sơ đồ ERD chi tiết (dbdiagram.io)        | [docs/erd/](erd/) (`4` ảnh PNG + `4` file PDF vector)                                                                 | 4 cụm nghiệp vụ đầy đủ 45 bảng, cột, kiểu dữ liệu, PK/FK khớp 100% `schema.dbml` (29 migrations), nhúng trực tiếp tại Mục 2.                                                                                                                                                                                                                                              |
| Script SQL đầy đủ (idempotent)              | [Backend/database/CyberManagement.sql](../Backend/database/CyberManagement.sql)                                       | Áp đủ 29 migrations đúng thứ tự; `SchemaExport` tự bọc các câu `UPDATE` cùng batch với `ALTER TABLE ADD` (`20261114112818_CounterTopUpBonuses`, `20261205151719_AddTournamentCancellation`) trong `EXEC(N'...')` và kiểm chứng chạy sạch trên DB SQL Server rỗng mới (45 bảng, 29 rows `__EFMigrationsHistory`).                                                         |
| Seed menu NEXORA chính thức                 | [Backend/database/NexoraMenuSeed.sql](../Backend/database/NexoraMenuSeed.sql)                                         | Nạp 7 danh mục & 62 món chuẩn ảnh/giá (`Stock = 0`); hỗ trợ `CyberManagement_Dev`, `CyberManagement_Trial*`, `CyberManagement_AuthChecks_*`; idempotent (chạy lặp thêm 0 dòng, giữ nguyên sửa đổi về sau).                                                                                                                                                               |
| Seed dữ liệu demo DB thử                    | [Backend/database/DemoTrialSeed.sql](../Backend/database/DemoTrialSeed.sql)                                           | **Chỉ chạy trên `CyberManagement_Trial*` / `CyberManagement_AuthChecks_*`** (tự chặn trên `CyberManagement_Dev` và DB chung). Nạp idempotent 2 phòng, 2 loại máy, 6 máy, 1 nhà cung cấp, 2 voucher hoạt động (`NEXORA10K`, `NEXORA10P`) và nhập kho khởi tạo `+20` cho 6 món tiêu biểu (`InventoryTransactions.Type = 'Receive'`). Không tạo hóa đơn/Payment/ledger giả. |
| Seed đăng ký giải đấu mẫu                   | [Backend/database/seed/tournament-registrations-seed.csv](../Backend/database/seed/tournament-registrations-seed.csv) | Dữ liệu đầu vào kiểm thử giải đấu / chia đội ML.                                                                                                                                                                                                                                                                                                                         |
| Seed tài khoản & quyền (ứng dụng)           | `IdentitySeeder` (`Backend/src/CyberManagement.Application/Services/IdentitySeeder.cs`)                               | Tạo idempotent 5 vai trò (`Admin`, `Manager`, `Cashier`, `Waiter`, `Technician`), toàn bộ catalog quyền và 5 tài khoản nhân viên với mật khẩu cấu hình qua biến môi trường / User Secrets (không hardcode mật khẩu trong Git).                                                                                                                                           |
| Bảng nguồn số liệu & đối soát               | [docs/scrum-44-revenue-reconciliation-handoff.md](scrum-44-revenue-reconciliation-handoff.md)                         | Bảng giải thích chỉ tiêu doanh thu/giảm/hoàn/nạp ví/tồn kho cho demo & xác nhận owner.                                                                                                                                                                                                                                                                                   |

---

## 2. Sơ đồ ERD chi tiết (45 bảng nghiệp vụ — khớp `schema.dbml` & EF Migrations)

> **Quy tắc định danh:** `Employees.EmployeeId` (nhân viên) và `Customers.CustomerId` (khách hàng) kiểu `int`, không có bảng Account chung. Chi tiết kiểu cột, CHECK constraint và filtered unique index xem tại [schema.dbml](../Backend/database/schema.dbml).

### 2.1. Định danh, Quyền, Khách hàng, Ví & ZaloPay (11 bảng)

![ERD Cụm 1 — Định danh, Quyền, Khách hàng, Ví & ZaloPay](erd/erd-1-identity-wallet-zalopay.png)

- **Bản vector PDF gốc (zoom nét):** [erd-1-identity-wallet-zalopay.pdf](erd/erd-1-identity-wallet-zalopay.pdf)

### 2.2. Máy tính, Bảo trì, Phiên chơi & Tính tiền giờ (6 bảng)

![ERD Cụm 2 — Máy tính, Bảo trì, Phiên chơi & Tính tiền giờ](erd/erd-2-computers-sessions.png)

- **Bản vector PDF gốc (zoom nét):** [erd-2-computers-sessions.pdf](erd/erd-2-computers-sessions.pdf)

### 2.3. Danh mục, Kho, Đơn món, Hủy đơn, Voucher, Thanh toán & Hóa đơn (20 bảng)

![ERD Cụm 3 — Danh mục, Kho, Đơn món, Hủy đơn, Voucher, Thanh toán & Hóa đơn](erd/erd-3-catalog-inventory-orders-billing.png)

- **Bản vector PDF gốc (zoom nét):** [erd-3-catalog-inventory-orders-billing.pdf](erd/erd-3-catalog-inventory-orders-billing.pdf)

### 2.4. Giải đấu, OP.GG & Chia đội ML (8 bảng)

![ERD Cụm 4 — Giải đấu, OP.GG & Chia đội ML](erd/erd-4-tournaments-ml.png)

- **Bản vector PDF gốc (zoom nét):** [erd-4-tournaments-ml.pdf](erd/erd-4-tournaments-ml.pdf)

_(Tổng cộng `11 + 6 + 20 + 8 = 45` bảng nghiệp vụ — trùng khớp 100% danh sách bảng trong `schema.dbml`: `AuditLogs`, `Categories`, `ComputerMaintenance`, `ComputerRooms`, `Computers`, `ComputerTypes`, `CounterTopUpRequests`, `Customers`, `CustomerStatusHistory`, `Employees`, `GameRanks`, `Games`, `GamingSessions`, `InventoryTransactions`, `InvoiceDetails`, `InvoiceIssueRequests`, `InvoiceOrders`, `Invoices`, `OrderCancellationRequestItems`, `OrderCancellationRequests`, `OrderDetails`, `OrderOperations`, `Orders`, `OrderStatusHistory`, `Payments`, `Permissions`, `Products`, `Promotions`, `PromotionUsages`, `RefundAttempts`, `RegistrationStatsSnapshots`, `RolePermissions`, `Roles`, `SessionCharges`, `Shifts`, `StockReceiptDetails`, `StockReceipts`, `Suppliers`, `TeamMembers`, `Teams`, `TournamentRegistrations`, `Tournaments`, `TournamentTransitions`, `WalletTransactions`, `ZaloPayIntents`.)_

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

> **CẢNH BÁO AN TOÀN:** Luôn đặt tên DB thử bắt đầu bằng **`CyberManagement_Trial`** (ví dụ `CyberManagement_Trial`). **TUYỆT ĐỐI KHÔNG** chạy lệnh drop/reset hoặc `DemoTrialSeed.sql` lên database dùng chung (như `CyberManagement_Dev`) hay database 19 bảng cũ.

### Yêu cầu môi trường

- SQL Server đang chạy (`localhost`, `SQLEXPRESS` hoặc LocalDB `(localdb)\MSSQLLocalDB`) và công cụ `sqlcmd`.
- .NET 10 SDK (theo `global.json`) và script nội bộ `.\scripts\dotnet-local.cmd`, `.\scripts\ef-local.cmd`.
- Kiểm tra công cụ EF Core CLI trước khi chạy Bước 1:
  ```powershell
  .\scripts\ef-local.cmd --version
  ```
  Nếu báo thiếu `dotnet-ef`, cài công cụ local phiên bản `10.0.14` theo hướng dẫn tại [Backend/README.md](../Backend/README.md#L290-L294):
  ```powershell
  .\scripts\dotnet-local.cmd tool install dotnet-ef --version 10.0.14 --tool-path .tools\dotnet-tools
  ```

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

_(Tuỳ chọn dùng file SQL thay EF CLI: tạo trước database rỗng `CREATE DATABASE [$TrialDb];` rồi chạy `sqlcmd -S $SqlServer -d $TrialDb -E -C -b -I -f 65001 -i Backend\database\CyberManagement.sql`.)_

### Bước 2 — Nạp menu NEXORA và dữ liệu demo DB thử (idempotent)

_(Giữ cờ `-f 65001` khi chạy `sqlcmd` trên Windows để đọc đúng UTF-8 tiếng Việt cho các file `.sql` không BOM.)_

```powershell
# 1. Nạp 7 danh mục & 62 sản phẩm chuẩn NEXORA (chạy lặp an toàn)
sqlcmd -S $SqlServer -d $TrialDb -E -C -b -I -f 65001 -i Backend\database\NexoraMenuSeed.sql

# 2. Nạp 2 phòng, 2 loại máy, 6 máy, 1 nhà cung cấp, 2 voucher và tồn khởi tạo cho 6 món tiêu biểu
sqlcmd -S $SqlServer -d $TrialDb -E -C -b -I -f 65001 -i Backend\database\DemoTrialSeed.sql
```

### Bước 3 — Khởi chạy API trỏ DB thử để nạp tài khoản/quyền qua `IdentitySeeder` và kiểm tra luồng đọc

Chạy tiếp trong **cùng phiên PowerShell ở Bước 1** để dùng xuyên suốt hai biến `$TrialDb` và `$SqlServer` đã khai báo (tránh trỏ nhầm sang DB mặc định khác). Đặt signing key và mật khẩu đủ 5 vai trò theo cấu hình `SeedAccounts:<Role>:Password` của [Program.cs](../Backend/src/CyberManagement.API/Program.cs) (dùng biến môi trường hoặc `dotnet user-secrets`, không đưa mật khẩu vào Git). Chỉ định `--no-launch-profile --urls http://127.0.0.1:5088` để chạy cố định ở cổng `5088` thay vì cổng mặc định `5248` trong `launchSettings.json`:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = "Server=$SqlServer;Database=$TrialDb;Integrated Security=True;TrustServerCertificate=True"
$env:Authentication__Jwt__SigningKey = 'dev-trial-signing-key-at-least-32-bytes-long!'
$env:Database__InitializeOnStartup = 'true'
$env:SeedAccounts__Admin__Password = 'TrialAdmin@2026!'
$env:SeedAccounts__Manager__Password = 'TrialManager@2026!'
$env:SeedAccounts__Cashier__Password = 'TrialCashier@2026!'
$env:SeedAccounts__Waiter__Password = 'TrialWaiter@2026!'
$env:SeedAccounts__Technician__Password = 'TrialTech@2026!'

.\scripts\dotnet-local.cmd run --no-launch-profile --project Backend\src\CyberManagement.API -- --urls http://127.0.0.1:5088
```

Sau khi API khởi chạy tại `http://127.0.0.1:5088`, kiểm tra nhanh các luồng đọc chính bằng tài khoản `admin` / `TrialAdmin@2026!`:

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
# Dùng lại $TrialDb / $SqlServer đã khai báo ở Bước 1 (hoặc gán rõ nếu mở phiên mới)
if (-not $TrialDb) { $TrialDb = 'CyberManagement_Trial' }
if (-not $SqlServer) { $SqlServer = 'localhost' }

if ($TrialDb -notmatch '^CyberManagement_Trial(_[A-Za-z0-9]+)?$') {
    throw "Tu choi reset: chi cho phep reset DB thu co ten CyberManagement_Trial hoac CyberManagement_Trial_*."
}

sqlcmd -S $SqlServer -d master -E -C -b -Q "IF DB_ID(N'$TrialDb') IS NOT NULL BEGIN ALTER DATABASE [$TrialDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$TrialDb]; END"
if ($LASTEXITCODE -ne 0) {
    throw "Reset DB thu that bai (exit code $LASTEXITCODE); dung lai truoc khi dung lai DB."
}
```

Sau khi drop xong, chạy lại **Bước 1 → Bước 2 → Bước 3** ở Mục 4 để dựng mới sạch sẽ.

---

## 6. Kết quả xác minh thực tế trên SQL Server (10/12/2026 — bản chốt sau khi gộp SCRUM-35, SCRUM-39 & xác minh Bước 3 API thật)

1. **Bộ kiểm tra tự động `--database-handoff-checks`** (`Backend/tests/CyberManagement.API.Checks/DatabaseHandoffChecks.cs`) & **`--check-schema`** (`Backend/tests/CyberManagement.Inventory.Checks/SchemaExport.cs`): **20/20 PASS** trên SQL Server `localhost`:
   - `0` pending model changes; `29` EF migrations (tới `AddPromotionConcurrencyVersion`); `45` bảng nghiệp vụ.
   - `schema.dbml` khớp **100% 45 bảng và toàn bộ cột** với EF `IDesignTimeModel` (`--check-schema` PASS).
   - `CyberManagement.sql` khớp đủ 29 migrations theo thứ tự và **thực thi thành công từ đầu** trên DB SQL Server rỗng cô lập (`45` bảng, `29` rows `__EFMigrationsHistory`).
   - DB thử dựng bằng EF migrations + chạy lặp 2 lần `IdentitySeeder`, `NexoraMenuSeed.sql`, `DemoTrialSeed.sql`: hoàn toàn idempotent (0 trùng lặp).
   - Toàn bộ luồng đăng nhập (`login`) và 9 luồng đọc API (`computers`, `categories`, `products`, `inventory`, `inventory/movements`, `vouchers`, `invoices`, `reports`, `reports/reconciliation`) đều trả `200 OK`, dữ liệu khớp seed và `isBalanced = true`.
2. **Thử nghiệm CLI thực tế với DB thử mới (`CyberManagement_Trial_SCRUM44` & `CyberManagement_Trial_P1Verify`):**
   - `ef-local.cmd database update`: áp đủ `29/29` migrations thành công.
   - `sqlcmd -i NexoraMenuSeed.sql` (2 lần): lần 1 thêm `7` danh mục / `62` sản phẩm; lần 2 thêm `0` / `0`.
   - `sqlcmd -i DemoTrialSeed.sql` (2 lần): lần 1 thêm `6` máy / `6` phiếu nhập tồn; lần 2 thêm `0` / `0`.
   - Khởi chạy trực tiếp `dotnet-local.cmd run --no-launch-profile --project Backend\src\CyberManagement.API -- --urls http://127.0.0.1:5088` với biến `SeedAccounts__<Role>__Password`: `GET /health` trả `ok`, `POST /api/auth/login` (`admin` / `TrialAdmin@2026!`) lấy được JWT và cả 9 endpoint đọc (`computers=6`, `categories=7`, `products=62`, `inventory=62`, `movements=6`, `vouchers=2`, `invoices=0`, `reports.netRevenue=0`, `reconciliation.isBalanced=true`) đều đạt.
   - Đã chạy reset sạch DB thử sau kiểm tra, không ảnh hưởng dữ liệu chung.
3. **Lệnh chạy lại bộ xác minh DB bàn giao:**

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.Inventory.Checks -- --check-schema
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.API.Checks -- --session-schema
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.API.Checks -- --menu-seed-only
.\scripts\dotnet-local.cmd run --project Backend/tests/CyberManagement.API.Checks -- --database-handoff-checks
Remove-Item Env:AUTH_CHECKS_SQL_CONNECTION
```
