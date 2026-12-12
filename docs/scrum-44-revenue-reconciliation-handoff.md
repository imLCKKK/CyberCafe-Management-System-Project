# SCRUM-44 — Bảng nguồn số liệu, Giải thích công thức và Đối chiếu Doanh thu – Tiền – Tồn

**Task:** `S3-T-2 — Finalize-Revenue-Database-Handoff` (Jira `SCRUM-44`)
**Owner:** Trường · **Reviewer:** Trưởng nhóm (Khang)
**Ngày cập nhật:** 09/12/2026 · **Nền tích hợp:** nhánh `SCRUM-44-Finalize-Revenue-Database-Handoff` (đã gộp `dev` tại `0eb3059`, có đầy đủ `SCRUM-33`, `SCRUM-35`, `SCRUM-37`, `SCRUM-38`, `SCRUM-39`, `SCRUM-40`, `SCRUM-41`, `SCRUM-42`, `SCRUM-43`).

> **Trạng thái nghiệm thu:** Tài liệu này bàn giao bảng nguồn số liệu, công thức giải thích demo và kết quả đối chiếu bản cuối với **toàn bộ luồng nghiệp vụ đã tích hợp trên `dev`** (Auth/Giải đấu/Voucher `SCRUM-35`, Ví/ZaloPay `SCRUM-37/38`, Phiên/Home/Realtime `SCRUM-39`, OP.GG/ML `SCRUM-40`, Đơn/Hủy/Hoàn/Menu `SCRUM-41/42`, Kho/Hóa đơn/Voucher `SCRUM-43`). **Chưa đánh dấu Done:** đã hoàn tất đối chiếu kỹ thuật 100%, chờ xác nhận owner các module trong Mục 5 và duyệt cuối của Trưởng nhóm (Khang).

---

## 1. Kiến trúc nguồn số liệu dùng chung (Single Source of Truth)

Mọi thành phần trên trang quản trị `/admin/reports` — gồm **bộ lọc ngày**, **4 thẻ tổng quan**, **biểu đồ đường (`TrendChart`)**, **biểu đồ tròn (`DonutChart`)**, **bảng nguồn & phương thức**, **panel đối chiếu dòng tiền/tồn kho**, **sản phẩm bán chạy**, **bảng chi tiết theo ngày** và **file xuất CSV** — đều đọc từ cùng một nguồn server duy nhất:

| Endpoint | Quyền bắt buộc | Phản hồi & Chính sách |
| --- | --- | --- |
| `GET /api/admin/reports?from=YYYY-MM-DD&to=YYYY-MM-DD` | JWT nhân viên hoạt động + `permission:report.view` (Admin/Manager) | `200 OK` số liệu tổng hợp & từng ngày (`Cache-Control: no-store`); `400` nếu bộ lọc sai / `> 366` ngày; `401/403` sai quyền; **`409 Conflict`** nếu phát hiện giao dịch tiền thiếu căn cứ nguồn/thời gian (không tự trả 0 giả). |
| `GET /api/admin/reports/export?from=YYYY-MM-DD&to=YYYY-MM-DD` | Như trên | Xuất trực tiếp CSV UTF-8 BOM từ chính `RevenueReportDto`, chống CSV formula injection, cùng con số tuyệt đối với bảng & biểu đồ. |
| `GET /api/admin/reports/reconciliation?from=YYYY-MM-DD&to=YYYY-MM-DD` | Như trên | `200 OK` chỉ đọc (không tự sửa dữ liệu): trả danh sách sai lệch (`issues[]`), tham chiếu nguồn (`references[]`), danh sách truy vết giao dịch (`transactions[]`) và `confirmationSummary` cho ZaloPay. |

