# Kịch bản demo: Menu → Giỏ → Đặt món → Yêu cầu hủy → Nhân viên duyệt/từ chối

**Task:** `S3-K-2 — Finalize-Menu-Cart-Ordering-Demo` (Jira `SCRUM-42`)
**Owner:** Khang (Trưởng nhóm) · **Reviewer:** Trưởng nhóm
**Ngày cập nhật:** 05/12/2026

Tài liệu này là kịch bản diễn tập và hướng dẫn chạy. Nó **không** phải xác nhận Task đã được nghiệm thu — quyết định duyệt cuối thuộc Trưởng nhóm.

## 1. Phạm vi Task S3-K-2

| Mục | Done khi | Trạng thái SCRUM-42 |
| --- | --- | --- |
| Menu, tìm/lọc, gợi ý, giỏ; chặn thao tác sai trạng thái và gửi lặp trên desktop/mobile | Giữ hành vi hiện có; snapshot giá/giảm được giữ | Đã có trên `dev` (S2-K-3/S2-U-1); SCRUM-42 bổ sung UI hủy và test |
| Đối chiếu đơn–hóa đơn–event admin/client | Tổng thu/hoàn khớp snapshot; hai vai trò xem cùng trạng thái sau commit | Luồng gợi ý → checkout → hủy/hoàn đã chạy qua browser test |
| Hồi quy ảnh món và vòng quay sau tích hợp | Món ở vùng chọn khớp kết quả và món được thêm vào giỏ | `suggestion-checkout` suite pass |
| Chuẩn bị menu demo có chủ đích và kịch bản khách–admin dựa trên API thật | Có bằng chứng admin nhận đơn và khách nhận trạng thái; không thay nguồn API bằng mock | Mục 2 bên dưới |

## 2. Thay đổi trong SCRUM-42

SCRUM-41 đã có sẵn API hủy (`POST /api/client/orders/{id}/cancellation-requests`, `POST /api/admin/orders/{id}/cancellations`, `POST /api/admin/orders/{id}/cancellation-requests/{requestId}/reject`) và các hàm trong `frontend/src/shared/orders/orderApi.js`. Phần còn thiếu là **UI gọi được các API đó** ở cả hai vai trò. SCRUM-42 nối UI vào contract có sẵn, không đổi contract.

### 2.1 Khách — `frontend/src/client/ordering/OrderingPage.jsx`

- Thêm `CancellationRequestDialog`: khách nêu lý do hủy rồi gửi yêu cầu. Nút gửi bị khóa khi lý do rỗng.
- `OrderDetailDialog` hiện nút **Yêu cầu hủy món** khi `orderCanRequestCancellation(order)` cho phép.
- Hiển thị trạng thái yêu cầu (đang chờ xử lý / được duyệt / bị từ chối) kèm lý do và phản hồi của nhân viên.
- Khi đã có yêu cầu đang chờ, nút gửi yêu cầu mới bị ẩn để chặn gửi lặp.
- Hộp thoại hủy được render bằng `createPortal` ra `document.body` — `<dialog>` không thể lồng trong `<dialog>` đang mở (`showModal()` chỉ chạy được cho phần tử trên cùng của modal stack).

### 2.2 Nhân viên — `frontend/src/admin/orders/OrdersPage.jsx`

- Khối **Yêu cầu hủy của khách** trong hộp chi tiết đơn, chỉ hiện với quyền `order.cancel`.
- **Duyệt hủy**: gửi `cancellationRequestId` + `expectedVersion` (rowversion) + `reason` lấy từ yêu cầu của khách.
- **Từ chối**: bắt buộc có lý do từ chối; nút bị khóa khi lý do rỗng.
- **Hủy trực tiếp tại quầy**: nhân viên hủy từng món kèm lý do, không cần khách gửi yêu cầu trước.

### 2.3 Kiểm thử

| Tệp | Nội dung |
| --- | --- |
| `frontend/src/client/ordering/orderingRules.test.js` | 9 test đơn vị: đối soát giỏ, danh mục không hoạt động, lọc tồn của vòng quay, payload checkout, yêu cầu voucher, payload hủy, quy tắc rowversion khi nhân viên hủy, chặn trạng thái sai |
| `frontend/tests/order-cancellation-flow.mjs` | Kịch bản browser end-to-end: khách gửi yêu cầu → nhân viên thấy lý do → từ chối (bắt buộc lý do) → duyệt (kèm `cancellationRequestId` + `expectedVersion`) |

### 2.4 Sửa lỗi có sẵn phát hiện khi làm SCRUM-42

- `frontend/src/client/ordering/OrderingPage.jsx`: dòng **"Giảm giá · \<code\>"** trong hộp chi tiết đơn dùng `order.discountAmount` (tổng giảm của **đơn**) thay vì `voucher.discountAmount` (giảm của **voucher**). Theo contract `backend/docs/004-order-checkout-contract.md`, `OrderDto.discountAmount` và `VoucherSnapshotDto.discountAmount` là hai trường khác nhau. Trang admin (`OrdersPage.jsx`) đã dùng đúng `order.voucher.discountAmount`. Với đơn một voucher, hai giá trị bằng nhau nên lỗi không lộ ra; đã sửa cho khớp contract và trang admin.


