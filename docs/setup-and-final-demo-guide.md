# Hướng dẫn cài đặt, cấu hình, rà soát secret và diễn tập bàn giao (SCRUM-36 / S3-D-2)

> **Phạm vi:** Hướng dẫn kỹ thuật cài/chạy toàn hệ thống (Frontend, API .NET, SQL Server, OP.GG adapter, ML model, LAN 2 máy, ZaloPay Sandbox), kết quả rà soát secret, giới hạn thật, kịch bản diễn tập trên bản nộp và danh sách đạt/chưa đạt. **Không bao gồm slide báo cáo.**
>
> **Cơ sở kiểm chứng:** Nhánh `SCRUM-36-prepare-setup-guide-final-demo` (nền tích hợp `0eb3059`, gồm `SCRUM-39`; kiểm tra chạy lại trên `52047e0` ngày 09/12/2026). Reviewer duyệt cuối: **Trưởng nhóm (Khang)**.

---

## 1. Yêu cầu môi trường & Tổng hợp cấu hình

### 1.1. Công cụ tối thiểu
- **Windows 10/11** (khuyến nghị PowerShell 5.1+ hoặc 7+).
- **.NET 10 SDK** (đối chiếu [global.json](../global.json); wrapper [dotnet-local.cmd](../scripts/dotnet-local.cmd) ưu tiên SDK trong `.tools/` rồi dùng bản cài hệ thống).
- **Node.js 22+** và `npm` (wrapper [npm-local.cmd](../scripts/npm-local.cmd)).
- **SQL Server** hoặc **SQL Server Express** (`.\SQLEXPRESS` hoặc `localhost`) có quyền tạo/migrate database mới.
- **EF Core CLI `10.0.14`** (chỉ cần nếu chạy lệnh `ef-local.cmd` thủ công; API tự áp migration khi `Database:InitializeOnStartup=true`).

### 1.2. Bảng tổng hợp toàn bộ khóa cấu hình

#### Backend ([CyberManagement.API](../Backend/src/CyberManagement.API/))
Nguồn đọc: [appsettings.json](../Backend/src/CyberManagement.API/appsettings.json), `.NET User Secrets` (Development) hoặc biến môi trường (`:` thay bằng `__`).