**Quy ước ngày báo cáo:** khoảng `[from, to]` bao gồm cả hai đầu ngày theo múi giờ Việt Nam **`UTC+07:00`** (truy vấn SQL nửa mở `[from 00:00:00 +07:00, (to + 1 ngày) 00:00:00 +07:00)` đổi sang UTC). Bỏ `to` mặc định là hôm nay theo giờ Việt Nam; bỏ `from` mặc định là ngày mùng 1 của tháng chứa `to`.

---

## 2. Bảng giải thích nguồn số liệu khi demo

| Chỉ tiêu hiển thị | Nguồn SQL chuẩn (authoritative) | Điều kiện ghi nhận & Mốc ngày (`+07:00`) | Chống tính trùng & Lưu ý chính sách | Cộng vào Doanh thu dịch vụ? |
| --- | --- | --- | --- | :---: |
| **Doanh thu dịch vụ (ròng)** (`netRevenue`) | `WalletTransactions` (dịch vụ) + `Payments` (`Cash`, `ZaloPay`) | `CollectedAmount − RefundedAmount` trong kỳ | Không cộng `Invoice.TotalAmount`, không cộng `SessionCharge.Amount`, không cộng `Payment` đối soát ví lần hai | **Chỉ tiêu đích** |
| **Thu gộp dịch vụ** (`collectedAmount`) | Ledger `OrderPayment`/`GamingCharge` âm (quy dương) + `Payments` (`Cash`/`ZaloPay`, `Type=Payment`, `Status=Succeeded`) | `WalletTransactions.CreatedAt` (ví) hoặc `Payments.PaymentTime` (Cash/ZaloPay) | Bỏ qua `Pending`/`Failed`/`Expired`; tính cả khoản thu hợp lệ chưa xuất hóa đơn (`InvoiceId IS NULL`) | **Có (+)** |
| **Đã hoàn tiền trong kỳ** (`refundedAmount`) | Ledger `OrderRefund` dương + `Payments` (`Cash`/`ZaloPay`, `Type=Refund`, `Status=Succeeded`) | Ngày thực hoàn (`CreatedAt` ví / `PaymentTime` Cash & ZaloPay) | Hoàn của đơn kỳ trước trừ vào **ngày hoàn** (có thể làm doanh thu ngày/kỳ âm); `Refund Pending` chỉ giữ hạn mức, **chưa** trừ doanh thu | **Có (−)** |
| **Tiền giờ máy (`Gaming`)** | `WalletTransactions` (`Type=GamingCharge`, `SourceType=SessionCharge`) | `WalletTransactions.CreatedAt` | `Payments` (`Method=Wallet`, `SessionChargeId`) chỉ dùng đối soát liên kết 1–1, không cộng lần hai | **Có** |
| **Đơn món ăn (`Food`)** | `WalletTransactions` (`OrderPayment`/`OrderRefund`) + `Payments` (`Cash`/`ZaloPay`, `OrderId`) | `CreatedAt` (ví) / `PaymentTime` (Cash & ZaloPay) | `OrderService.CollectCashAsync` ghi `Cash` với `PaymentTime == ConfirmedAt` (`Confirmation`/`Source`) đều hợp lệ | **Có** |
| **Giảm giá voucher** (`discountAmount`) | `OrderDetails.DiscountAmount` (snapshot lúc đặt) | Tính một lần theo ngày `PaymentTime` sớm nhất của đơn đã thu trong kỳ, hoặc `OrderTime` với đơn 0đ (voucher 100%); **chỉ tính dòng chưa hủy (`Status != Cancelled`)** | **Chỉ tiêu phân tích tách riêng:** không trừ lần hai khỏi `NetRevenue` (vì `CollectedAmount` đã là số thực thu sau giảm); không đếm đơn Cash chưa thu hoặc đơn đã hủy toàn bộ (đã hoàn lượt) | **Không** (tách riêng) |
| **Nạp ví tại quầy — tiền thực nhận** (`counterCashCollectedAmount`) | `CounterTopUpRequests` (`Status=Approved`, `CashAmountReceived`) đối chiếu 1–1 với `WalletTransactions` (`SourceType=CounterTopUp`) | `CounterTopUpRequests.ApprovedAt` | Kiểm tra `CashAmountReceived == Amount`, `TotalAmount == Amount + BonusAmount == Ledger.Amount`. **Không tính là doanh thu dịch vụ** | **Không** |
| **Tiền tặng nạp quầy (Bonus)** (`counterBonusAmount`) | `CounterTopUpRequests.BonusAmount` (`Status=Approved`) | `CounterTopUpRequests.ApprovedAt` | Tiền khuyến mãi cộng thêm vào số dư ví; **chỉ hiển thị để giải thích chênh lệch giữa tiền mặt thu tại quầy và tổng cộng ledger ví**, không cộng vào tiền nạp thực nhận hay doanh thu | **Không** |
| **Nạp ví ZaloPay** (`zaloPayCollectedAmount`) | `WalletTransactions` (`Type=TopUp`, `Kind=Credit`, `SourceType=ZaloPayTopUp`) | `WalletTransactions.CreatedAt` | Chỉ đọc ledger đã được settlement xác nhận; tách hoàn toàn khỏi thu ZaloPay đơn món | **Không** |
| **Đơn món tiền mặt chờ thu** (`pendingCashAmount`) | `Orders` (`PaymentMethod=Cash`, chưa `Cancelled`/`Expired`, chưa có `Payment Succeeded`) | Ảnh chụp nghĩa vụ còn phải thu hiện tại (tổng dòng chưa hủy) | Chỉ ghi doanh thu khi nhân viên bấm xác nhận đã thu (`CollectCashAsync`) | **Không** |
| **Sản phẩm bán chạy** (`topProducts`) | `OrderDetails` (`ProductNameSnapshot`, `UnitPrice`, `DiscountAmount`, `Quantity`) | Các dòng `Status != Cancelled` của đơn đã thanh toán (hoặc đơn 0đ voucher 100%) trong kỳ | Giữ nguyên tên & giá snapshot lúc đặt, không bị đổi khi sửa sản phẩm sau đó | Tham chiếu |
| **Phiếu nhập kho & biến động kho** (`operations`) | `StockReceipts.TotalAmount` & `InventoryTransactions` (`Receive`/`Adjust`/`Sale`/`Return`) | `ReceiptDate` / `InventoryTransactions.CreatedAt` trong kỳ | Giá trị phiếu nhập kho **không phải giá vốn tiêu thụ (COGS)** và không dùng để trừ doanh thu thành lợi nhuận | **Không** |
| **Phí & hoàn phí giải đấu** (`TournamentFee` / `TournamentRefund`) | `WalletTransactions` (`Type IN ('TournamentFee', 'TournamentRefund')`) | Ngoài phạm vi doanh thu dịch vụ Food/Gaming | Được loại trừ rõ ràng khỏi báo cáo & đối soát Food/Gaming (đã đồng bộ `SCRUM-35`) | **Không** |
| **Hóa đơn** (`Invoices`, `InvoiceDetails`) | Snapshot phát hành (`Subtotal`, `Discount`, `TotalAmount`, `CancelledAmount`) | Đối chiếu qua `/api/admin/reports/reconciliation` | Dùng để kiểm tra khớp nghĩa vụ, snapshot voucher, tiền hủy và liên kết `Payment.InvoiceId` — **không cộng vào doanh thu** | **Không** |