## 3. Điều kiện chạy

1. Backend đã chạy tại `http://127.0.0.1:5088` (API .NET 10 + SQL Server). Frontend dùng proxy `/api/*` về cổng này.
2. Đăng nhập khách: `0900000007` / `Workflow@2026`.
3. Đăng nhập nhân viên: `workflow-admin` / `Workflow@2026` — cần quyền `order.view`, `order.status.update`, `order.cancel`, `payment.create`.
4. Menu demo: nạp bằng `backend/database/NexoraMenuSeed.sql` vào `CyberManagement_Dev` (7 danh mục, 62 sản phẩm, có ảnh). Tồn mới = 0, cần nhập kho trước khi demo đặt món.

```powershell
# Chạy API
dotnet run --project backend/src/CyberManagement.Api

# Chạy frontend
.\scripts\npm-local.cmd --prefix frontend run dev
```

## 4. Kịch bản diễn tập

### Bước 1 — Menu, tìm/lọc (khách)

- Mở `/client/ordering`. Kiểm tra: danh mục hiện ra đúng ảnh `FoodArt`; món hết tồn bị chặn thêm vào giỏ.
- Gõ vào ô tìm kiếm (`mì`), lọc theo danh mục. Kết quả phải khớp ảnh/giá/tồn từ API, không dùng bộ menu trong tài liệu.
- **Mobile:** thu nhỏ viewport, kiểm tra bố cục không tràn ngang.

### Bước 2 — Vòng quay gợi ý

- Bấm **Gợi ý hôm nay**. Vòng quay giảm tốc dần, dừng ở một môn.
- Kiểm tra: môn dừng trong vùng chọn **khớp đúng** món hiển thị ở kết quả và món được thêm vào giỏ.
- Bấm **Quay lại** / **Thử lại** / **Đóng** — mọi trạng thái đều mở lại được và không mất lượt.
- Kiểm tra giới hạn tồn: món đã có trong giỏ không vượt quá tồn còn lại.

### Bước 3 — Giỏ và checkout

- Thêm món, đổi số lượng, xoá món. Tổng cập nhật theo giá **snapshot** từ API.
- Chọn voucher → xem giá trị thử trước khi áp.
- Thanh toán bằng **Ví NEXORA**: kiểm tra ví bị trừ **đúng một lần**, không trừ hai lần khi bấm lại.
- Chọn **Tiền mặt**: hiện đúng câu "Nhân viên sẽ thu tiền mặt khi phục vụ. Ví của bạn không bị trừ."
- Chọn **ZaloPay**: hiện QR Sandbox, tự kiểm tra lại trạng thái, không cần bấm thanh toán lần hai.

### Bước 4 — Khách gửi yêu cầu hủy (mới ở SCRUM-42)

1. Khách mở tab **Đơn của tôi**, bấm vào đơn vừa đặt → hộp **Chi tiết đơn #\<id\>**.
2. Bấm **Yêu cầu hủy món**. Hộp thoại mở với câu: *"Yêu cầu hủy chỉ gửi để nhân viên xem xét. Món, tồn và số dư ví của bạn chưa thay đổi."*
3. Bấm **Gửi yêu cầu hủy** khi lý do còn trống → nút phải bị khóa (bằng chứng chặn gửi lặp/thiếu dữ liệu).
4. Nhập lý do, ví dụ `Khách đổi ý`, rồi gửi.
5. Kết quả mong đợi: hộp thoại đóng lại, hộp chi tiết đơn hiện *"Đã gửi yêu cầu hủy. Nhân viên sẽ xử lý; món, tồn và ví của bạn chưa thay đổi."*
6. Mở lại hộp chi tiết: yêu cầu ở trạng thái **Đang chờ xử lý**, nút **Yêu cầu hủy món** không còn xuất hiện.

> Kiểm tra chéo: ví của khách **không** bị hoàn ở bước này. Khách không tự phê duyệt hoàn tiền.

### Bước 5 — Nhân viên duyệt (mới ở SCRUM-42)

1. Đăng nhập nhân viên, mở `/admin/orders`.
2. Bấm vào đơn → hộp **Xử lý đơn #\<id\>**, khối **Yêu cầu hủy của khách** hiện lý do khách đã gửi.
3. **Từ chối:** bấm **Từ chối** khi ô lý do còn trống → nút phải bị khóa. Nhập `Khách vẫn cần món` rồi gửi.
   - Kết quả: yêu cầu chuyển sang **bị từ chối**, hiện *Phản hồi: Khách vẫn cần món*.