| Khóa cấu hình | Bắt buộc | Mặc định / Ví dụ | Nguồn lưu | Ghi chú |
| --- | --- | --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | Có (dev) | `Development` | Env | Bật Swagger `/swagger`, OpenAPI `/openapi/v1.json`, seed 5 tài khoản nhân viên và cho phép bật ZaloPay Sandbox. |
| `ConnectionStrings:DefaultConnection` | **Bắt buộc** | `Server=.\SQLEXPRESS;Database=CyberManagement_Dev;Trusted_Connection=True;TrustServerCertificate=True` | User Secrets / Env | Trỏ tới **DB mới CyberManagement** (29 migrations / 45 bảng nghiệp vụ). Không trỏ vào DB 19 bảng cũ. |
| `Authentication:Jwt:SigningKey` | **Bắt buộc** | Chuỗi ngẫu nhiên ≥ 32 byte | User Secrets / Env | **Không commit vào Git.** Đổi key sẽ làm toàn bộ JWT cũ hết hiệu lực. |
| `Authentication:Jwt:Issuer` | Không | `CyberManagement` | `appsettings.json` | Khớp khi ký và xác thực JWT. |
| `Authentication:Jwt:Audience` | Không | `CyberManagement.Client` | `appsettings.json` | Khớp khi ký và xác thực JWT. |
| `Authentication:Jwt:TokenLifetimeMinutes` | Không | `20` (chỉ nhận `1..30`) | `appsettings.json` | Frontend tự hẹn giờ đăng xuất theo `expiresAtUtc` và khi API trả `401`. |
| `Database:InitializeOnStartup` | Không | `true` | `appsettings.json` / Env | `true`: tự chạy `MigrateAsync()` và `IdentitySeeder` lúc khởi động. Đặt `false` để chỉ kiểm tra host. |
| `SeedAccounts:<Role>:Password` | Tùy chọn | Đủ 5 role (`Admin`, `Manager`, `Cashier`, `Waiter`, `Technician`), mỗi mật khẩu ≥ 12 ký tự | User Secrets / Env | Hoặc cấu hình đủ cả 5 role, hoặc bỏ trống cả 5. Seeder chỉ tạo tài khoản chưa tồn tại, không ghi đè mật khẩu cũ. |
| `Opgg:AdapterPort` | Không | `8787` | Env / Config | Cổng loopback API .NET gọi sang adapter OP.GG Node.js. |
| `TeamBalancing:ModelDirectory` | Khi bật ML | Đường dẫn thư mục chứa `model.zip` + `model-manifest.json` | Env / Config | Thiếu model đạt gate thì chiến lược `ML` trả `503 MODEL_UNAVAILABLE`; vẫn dùng được `Balanced` (`rank-snake-v1`). |
| `TeamBalancing:ManifestSha256` | Khi bật ML | `sha256:...` khớp `model-manifest.json` | Env / Config | Bắt buộc đi kèm `ModelDirectory` để xác minh tính toàn vẹn artifact. |
| `Checkout:ReservationMinutes` | Không | `15` | Config | Nếu cấu hình, bắt buộc bằng `15` theo contract đặt món ZaloPay. |
| `Payments:ZaloPaySandbox:Enabled` | Khi thử ZaloPay | `false` | User Secrets / Env | Chỉ bật được ở `Development`/`Testing`/`Test`. |
| `Payments:ZaloPaySandbox:AppId` | Khi bật ZaloPay | `0` (số sandbox) | User Secrets / Env | Không commit key thật; xem mẫu [zalopay-sandbox.env.example](../Backend/zalopay-sandbox.env.example). |
| `Payments:ZaloPaySandbox:Key1` / `Key2` | Khi bật ZaloPay | Chuỗi bí mật sandbox | User Secrets / Env | Ký Create/Query (`Key1`) và xác minh Callback (`Key2`). |
| `Payments:ZaloPaySandbox:CallbackUrl` | Khi bật ZaloPay | `https://<tunnel>/api/payments/zalopay/callback` | User Secrets / Env | Phải là HTTPS công khai trỏ vào listener callback-only. |
| `Payments:ZaloPaySandbox:RedirectUrl` | Khi bật ZaloPay | `http://127.0.0.1:5173` | User Secrets / Env | Redirect chỉ quay lại UI, không tự xác nhận thanh toán. |

#### Frontend ([frontend/vite.config.js](../frontend/vite.config.js))

| Biến môi trường | Mặc định | Ghi chú |
| --- | --- | --- |
| `VITE_API_PROXY_TARGET` / `API_PROXY_TARGET` | `http://127.0.0.1:5088` | Đích Vite proxy cho `/api/(auth\|admin\|client\|menu\|customers\|employees\|payments)` và `/hubs/realtime` (WebSocket). |
| `VITE_API_BASE_URL` | `/api` | Base URL cho [api.js](../frontend/src/shared/auth/api.js). |
| `VITE_REALTIME_URL` | `/hubs/realtime` | Endpoint SignalR Hub cho [sharedRealtime.js](../frontend/src/shared/realtime/sharedRealtime.js). |
| `STATS_PORT` (cho OP.GG standalone) | `8787` | Cổng của `node Backend/integrations/opgg/index.js`. |

---

## 2. Rà soát Secret trước bàn giao

Đã chạy quét trên toàn bộ danh sách file tracked của Git (`git ls-files`) trên nền `0eb3059` / `52047e0`:

- **File cấu hình/secret được theo dõi:** Chỉ có 2 file mẫu [Backend/.env.example](../Backend/.env.example) (`DB_PASSWORD=YourPasswordHere`) và [Backend/zalopay-sandbox.env.example](../Backend/zalopay-sandbox.env.example) (`Key1=`, `Key2=` trống). Không có file `.env`, `appsettings.Development.json`, `appsettings.Local.json`, `.pfx`, `.pem`, `.key` nào trong Git.
- **Khóa JWT & Connection String:** [appsettings.json](../Backend/src/CyberManagement.API/appsettings.json) để trống `ConnectionStrings:DefaultConnection` và không chứa `SigningKey` hay `SeedAccounts`.
- **Dữ liệu giả lập/test:** Các mật khẩu xuất hiện trong `Backend/tests/CyberManagement.API.Checks/`, `scripts/start-counter-topup.ps1`, `frontend/src/client/shared/demoData.js` và `Backend/src/CyberManagement.API/Employees.http` đều là placeholder hoặc fixture kiểm thử cục bộ.
- **Lưu ý lịch sử Git:** Mọi secret từng xuất hiện ở các commit rất cũ trước đây đều phải coi là đã lộ và **không tái sử dụng**; luôn sinh `SigningKey` và mật khẩu seed mới qua `dotnet user-secrets` hoặc biến môi trường trên máy chạy thật.

### Checklist vệ sinh trước khi đẩy PR / đóng gói bản nộp
1. Chạy `git status --short` để chắc chắn không đưa `.env`, `appsettings.Development.json`, `.tools/`, log chứa JWT/URL ZaloPay vào Git.
2. Nếu chụp ảnh màn hình DevTools/Network hoặc thu log ZaloPay/LAN: **che** header `Authorization: Bearer ...`, query `?access_token=...`, `Key1`/`Key2`, MAC và connection string.
3. Giữ `Payments:ZaloPaySandbox:Enabled=false` ở cấu hình mặc định.

---

## 3. Hướng dẫn cài đặt & khởi chạy từng bước

> Tất cả lệnh bên dưới chạy từ **thư mục gốc repository**. Lưu ý giữ đúng chữ **B hoa** trong `Backend` để tương thích cả Windows và Linux.

### Bước 1 — Cài dependencies và build
```powershell
.\scripts\npm-local.cmd --prefix frontend ci
.\scripts\dotnet-local.cmd build Backend\CyberManagement.slnx
```

### Bước 2 — Cấu hình User Secrets cho Backend API
Thay các giá trị trong `<...>` bằng chuỗi bí mật riêng trên máy của bạn (lệnh tạo khóa tương thích cả **Windows PowerShell 5.1** và **PowerShell 7+**, dừng ngay nếu sinh khóa lỗi):

```powershell
# Tạo JWT SigningKey ngẫu nhiên 48 byte (Base64) — tương thích Windows PowerShell 5.1 & 7+
$ErrorActionPreference = 'Stop'
$bytes = New-Object byte[] 48
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($bytes)
} finally {
    $rng.Dispose()
}
if (($bytes | Where-Object { $_ -ne 0 }).Count -eq 0) {
    throw 'Không thể sinh khóa JWT ngẫu nhiên; dừng cấu hình User Secrets.'
}
$signingKey = [Convert]::ToBase64String($bytes)

.\scripts\dotnet-local.cmd user-secrets set "Authentication:Jwt:SigningKey" $signingKey --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set "SeedAccounts:Admin:Password" "<AdminPass-12+chars>" --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set "SeedAccounts:Manager:Password" "<ManagerPass-12+chars>" --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set "SeedAccounts:Cashier:Password" "<CashierPass-12+chars>" --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set "SeedAccounts:Waiter:Password" "<WaiterPass-12+chars>" --project Backend\src\CyberManagement.API
.\scripts\dotnet-local.cmd user-secrets set "SeedAccounts:Technician:Password" "<TechPass-12+chars>" --project Backend\src\CyberManagement.API
```