---

## 3. Công thức bất biến (Invariants) & Giải thích các ca biên khi demo

### 3.1. Công thức chuẩn
```text
Thu ròng Ví       = Σ|WalletTransaction(Debit: OrderPayment, GamingCharge)| − Σ WalletTransaction(Refund: OrderRefund)
Thu ròng Ngoài ví = Σ Payment(Cash/ZaloPay, Payment, Succeeded) − Σ Payment(Cash/ZaloPay, Refund, Succeeded)
Doanh thu ròng    = Thu ròng Ví + Thu ròng Ngoài ví
                  = CollectedAmount − RefundedAmount
                  = Sources[Food].NetRevenue + Sources[Gaming].NetRevenue
                  = PaymentMethods[Wallet].NetRevenue + PaymentMethods[Cash].NetRevenue + PaymentMethods[ZaloPay].NetRevenue
                  = Σ Daily[d].NetRevenue

Nạp ví thực nhận  = CounterCashCollectedAmount + ZaloPayCollectedAmount   (KHÔNG gồm CounterBonusAmount)
Nghĩa vụ hóa đơn  = Invoice.TotalAmount − Σ InvoiceDetail.CancelledAmount
```

### 3.2. Cách giải thích nhanh 5 câu hỏi thường gặp khi demo / bảo vệ
1. **"Khách nạp quầy 100.000đ, được tặng 15.000đ, ví tăng 115.000đ — vì sao Doanh thu = 0đ và Nạp ví thực nhận = 100.000đ?"**
   - Nạp ví là **tiền ứng trước**, chưa phát sinh tiêu dùng dịch vụ nên không tính vào doanh thu. Khi khách dùng ví đó chơi máy hoặc gọi món, hệ thống mới ghi nhận doanh thu từ ledger `GamingCharge` / `OrderPayment`. Tiền tặng `15.000đ` là khoản khuyến mãi ghi có ví nên tách riêng tại mục **Tiền tặng khuyến mãi nạp quầy** để giải thích chênh lệch giữa tiền mặt thực thu (`100.000đ`) và ledger ví (`115.000đ`).