4. **Duyệt hủy:** bấm **Duyệt hủy**. Gửi `cancellationRequestId` và `expectedVersion` (rowversion của đơn).
   - Kết quả: đơn chuyển **Cancelled**, món chuyển trạng thái hủy, tồn/hoàn được xử lý theo policy của API.
5. **Hủy trực tiếp tại quầy:** nhân viên hủy món kèm lý do mà không cần khách gửi yêu cầu trước.

### Bước 6 — Khách nhận trạng thái sau khi nhân viên xử lý

- Khách mở lại **Đơn của tôi** → đơn ở trạng thái **Đã hủy**, khối yêu cầu hủy hiện phản hồi của nhân viên.
- Hai vai trò phải thấy **cùng một trạng thái** sau khi nhân viên commit.

### Bước 7 — Hóa đơn

- Admin mở `/admin/invoices`, tìm hóa đơn của đơn vừa xử lý; in/xuất TXT/CSV.
- Đối chiếu tổng thu/hoàn với snapshot tiền/giảm trên đơn.

## 5. Lệnh kiểm tra đã chạy

| Lệnh | Kết quả |
| --- | --- |
| `.\scripts\npm-local.cmd --prefix frontend run test:frontend:models` | 81 test pass, 0 fail (gồm 9 test mới của SCRUM-42) |
| `.\scripts\npm-local.cmd --prefix frontend run test:frontend -- order-cancellation-flow` | pass — 6 kiểm tra: gửi yêu cầu kèm lý do, có `Idempotency-Key`, chặn gửi lặp, nhân viên thấy lý do, duyệt gửi `cancellationRequestId` + `expectedVersion`, từ chối bắt buộc lý do |
| `.\scripts\npm-local.cmd --prefix frontend run build` | build thành công |
| `.\scripts\npm-local.cmd --prefix frontend run test:frontend` | 12 suite: `realtime`, `tournament-preview`, `invoices`, `suggestion-checkout`, `opgg` pass; `routes`, `computers-api`, `admin-workflows`, `admin-controls`, `client-workflows`, `cross-tab`, `resilience` fail — **xem mục 6** |

Ảnh chụp màn hình của kịch bản hủy: `.tools/frontend-retest/<lần chạy>/scrum42-client-cancel-request.png` và `scrum42-admin-cancel-request.png`.

## 6. Giới hạn và việc chưa làm

- **Browser test dùng fixture API**, không dùng SQL Server thật. Nó kiểm tra phía frontend (UI, payload, idempotency key, rowversion, chặn trạng thái sai) theo đúng hình dạng response của API. Chạy tích hợp với SQL thật vẫn là phần của S3-K-1/S3-T-1 và kịch bản diễn tập mục 4.
- **7 suite browser fail có sẵn, không do SCRUM-42 gây ra.** Đã đối chiếu bằng worktree sạch tại `HEAD` (bc48f36) không có thay đổi của SCRUM-42: cùng 7 suite fail và **cùng nguyên nhân**. Chi tiết ở mục 7.
- **Chưa đổi** contract API, migration, hay logic server. SCRUM-42 chỉ nối UI có sẵn của S2-K-3/S2-U-1/SCRUM-41.
- **Chưa nối** đơn–hóa đơn–event realtime trong UI hủy: sau khi nhân viên xử lý, khách cần tải lại trang để thấy trạng thái mới. Realtime đơn thuộc S3-K-1/S3-D-1.
- **Chưa có** ảnh chụp từ chạy tích hợp với API/SQL thật; ảnh hiện có là từ fixture.
- **Chưa nghiệm thu**: Trưởng nhóm duyệt cuối.

## 7. Đối chiếu suite fail (không do SCRUM-42)

Đã tạo worktree sạch tại `HEAD` = bc48f36 (không có thay đổi SCRUM-42), chạy lại đúng 7 suite fail và so kết quả:

| Suite | Baseline `bc48f36` | Nhánh SCRUM-42 | Nguyên nhân (giống nhau ở cả hai) |
| --- | --- | --- | --- |
| `routes` | fail | fail | Timeout chờ `.cafe-heading, .home-heading, .tour-heading, .placeholder` |
| `computers-api` | fail | fail | Timeout chờ heading sau khi đăng nhập |
| `admin-workflows` | fail | fail | `Missing button: Thêm khách hàng` |
| `admin-controls` | fail | fail | `Missing/disabled: Xóa tìm kiếm` |
| `client-workflows` | fail | fail | `Missing button: Thêm khách hàng` / timeout heading |
| `cross-tab` | fail | fail | Timeout chờ heading |
| `resilience` | fail | fail | `TypeError: Cannot read properties of null (reading 'click')` |

Các suite này cần API thật đang chạy ở `http://127.0.0.1:5088`; khi chạy trong môi trường không có backend, các trang admin/client không dựng được nên selector bị thiếu. Không nằm trong phạm vi SCRUM-42 (chỉ nối UI hủy trong `OrderingPage.jsx` và `OrdersPage.jsx`), nên được giữ nguyên và giao cho owner của từng module.