### Bước 3 — Khởi chạy Backend API (tự tạo DB, áp 29 migrations và seed 5 nhân viên)
```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = 'Server=.\SQLEXPRESS;Database=CyberManagement_Dev;Trusted_Connection=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --project Backend\src\CyberManagement.API --no-launch-profile --urls http://127.0.0.1:5088
```
- **Lưu ý SQL Server:** Nếu máy cài SQL Server Express mặc định mà dịch vụ `SQLBrowser` tắt, dùng `Server=.\SQLEXPRESS` (không dùng `127.0.0.1\SQLEXPRESS`).
- Kiểm tra liveness: mở `http://127.0.0.1:5088/health` (trả `{"status":"ok"}`) và Swagger tại `http://127.0.0.1:5088/swagger`.
- Nếu cần áp migration thủ công qua EF CLI:
  ```powershell
  .\scripts\dotnet-local.cmd tool install dotnet-ef --version 10.0.14 --tool-path .tools\dotnet-tools
  .\scripts\ef-local.cmd database update --project Backend\src\CyberManagement.Infrastructure --startup-project Backend\src\CyberManagement.API
  ```

### Bước 4 — Nạp dữ liệu mẫu (Menu NEXORA + dữ liệu vận hành)
1. **Seed Menu NEXORA (7 danh mục, 62 món có ảnh `/food/...`, tồn ban đầu = 0):** chạy file [Backend/database/NexoraMenuSeed.sql](../Backend/database/NexoraMenuSeed.sql) vào đúng DB `CyberManagement_Dev` (qua SSMS hoặc `sqlcmd`):
   ```powershell
   sqlcmd -S ".\SQLEXPRESS" -d CyberManagement_Dev -E -C -i Backend\database\NexoraMenuSeed.sql
   ```
2. **Dữ liệu vận hành để demo:** đăng nhập `admin` tạo phòng/loại máy/máy tính, nhập tồn kho cho các món muốn bán (qua `/admin/inventory`), tạo voucher mẫu (qua `/admin/promotions`), tạo tài khoản khách hàng test (qua `/admin/customers`) và nạp tiền tại quầy (`/client/wallet` → `/admin/topups`).
   - Dữ liệu mẫu đăng ký giải đấu tham khảo: [Backend/database/seed/tournament-registrations-seed.csv](../Backend/database/seed/tournament-registrations-seed.csv).
   - *Lưu ý:* [InventoryReadSeed.sql](../Backend/src/CyberManagement.Infrastructure/DataTest/InventoryReadSeed.sql) chỉ dùng cho DB test riêng `CyberManagement_SCRUM13_*`, không chạy vào `CyberManagement_Dev`.

### Bước 5 — Khởi chạy Frontend & OP.GG Adapter
- **Terminal 2 (Frontend Vite — cổng `5173`, tự gắn OP.GG middleware & proxy `/api/*`, `/hubs/realtime` sang `5088`):**
  - Chế độ **1 máy cục bộ** (`127.0.0.1:5173`):
    ```powershell
    .\scripts\start.cmd
    ```
  - Nếu dự định demo **LAN 2 máy** ngay, bỏ qua `scripts/start.cmd` và dùng luôn lệnh `--host 0.0.0.0` ở Bước 7 (không chạy song song cả hai vì cùng chiếm cổng `5173`).
  - Mở trình duyệt:
    - Nhân viên / Admin: `http://127.0.0.1:5173/admin/auth`
    - Khách hàng: `http://127.0.0.1:5173/client/auth`
- **Terminal 3 (OP.GG standalone — cổng `8787`, bắt buộc khi dùng nút Refresh OP.GG lưu snapshot vào SQL từ Backend API):**
  ```powershell
  node Backend/integrations/opgg/index.js
  ```