2. **"Vì sao ngày 16/11 doanh thu hiển thị số âm `-50.000đ`?"**
   - Đơn ZaloPay thu `50.000đ` vào ngày 15/11 và được hoàn vào ngày 16/11. Theo policy kế toán đã chốt, khoản hoàn ghi nhận vào **ngày hoàn** (không sửa ngược báo cáo ngày 15/11 đã chốt), nên ngày 16/11 có `Thu = 0`, `Hoàn = 50.000đ`, `Doanh thu ròng = -50.000đ`.
3. **"Vì sao có cảnh báo `ZaloPay ghi nhận theo giờ xác nhận hệ thống`?"**
   - API Query Refund của ZaloPay không trả trường thời điểm thực hoàn từ phía nhà cung cấp (`ProviderOccurredAt = null`). Hệ thống giữ `PaymentTime = ConfirmedAt` và `PaymentTimeBasis = Confirmation`, đồng thời thống kê riêng trong `ConfirmationSummary` để minh bạch giới hạn, không bịa giờ provider.
4. **"Đơn ZaloPay đã hủy nhưng chưa hoàn tiền xong thì doanh thu và đối soát hiển thị thế nào?"**
   - Dòng `Refund` đang ở trạng thái `Pending` chỉ **giữ hạn mức hoàn** (chống hoàn vượt thu), **chưa trừ** khỏi `NetRevenue`. Đồng thời `/reconciliation` lập tức báo mã `ClosedOrderMoneyUnresolved` (hủy toàn đơn), `OrderRefundUnresolved` (hủy một phần chưa xuất hóa đơn) hoặc `InvoiceRefundUnresolved` (đã xuất hóa đơn) để nhân viên xử lý hoàn dứt điểm.
5. **"Nếu có bản ghi tiền lỗi thiếu căn cứ thời gian hoặc sai liên kết ví thì sao?"**
   - `GET /api/admin/reports` và `/export` trả **`409 Conflict`** và UI ẩn biểu đồ/tổng để **tuyệt đối không hiển thị số 0 gây hiểu nhầm**, đồng thời vẫn tải `/reconciliation` (`200 OK`) chỉ rõ mã lỗi (`PaymentTimeInvalid`, `WalletLinkInvalid`, `PaymentSourceInvalid`, ...) và ID bản ghi liên quan.

---