### Bước 6 — Chạy ML Model chia đội VALORANT (TeamBalancing.Training)
Chi tiết schema dataset và gate đánh giá xem tại [Backend/tools/TeamBalancing.Training/README.md](../Backend/tools/TeamBalancing.Training/README.md):
```powershell
# Kiểm tra toàn bộ pipeline & gate ML bằng fixture
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.TeamBalancing.Checks

# Chuẩn bị dataset & train model khi có bộ trận thật đã xác minh
.\scripts\dotnet-local.cmd run --project Backend\tools\TeamBalancing.Training -- prepare <source.json> <matches.jsonl> <prepared-dir>
.\scripts\dotnet-local.cmd run --project Backend\tools\TeamBalancing.Training -- train <prepared-dir> valorant-win.v1 <model-dir>
.\scripts\dotnet-local.cmd run --project Backend\tools\TeamBalancing.Training -- verify <model-dir> <manifest-sha256>
```
Để API nạp model đạt gate, cấu hình 2 biến trước khi chạy API:
```powershell
$env:TeamBalancing__ModelDirectory = '<duong-dan-thu-muc-model>'
$env:TeamBalancing__ManifestSha256 = '<sha256-trong-model-manifest>'
```
Khi chưa có model đạt gate, API từ chối chiến lược `ML` với HTTP `503 MODEL_UNAVAILABLE` và người vận hành chọn chiến lược dự phòng **`Balanced`** (`rank-snake-v1`).

### Bước 7 — Chạy chế độ LAN 2 máy (SignalR) và ZaloPay Sandbox
- **LAN 2 máy (SignalR):** Máy A giữ API chạy tại `127.0.0.1:5088`. **Dừng tiến trình Vite ở Terminal 2 (`Ctrl+C`) nếu đã chạy `scripts/start.cmd` ở Bước 5** (hoặc chọn chạy lệnh này ngay từ Bước 5 để tránh lỗi chiếm cổng `5173` do `--strictPort`), sau đó khởi chạy Vite lắng nghe toàn mạng:
  ```powershell
  $env:API_PROXY_TARGET = 'http://127.0.0.1:5088'
  .\scripts\npm-local.cmd --prefix frontend run dev -- --host 0.0.0.0 --port 5173 --strictPort
  ```
  Máy B cùng LAN mở `http://<IP-LAN-A>:5173`. Kịch bản đo 10 lượt ≤ 2 giây, reconnect và kiểm tra quyền xem tại [004-realtime-lan-checks.md](../Backend/docs/004-realtime-lan-checks.md).
- **ZaloPay Sandbox chính thức:** Cần User Secrets `Payments:ZaloPaySandbox:*` và HTTPS tunnel chỉ mở `POST /api/payments/zalopay/callback` vào listener `127.0.0.1:5100`. Làm theo [008-zalopay-wallet-order-integration.md](../Backend/docs/008-zalopay-wallet-order-integration.md) và [009-zalopay-reconciliation-handoff.md](../Backend/docs/009-zalopay-reconciliation-handoff.md).
- **Demo nạp tại quầy tách biệt (SCRUM-21):** `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/start-counter-topup.ps1` (Frontend `5176`, API `5094`, DB demo riêng).

---

## 4. Kịch bản diễn tập toàn hệ thống trên bản nộp (End-to-End Demo Script)

> Bảng chi tiết **32 test case (`TC-01` → `TC-32`)** phủ đủ toàn bộ màn hình Admin/Client để diễn tập nhóm và báo cáo giảng viên xem tại [test-scenarios-final-demo.md](test-scenarios-final-demo.md).

Các owner cùng chạy lần lượt 6 chặng trên cùng một bản nộp và một DB `CyberManagement_Dev` (kèm máy B trên cùng LAN để kiểm chứng SignalR):

| Chặng | Owner | Kịch bản thao tác | Kết quả kỳ vọng |
| --- | --- | --- | --- |
| **1. Auth & Nhân viên** | Đại | Đăng nhập `admin` (`/admin/auth`) và `waiter01` trên máy B; thử gọi quyền quản trị bằng `waiter01`; tạo/khóa nhân viên; đổi mật khẩu chính chủ; kiểm tra tự đăng xuất khi hết hạn JWT. | Phân quyền đúng theo role; tài khoản bị khóa lập tức nhận `403` (`ActiveAccount`); đổi mật khẩu ghi `AuditLogs`; hết hạn/401 tự xóa phiên `cybermanagement.auth.v1` và chuyển về trang login. |
| **2. Khách hàng & Ví** | Minh | Tạo khách mới tại `/admin/customers`; đăng nhập khách tại `/client/auth`; gửi yêu cầu nạp 50.000đ tại `/client/wallet`; nhân viên duyệt thực thu tại `/admin/topups`; thử gửi/duyệt lặp. *(Nếu bật Sandbox HTTPS)*: tạo mã nạp ZaloPay 20.000đ và đối chiếu trạng thái. | Số dư cộng đúng `55.000đ` (50K + 5K tặng) qua 1 ledger; gửi/duyệt lặp không cộng trùng; SignalR `WalletChanged` cập nhật ví khách không cần F5. |
| **3. Máy, Phiên & SignalR LAN** | Phúc | Trên máy A đổi trạng thái bảo trì 1 máy; mở phiên cho khách trên `PC-01` → máy B và màn hình `/client/home` của khách tự cập nhật; kiểm tra phí giờ tự quyết toán theo worker; đóng phiên. | Máy B cập nhật ≤ 2 giây không F5; mở/đóng phiên khóa máy đúng SQL; đóng phiên tạo hóa đơn tiền giờ riêng và giải phóng máy. |
| **4. Menu, Vòng quay, Voucher & Đơn món** | Khang | Khách mở `/client/ordering`, xem ảnh món, thử vòng quay gợi ý, thêm món vào giỏ, áp mã `NEXORA10`/`GIAM15K`, đặt đơn bằng `Wallet` (và 1 đơn `Cash`). Cashier/Admin xác nhận thu tiền mặt, sau đó Waiter nhận làm món tại `/admin/orders`; thử luồng khách gửi yêu cầu hủy món và nhân viên duyệt/từ chối. | Server tính giá/giảm giá/trừ tồn nguyên tử; Waiter bị chặn nhận món khi đơn chưa thanh toán đủ; hủy đơn đã thanh toán hoàn tiền theo policy, trả tồn đúng 1 lần. |
| **5. Kho, Hóa đơn & Báo cáo** | Trường | Xem biến động kho (`/admin/inventory`) sau đơn món ở chặng 4; nhập thêm hàng và điều chỉnh tồn; xuất/in hóa đơn tiền giờ riêng và hóa đơn món riêng (`/admin/invoices`); mở `/admin/reports` đối chiếu doanh thu với đơn/phiên/hoàn. | Tồn kho khớp biến động `Receive`/`Sale`/`Refund`; nạp ví **không** bị tính là doanh thu; tổng hóa đơn & báo cáo khớp SQL. |
| **6. Giải đấu, OP.GG & Chia đội** | Phúc + Đại | Tạo/mở giải VALORANT (`/admin/tournaments`); khách đăng ký nhập Riot ID; đảm bảo có đúng 10 đăng ký `Registered` và làm mới snapshot OP.GG hợp lệ cho **cả 10 người** (cần adapter cổng `8787`); chuyển trạng thái `RegistrationClosed`; bấm Preview chia đội (`Balanced` hoặc `ML` nếu đã nạp model đạt gate) → Xác nhận lưu đội. | Snapshot OP.GG lưu SHA-256 trong SQL (thiếu snapshot của bất kỳ người nào sẽ báo `STATS_UNAVAILABLE`); lỗi OP.GG báo lỗi thật, không bịa chỉ số; không có model đạt gate thì `ML` báo `503 MODEL_UNAVAILABLE` và cho chọn `Balanced`; chốt đội lưu `PlanSnapshot` + audit. |

---

## 5. Giới hạn thật & Phân biệt Fixture vs Tích hợp thật

Không ghi nhận fixture/InMemory là bằng chứng tích hợp môi trường thật. Các giới hạn hiện hữu của bản nộp:

1. **Không điều khiển máy trạm Windows:** Dự án không khóa màn hình, tắt máy hay điều khiển OS máy trạm theo phạm vi đã chốt.
2. **ZaloPay chỉ hỗ trợ Sandbox chính thức:** Không dùng tiền thật (`sb-openapi.zalopay.vn`, chặn ở Production). Tính đến mốc [SCRUM-38](../Backend/docs/009-zalopay-reconciliation-handoff.md), đã xác minh Create/Query/Expiry trên Sandbox chính thức; **chưa có bằng chứng quét thanh toán thành công trên app ZaloPay Sandbox thật** (callback thành công, cộng ví, hoàn tiền provider thật). Các ca callback/race/refund đã kiểm tra bằng fixture + SQL thật.
3. **ML chia đội (`TeamBalancing`):** Pipeline huấn luyện ML.NET 5.0.1, đánh giá bootstrap CI, chống leakage và kiểm tra tính toàn vẹn artifact đã hoàn thiện và pass 111 ca fixture; **chưa có dataset trận thật đạt gate** (≥ 1.000 trận, ≥ 200 người chơi đã xác minh nguồn) nên bản nộp mặc định chưa gắn model production — API trả `503 MODEL_UNAVAILABLE` cho `ML` và vận hành bằng baseline **`Balanced` (`rank-snake-v1`)**.
4. **OP.GG phụ thuộc nguồn ngoài:** Endpoint công khai của OP.GG có thể giới hạn tốc độ (429) hoặc đổi cấu trúc; khi lỗi, hệ thống hiển thị lỗi thật và giữ snapshot cũ (nếu có), không sinh số liệu giả. Cần chạy `node Backend/integrations/opgg/index.js` khi dùng nút refresh từ API .NET.
5. **SignalR 2 máy LAN:** Bài kiểm tra tự động local mới đo trên 2 browser context cùng máy (`lanAccepted: false`); để nghiệm thu 2 máy LAN thật cần chạy cùng các owner theo mục 4 và [004-realtime-lan-checks.md](../Backend/docs/004-realtime-lan-checks.md).
6. **Cơ sở dữ liệu & Schema artifact:** DB đích hiện có **29 EF migrations** (45 bảng nghiệp vụ trên nền 35 bảng gốc). Khi chạy kiểm tra ngày 09/12/2026, `CyberManagement.Inventory.Checks --check-schema` báo `Backend/database/schema.dbml` chưa được xuất lại sau các migration mới nhất.
7. **Tồn dư nhánh demo cục bộ:** Một số luồng/test phụ trợ vẫn giữ store demo cục bộ cho kiểm thử hồi quy; mọi luồng nghiệp vụ chính khi đăng nhập thật đều gọi API/SQL và báo lỗi khi API không sẵn sàng (không âm thầm rơi về localStorage).

---

## 6. Kết quả kiểm tra thực tế & Danh sách Đạt / Chưa đạt

### 6.1. Bằng chứng kiểm tra đã chạy trên nhánh `SCRUM-36-prepare-setup-guide-final-demo` (09/12/2026)