## 4. Bảng đối chiếu Doanh thu – Tiền – Tồn – Chứng từ – Voucher (Chạy trên SQL Server thật)

Bảng dưới ghi nhận kết quả chạy thực tế xuyên suốt các service tích hợp trên SQL Server cô lập trong hai bộ kiểm thử `RevenueOrderIntegrationChecks` (`--revenue-sql-checks`) và `reports-live.mjs` (`npm run test:reports:sql`):

| Bước kịch bản | Service thực thi thật | Ví khách (VND) | Tiền mặt / Nạp ví thực nhận | Doanh thu ròng (VND) | Giảm voucher (VND) | Hoàn tiền (VND) | Tồn kho (Bán / Hoàn) | Lượt voucher | Trạng thái đối soát (`/reconciliation`) |
| --- | --- | ---: | ---: | ---: | ---: | ---: | :---: | :---: | --- |
| 1. Nạp quầy `50.000đ` + tặng `5.000đ` | `CounterTopUpRepository` | `+55.000` | Nạp ví `+50.000` (bonus `5.000` tách riêng) | `0` | `0` | `0` | `0 / 0` | `0` | `IsBalanced = true` (0 lỗi) |
| 2. Đặt đơn Cash `60k + 40k`, voucher `REV10K` (`-10k`) — **chưa thu** | `OrderService.CreateAsync` + `VoucherService` + `InventoryService` | `55.000` | Cash chờ thu `90.000` | `0` | `0` | `0` | `-2 / 0` | `1` (đang dùng) | `IsBalanced = true` (0 lỗi) |
| 3. Thu tiền mặt đơn trên (`Basis=Confirmation`) | `OrderService.CollectCashAsync` | `55.000` | Cash đã thu `+90.000`; chờ thu `0` | `90.000` (Food) | `10.000` | `0` | `-2 / 0` | `1` | `IsBalanced = true`; `ConfirmationSummary = 0` |
| 4. Đặt đơn Ví `40k + 15k`, voucher `REVP10` (`-5.5k` → `49.5k`) + Xuất hóa đơn | `OrderService.CreateAsync` + `InvoiceService.IssueAsync` | `5.500` (`-49.500`) | — | `139.500` (Food) | `15.500` | `0` | `-4 / 0` | `2` | `IsBalanced = true`; Hóa đơn `Paid = 49.500` |
| 5. Hủy 1 phần dòng `15k` (`SCRUM-41`) | `OrderCancellations.CancelAsync` | `19.000` (`+13.500`) | — | `126.000` (Food) | `14.000` | `13.500` | `-4 / +1` | `2` (giữ lượt) | `IsBalanced = true`; Hóa đơn `Cancelled = 13.500`, `Paid = 36.000` |
| 6. Hủy nốt dòng `40k` còn lại (`SCRUM-41`) | `OrderCancellations.CancelAsync` | `55.000` (`+36.000`) | — | `90.000` (Food) | `10.000` | `49.500` | `-4 / +2` | `1` (hoàn lượt `REVP10`) | `IsBalanced = true`; Hóa đơn `Cancelled = 49.500`, `Paid = 0` |
| 7. Đặt đơn 0đ (`15k`, voucher `REVFREE` 100%) | `OrderService.CreateAsync` | `55.000` | Không tạo Payment 0đ | `90.000` (Food) | `25.000` | `49.500` | `-5 / +2` | `2` | `IsBalanced = true`; `TopProducts` có món 0đ |
| 8. Mở phiên máy (`36.000đ/giờ`) → đóng phiên sau `> 1s` | `SessionRepository.OpenAsync` + `CloseAsync` | `55.000 − C` | — | `90.000 + C` (`Food 90k`, `Gaming C`) | `25.000` | `49.500` | `-5 / +2` | `2` | `IsBalanced = true`; `SessionsStarted >= 1`, tự xuất hóa đơn giờ |
| 9. Hoàn ZaloPay `50.000đ` ngày `16/11` cho đơn ngày `15/11` (`Basis=Confirmation`) | `reports-live.mjs` (SQL fixture — không gọi provider thật) | Không đổi | — | `-50.000` (ngày 16/11) | `0` | `50.000` | `-1 / +1` | `0` | `IsBalanced = true`; `ConfirmationSummary`: 1 GD, hoàn `50.000đ` |