| Hạng mục | Commit chạy | Lệnh chạy | Kết quả | Phạm vi / Lưu ý |
| --- | --- | --- | --- | --- |
| Build Backend .NET | `52047e0` (gồm `0eb3059`) | `.\scripts\dotnet-local.cmd build Backend\CyberManagement.slnx --nologo` | **ĐẠT** (0 error, 1 warning CS8604 ở `OrderCancellationChecks.cs`) | Toàn bộ 8 project trong solution (đã gồm SCRUM-39) |
| Backend API & Contract Checks | `52047e0` (gồm `0eb3059`) | `.\scripts\dotnet-local.cmd run --no-build --project Backend\tests\CyberManagement.API.Checks` | **ĐẠT** (`971` checks passed) | Chế độ InMemory; các ca SQL cạnh tranh ghi rõ `SKIP` |
| Backend ML & TeamBalancing Checks | `52047e0` (gồm `0eb3059`) | `.\scripts\dotnet-local.cmd run --no-build --project Backend\tests\CyberManagement.TeamBalancing.Checks` | **ĐẠT** (`111` checks passed) | Fixture sinh tự động, không thay thế nghiệm thu dataset thật |
| Kiểm tra đồng bộ `schema.dbml` | `52047e0` (gồm `0eb3059`) | `.\scripts\dotnet-local.cmd run --no-build --project Backend\tests\CyberManagement.Inventory.Checks -- --check-schema` | **CHƯA ĐẠT** (`Stale schema artifact: schema.dbml; run --export-schema`) | Cần owner DB (Trường) xuất lại `schema.dbml`/`CyberManagement.sql` theo 29 migrations |
| Build Frontend (Vite) | `52047e0` (gồm `0eb3059`) | `.\scripts\npm-local.cmd --prefix frontend run build` | **ĐẠT** (built in 32.56s) | Production bundle `frontend/dist/` |
| Frontend Unit, API & Render Tests (chịu ảnh hưởng SCRUM-39) | `52047e0` (gồm `0eb3059`) | `test:frontend:render` (Admin 11 routes + Home + Tournaments), `test:frontend:models` (84), `test:counter-topups` (9), `test:auth` (11) | **ĐẠT** (`104` unit tests + 3 render smoke passed, 0 failed) | Chạy lại sau khi nhận `0eb3059`; các bộ không đổi (`test:catalog` 5, `test:customer-wallet` 8, `test:zalopay-payments` 12, `test:inventory` 4, `test:invoices` 11, `test:vouchers` 7 — tổng `47` tests) đã pass cùng ngày trên `2419fef` |
| Khởi chạy Local End-to-End | `2419fef` | API `127.0.0.1:5088` (`CyberManagement_Dev`, 29 migrations) + Vite `127.0.0.1:5173` + Seed menu (62 món), 12 máy, 2 voucher, 1 giải đấu + 11 đăng ký CSV | **ĐẠT** | `/health` 200, đăng nhập Admin & Customer qua Vite proxy đều 200; cần lặp lại khi diễn tập toàn nhóm trên bản nộp cuối |
| Rà soát Secret trên `git ls-files` | `52047e0` (gồm `0eb3059`) | Quét regex secret + danh sách file `.env`/`.key`/`appsettings.Development` | **ĐẠT** | Không có secret thật trong file tracked |
| Xác minh lệnh sinh JWT key trên Windows PowerShell 5.1 | `52047e0` | `powershell.exe` 5.1 chạy `RandomNumberGenerator.Create().GetBytes($bytes)` (48 byte) | **ĐẠT** | Sinh chuỗi Base64 dài 64 ký tự hợp lệ trên PS `5.1.26100.9818` |

### 6.2. Danh sách Chưa đạt / Blocker & Việc cần hoàn tất trước khi chốt Done

- [ ] **Chưa đạt (kỹ thuật):** `Backend/database/schema.dbml` bị cũ so với 29 migrations hiện tại (`Inventory.Checks --check-schema` fail) → cần owner DB/migration (Trường) chạy `--export-schema` và đồng bộ artifact DB.
- [ ] **Cần thực hiện cùng nhóm (ngoài khả năng chạy tự động 1 máy):**
  1. **Nhờ thành viên khác làm theo hướng dẫn** tại mục 3 trên một máy sạch (hoặc DB mới) để xác nhận không thiếu bước/cấu hình nào.
  2. **Diễn tập toàn hệ thống cùng đủ các owner** (Đại, Minh, Phúc, Khang, Trường) theo 6 chặng ở mục 4 trên bản nộp tích hợp, đo đủ 10 lượt SignalR trên **2 máy LAN thật** (có video/FPS) và ghi biên bản Đạt/Chưa đạt.
  3. **Bằng chứng ZaloPay Sandbox thật (nếu nghiệm thu thanh toán thật):** thực hiện 1 lượt quét TopUp và 1 lượt quét Order trên app ZaloPay Sandbox, xuất snapshot đã che secret bằng `scripts/read-zalopay-sandbox-evidence.ps1`.
  4. **Trưởng nhóm (Khang) review và duyệt cuối.**