> **Blocker P1 đang mở trước khi chốt Done (ZaloPay Sandbox — phụ thuộc `SCRUM-38`):**
> - Ca số 9 ở trên xác minh chính xác cách báo cáo và đối soát của `SCRUM-44` đọc khoản hoàn ZaloPay đã lưu trên SQL Server, **không** thay thế bằng chứng ZaloPay Sandbox thật.
> - Hiện tại `ZaloPaySandboxGateway` chỉ mới có tạo đơn, truy vấn và callback cho TopUp/Order; luồng gửi Refund, gọi Query Refund tới ZaloPay Sandbox và cập nhật chứng từ theo xác nhận gateway thuộc phạm vi `SCRUM-38` (xem ghi chú tại [OrderRefundManagement.cs](../Backend/src/CyberManagement.Application/Services/OrderRefundManagement.cs#L15-L17)) và workspace chưa có cấu hình secret Sandbox thật.
> - `SCRUM-44` giữ trạng thái **chưa Done** cho đến khi có đủ 3 giao dịch ZaloPay Sandbox thật (nạp ví, thanh toán đơn, hoàn tiền) để đối soát chéo trên DB và đủ xác nhận của các owner ở Mục 5 (hoặc quyết định chốt blocker của Trưởng nhóm).

---

## 5. Xác nhận đối chiếu theo từng Owner (bản chốt Giai đoạn 2 — chờ ký xác nhận trước khi duyệt Done)

| Owner | Module phụ trách | Nội dung cần đối chiếu | Trạng thái hiện tại |
| --- | --- | --- | --- |
| **Minh** | Ví, Ledger, Nạp quầy (có bonus), ZaloPay (`SCRUM-37`, `SCRUM-38`) | Tách tiền nạp quầy/ZaloPay & tiền tặng khỏi doanh thu; đối soát `WalletTransaction` ↔ `Payment` & hoàn ZaloPay | Đã đối chiếu kỹ thuật trên nền `0eb3059` (`--revenue-sql-checks` 25/25, `--revenue-api-checks` 59/59 PASS) — chờ xác nhận owner |
| **Khang** | Đơn món, Thanh toán, Hủy/Hoàn, Menu demo (`SCRUM-41`, `SCRUM-42`) | Thu Cash (`Confirmation` basis), hủy một phần/toàn phần, hoàn ví/ZaloPay, `ReplacementOfRefundId`, `TopProducts` snapshot | Đã đối chiếu kỹ thuật trên nền `0eb3059` — chờ xác nhận owner & Trưởng nhóm duyệt PR |
| **Phúc** | Máy, Phiên, Tiền giờ, Home, Realtime (`SCRUM-39`) | `SessionCharge` ↔ `GamingCharge` ledger ↔ hóa đơn tiền giờ; số phiên & công suất máy (`--sessions-only` 73/73 + `--revenue-sql-checks` 25/25 PASS) | Đã merge `SCRUM-39` (`0eb3059`), chạy đối chiếu phiên–doanh thu bản cuối đạt — chờ xác nhận owner |
| **Đại** | Auth, Quyền, Giải đấu, UI Voucher (`SCRUM-35`) | Ma trận quyền `report.view` (Admin/Manager vs Cashier/Waiter/Technician/Customer); loại `TournamentFee`/`TournamentRefund` khỏi doanh thu Food/Gaming; đồng bộ 2 migration mới (`29` migrations) | Đã merge `SCRUM-35`, đồng bộ DBML/SQL & kiểm chứng kỹ thuật đạt — chờ xác nhận owner |
| **Trường** | Kho, Hóa đơn, Voucher, Báo cáo, DB (`SCRUM-43`, `SCRUM-44`) | API/UI/CSV báo cáo, quy tắc đối soát, ERD/DBML/SQL & DB thử mới | Đã hoàn thành toàn bộ Giai đoạn 1 & Giai đoạn 2 (đã gộp đủ `SCRUM-35` & `SCRUM-39`, toàn bộ bộ test Backend/Frontend/SQL/Browser PASS) — sẵn sàng mở PR |

---

## 6. Lỗi chặn đã phát hiện và khắc phục trong SCRUM-44

1. **`Cash` từ `OrderService.CollectCashAsync` gây `409 PaymentTimeInvalid` trên báo cáo:** `OrderService` lưu `PaymentTimeBasis = "Confirmation"` với `PaymentTime == ConfirmedAt`, trong khi `RevenueAccounting.ValidTime` cũ chỉ cho phép `Source` đối với `Cash`. Đã sửa chấp nhận cả `Source` và `Confirmation` khi `PaymentTime == ConfirmedAt`, vẫn chặn `409` nếu lệch mốc thời gian; giới hạn `ConfirmationSummary` chỉ cho giao dịch `ZaloPay` thiếu giờ provider.
2. **Định dạng `SourceId` hoàn ví dạng ID dòng đơn (`SCRUM-41`):** `RevenueQueries` đã mở rộng tải cả `SourceId = "{OrderDetailId}"` bên cạnh `"{OrderId}:{OrderDetailId}"`.
3. **Bổ sung đối soát hủy một phần & hoàn thay thế ZaloPay (`SCRUM-41`):** phát hiện `OrderRefundUnresolved` khi đơn hủy một phần chưa xuất hóa đơn vẫn còn thu ròng vượt nghĩa vụ, và `RefundReplacementInvalid` khi `ReplacementOfRefundId` không khớp khoản hoàn ZaloPay `Failed` hợp lệ.
4. **Trang `/admin/reports` cũ dùng dữ liệu demo local (`adminModel.reportData`):** đã chuyển hoàn toàn sang API thật (`reportApi.js`, `ReportsPage.jsx`, `GET /api/admin/reports/export`), không còn fallback mock.

---

## 7. Lệnh tái hiện kiểm thử hồi quy

Chạy từ thư mục gốc repository:

```powershell
# 1. Build toàn bộ Backend
.\scripts\dotnet-local.cmd build Backend/CyberManagement.slnx --no-restore

# 2. Kiểm thử nghiệp vụ & truy vấn báo cáo (không cần SQL)
.\scripts\dotnet-local.cmd run --no-build --project Backend/tests/CyberManagement.API.Checks -- --revenue-service-checks
.\scripts\dotnet-local.cmd run --no-build --project Backend/tests/CyberManagement.API.Checks -- --revenue-query-checks
.\scripts\dotnet-local.cmd run --no-build --project Backend/tests/CyberManagement.API.Checks -- --revenue-api-di-checks

# 3. Kiểm thử SQL tích hợp service thật & API thật (tự tạo/dọn DB cô lập, không đụng DB chung)
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True'
.\scripts\dotnet-local.cmd run --no-build --project Backend/tests/CyberManagement.API.Checks -- --revenue-sql-checks
.\scripts\dotnet-local.cmd run --no-build --project Backend/tests/CyberManagement.API.Checks -- --revenue-api-checks

# 4. Kiểm thử Frontend unit, render smoke, models, build và hồi quy trình duyệt thật UI–API–SQL
npm --prefix frontend run test:reports
npm --prefix frontend run test:frontend:render
npm --prefix frontend run test:frontend:models
npm --prefix frontend run build
npm --prefix frontend run test:reports:sql
Remove-Item Env:AUTH_CHECKS_SQL_CONNECTION
```
