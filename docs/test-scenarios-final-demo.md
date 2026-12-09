# Kịch bản Test & Demo toàn bộ chức năng hệ thống NEXORA CYBER

> **Mục đích:** Kịch bản kiểm thử end-to-end phủ đủ 12 màn hình Admin, 6 màn hình Client và các tích hợp nền tảng (JWT/RBAC, SignalR 2 máy LAN, ZaloPay Sandbox, OP.GG, ML chia đội), dùng cho buổi diễn tập toàn nhóm (SCRUM-36 / S3-D-2) và báo cáo/demo với giảng viên.
>
> **Hướng dẫn cài đặt & cấu hình môi trường:** xem [setup-and-final-demo-guide.md](setup-and-final-demo-guide.md).

---

## 0. Chuẩn bị trước buổi test / demo (Pre-condition)

1. **Dịch vụ đang chạy trên Máy A:**
   - **SQL Server (`.\SQLEXPRESS`):** DB `CyberManagement_Dev` (29 migrations, 45 bảng nghiệp vụ; đã seed 5 nhân viên, 62 món menu có tồn kho, 12 máy, 2 voucher `NEXORA10`/`GIAM15K`, 1 giải đấu + 11 đăng ký).
   - **Backend API (.NET 10):** `http://127.0.0.1:5088` (`/health` trả `200 OK`, Swagger tại `/swagger`).
   - **Frontend (React/Vite):** `http://127.0.0.1:5173` (hoặc chạy `--host 0.0.0.0 --port 5173` khi demo 2 máy LAN).
   - **OP.GG Adapter (cho mục giải đấu):** `node Backend/integrations/opgg/index.js` (cổng `8787`).
2. **Hai phiên trình duyệt tách biệt (hoặc Máy A & Máy B trên cùng LAN):**
   - **Cửa sổ 1 (Admin / Nhân viên):** `/admin/auth` — `admin`, `waiter01`, `tech01` (mật khẩu cấu hình qua User Secrets).
   - **Cửa sổ 2 (Ẩn danh hoặc Máy B — Khách hàng):** `/client/auth` — tài khoản test `0901234567` / `TestCustomer-2026!`.

---

## 1. Xác thực, Phân quyền & Quản lý Nhân viên (Auth / RBAC / Staff)

| Mã TC | Chức năng / Route | Vai trò | Các bước thao tác | Kết quả mong đợi | Kết quả thực tế |
| --- | --- | --- | --- | --- | --- |
| **TC-01** | Đăng nhập nhân viên (`/admin/auth`) | Admin | 1. Nhập sai mật khẩu và bấm Đăng nhập.<br>2. Nhập đúng `admin` và mật khẩu hợp lệ. | 1. Báo lỗi `401`, không lưu phiên.<br>2. Lưu JWT vào `localStorage` (`cybermanagement.auth.v1`) và điều hướng vào `/admin`. | [ ] Đạt / [ ] Chưa đạt |
| **TC-02** | Phân quyền theo Role (RBAC) | Waiter (`waiter01`) | 1. Đăng nhập `waiter01`, quan sát menu sidebar.<br>2. Gõ trực tiếp URL `/admin/staff` và `/admin/reports`. | 1. Chỉ hiện các màn hình được cấp quyền.<br>2. Route không có quyền bị chặn/điều hướng về trang mặc định; gọi API trái quyền trả `403`. | [ ] Đạt / [ ] Chưa đạt |
| **TC-03** | Quản lý nhân viên & Audit (`/admin/staff`) | Admin | 1. Tạo nhân viên mới (mật khẩu ≥ 12 ký tự có chữ + số).<br>2. Sửa thông tin nhân viên.<br>3. Khóa tài khoản (`IsActive = false`). | Tạo/sửa/khóa thành công và ghi `AuditLogs`. Nhân viên bị khóa đang giữ JWT cũ gọi API lập tức bị chặn `403` (`ActiveAccount`). | [ ] Đạt / [ ] Chưa đạt |
| **TC-04** | Chống ghi đè đồng thời (RowVersion) | Admin | 1. Mở form sửa cùng 1 nhân viên ở 2 tab.<br>2. Tab 1 lưu trước, Tab 2 lưu sau bằng `expectedVersion` cũ. | Tab 1 trả `200`; Tab 2 trả `409 Conflict` (`VersionConflict`), yêu cầu tải lại, không ghi đè dữ liệu. | [ ] Đạt / [ ] Chưa đạt |
| **TC-05** | Đổi mật khẩu chính chủ | Nhân viên | 1. Bấm nút **Đổi mật khẩu** ở sidebar.<br>2. Thử mật khẩu yếu (< 12 ký tự).<br>3. Nhập mật khẩu mới hợp lệ và xác nhận. | Mật khẩu yếu trả `400`; mật khẩu hợp lệ trả `204`, ghi `AuditLogs`, đăng nhập lại bằng mật khẩu mới thành công. | [ ] Đạt / [ ] Chưa đạt |
| **TC-06** | Tự đăng xuất khi JWT hết hạn / Logout | Admin / Khách | 1. Để token hết hạn (hoặc làm sai token để API trả `401`).<br>2. Hoặc bấm **Đăng xuất** ở 1 tab khi đang mở 2 tab. | Tự xóa `cybermanagement.auth.v1`, đóng kết nối SignalR, chuyển về `/admin/auth` hoặc `/client/auth` và đồng bộ đăng xuất sang tab còn lại. | [ ] Đạt / [ ] Chưa đạt |

---

## 2. Khách hàng, Hồ sơ & Ví điện tử (Customers / Wallet / TopUp)

| Mã TC | Chức năng / Route | Vai trò | Các bước thao tác | Kết quả mong đợi | Kết quả thực tế |
| --- | --- | --- | --- | --- | --- |
| **TC-07** | Tạo & quản lý khách hàng (`/admin/customers`) | Admin / Cashier | 1. Tạo khách mới (Họ tên, SĐT chưa trùng, Email, Mật khẩu).<br>2. Thử tạo lại cùng SĐT.<br>3. Tìm kiếm/lọc theo tên hoặc SĐT. | Tạo mới `201` (số dư `0đ`); trùng SĐT trả `409`; danh sách tìm/lọc đúng dữ liệu SQL. | [ ] Đạt / [ ] Chưa đạt |
| **TC-08** | Đăng nhập & cập nhật hồ sơ khách (`/client/auth`, `/client/account`) | Khách hàng | 1. Đăng nhập `0901234567`.<br>2. Vào `/client/account` đổi họ tên/email → lưu → F5 trang. | Lưu thành công qua `PUT /api/customers/me`, F5 giữ đúng dữ liệu mới; khách không truy cập/sửa được hồ sơ khách khác. | [ ] Đạt / [ ] Chưa đạt |
| **TC-09** | Nạp tiền mặt tại quầy + tiền tặng (`/client/wallet` → `/admin/topups`) | Khách + Admin | 1. Khách chọn mệnh giá **50.000đ** gửi yêu cầu nạp.<br>2. Admin mở `/admin/topups` xác nhận đã thu đủ `50.000đ`. | Hiển thị tách bạch Tiền mặt (`50.000đ`), Tiền tặng (`5.000đ`), Tổng (`55.000đ`). Sau duyệt, ví khách tự cập nhật `+55.000đ` (SignalR `WalletChanged`) và ghi 1 ledger `TopUp`. | [ ] Đạt / [ ] Chưa đạt |
| **TC-10** | Chống nạp/duyệt lặp (Idempotency) | Khách + Admin | 1. Khi đang có 1 yêu cầu `Pending`, khách thử gửi thêm yêu cầu mới.<br>2. Admin thử duyệt lại yêu cầu đã `Approved`. | Mỗi khách chỉ có tối đa 1 `Pending`; gửi/duyệt lặp không cộng ví lần 2, số dư luôn khớp tổng ledger. | [ ] Đạt / [ ] Chưa đạt |
| **TC-11** | Nạp ví qua ZaloPay Sandbox *(khi bật tunnel HTTPS)* | Khách | Vào `/client/wallet` → chọn ZaloPay → tạo mã 20.000đ → bấm **Kiểm tra trạng thái** (Sync). | Sinh QR đúng URL `sb-openapi.zalopay.vn`; khi chưa thanh toán giữ trạng thái `Pending`, ví không tự cộng trước khi server xác minh receipt. | [ ] Đạt / [ ] Chưa đạt |

---

## 3. Phòng máy, Bảo trì, Phiên chơi & SignalR LAN (Computers / Sessions / Realtime)

| Mã TC | Chức năng / Route | Vai trò | Các bước thao tác | Kết quả mong đợi | Kết quả thực tế |
| --- | --- | --- | --- | --- | --- |
| **TC-12** | CRUD Loại máy & Máy tính (`/admin/computers`) | Admin | Tạo loại máy / thêm máy mới → sửa thông tin → thử xóa máy chưa có phiên. | Lưu đúng SQL, phân đúng theo phòng (`Standard Zone`, `VIP Gaming`, `Esports Arena`). | [ ] Đạt / [ ] Chưa đạt |
| **TC-13** | Bảo trì máy tính (`/admin/computers`) | Admin / Technician | Chuyển máy `PC-02` sang **Bảo trì** (có ghi chú) → thử mở phiên trên `PC-02` → hoàn tất bảo trì. | Ghi `ComputerMaintenance`, chặn mở phiên khi đang bảo trì; hoàn tất đưa máy về `Available`. | [ ] Đạt / [ ] Chưa đạt |
| **TC-14** | Đồng bộ Realtime 2 máy LAN (SignalR) | Admin (Máy A) + Waiter (Máy B) | 1. Máy B mở `/admin/computers` (không F5). Máy A đổi trạng thái bảo trì `PC-02` (đo 10 lượt).<br>2. Tắt mạng B, A đổi trạng thái, bật lại mạng B. | 1. Máy B tự cập nhật trong **≤ 2 giây** không F5.<br>2. Khi online lại, B tự reconnect và đồng bộ lại trạng thái bị bỏ lỡ. | [ ] Đạt / [ ] Chưa đạt |
| **TC-15** | Mở phiên chơi & hiển thị Home khách (`/admin/computers` → `/client/home`) | Admin + Khách | Admin mở phiên cho khách `0901234567` trên máy `PC-01` → Khách mở `/client/home`. | `PC-01` chuyển `InUse`; `/client/home` hiện đúng máy đang ngồi, cấu hình, đơn giá (`12.000đ/h`), thời gian chơi và số dư ví. | [ ] Đạt / [ ] Chưa đạt |
| **TC-16** | Worker tính tiền giờ & tự đóng khi hết tiền | Hệ thống (Worker) | Để phiên chạy qua chu kỳ worker (10s) hoặc mở phiên với khách số dư nhỏ (VD `1.000đ`). | Worker tự trừ chênh lệch `ceil(priceSnapshot * elapsedSeconds / 3600)` vào `SessionCharges` + ledger `GamingCharge`; không đủ trả giây tiếp theo tự đóng phiên với actor `System` và giải phóng máy. | [ ] Đạt / [ ] Chưa đạt |
| **TC-17** | Đóng phiên thủ công & hóa đơn tiền giờ | Admin | Admin bấm **Đóng phiên** cho `PC-01`. | Quyết toán nốt phí giờ, giải phóng `PC-01` về `Available`, liên kết khoản thu vào **hóa đơn tiền giờ riêng** (tách khỏi hóa đơn đồ ăn). | [ ] Đạt / [ ] Chưa đạt |

---

## 4. Danh mục, Menu, Vòng quay, Voucher & Đặt món (Catalog / Promotions / Ordering)

| Mã TC | Chức năng / Route | Vai trò | Các bước thao tác | Kết quả mong đợi | Kết quả thực tế |
| --- | --- | --- | --- | --- | --- |
| **TC-18** | Quản lý Danh mục & Sản phẩm (`/admin/products`) | Admin | Tạo/sửa danh mục & sản phẩm (kèm `ImageUrl` `/food/...`), ngừng bán 1 món. | Lưu đúng SQL (tồn ban đầu `0`, không sửa tồn từ màn hình sản phẩm); món ngừng bán không xuất hiện để đặt trên menu khách. | [ ] Đạt / [ ] Chưa đạt |
| **TC-19** | Xem Menu & Vòng quay gợi ý (`/client/ordering`) | Khách (đang có phiên) | Xem menu theo danh mục, kiểm tra ảnh món; mở **Vòng quay gợi ý** quay món → thêm vào giỏ. | Ảnh hiển thị đúng; món hết tồn bị khóa nút thêm; vòng quay chỉ quay các món còn tồn và món dừng khớp kết quả thêm vào giỏ. | [ ] Đạt / [ ] Chưa đạt |
| **TC-20** | Quản lý Voucher (`/admin/promotions`) | Admin | Tạo voucher `TEST20` (giảm %, đơn tối thiểu, hạn mức tổng & mỗi khách, ngày hiệu lực) → tắt/bật trạng thái. | Lưu SQL; chặn giá trị âm/ngày ngược; voucher đang tắt không áp được khi khách đặt món. | [ ] Đạt / [ ] Chưa đạt |
| **TC-21** | Đặt món bằng **Ví** có áp **Voucher** (`/client/ordering`) | Khách | Thêm 2 món tổng ≥ 50.000đ → áp mã `GIAM15K` → chọn thanh toán **Wallet** → Đặt đơn. | Server tính giá, giảm `15.000đ`, trừ ví, trừ tồn kho và tăng lượt voucher trong **cùng 1 transaction**; đơn ở trạng thái đã thanh toán (`Pending` chờ làm món). | [ ] Đạt / [ ] Chưa đạt |
| **TC-22** | Đặt món **Tiền mặt (Cash)** & chặn nhận món khi chưa thu tiền (`/client/ordering` → `/admin/orders`) | Khách + Cashier/Admin + Waiter | 1. Khách đặt 1 đơn chọn **Cash**.<br>2. Đăng nhập **Waiter** (`waiter01`, có `order.status.update`, không có `payment.create`) vào `/admin/orders`: kiểm tra không có nút xác nhận thu tiền và thử bấm **Nhận làm món** khi đơn chưa thanh toán.<br>3. Đăng nhập **Cashier** (`cashier01`) hoặc **Admin** (có `payment.create`) bấm **Xác nhận đã thu tiền mặt**.<br>4. Quay lại **Waiter** bấm **Nhận làm món**. | Waiter bị chặn nhận món khi đơn chưa thanh toán đủ và không thấy nút thu tiền; sau khi Cashier/Admin xác nhận thực thu tiền mặt, Waiter nhận làm món thành công. | [ ] Đạt / [ ] Chưa đạt |
| **TC-23** | Hủy món / Yêu cầu hủy & Hoàn tiền (`/client/ordering` → `/admin/orders`) | Khách + Admin | 1. Khách gửi yêu cầu hủy đơn/món.<br>2. Nhân viên vào `/admin/orders` duyệt (hoặc từ chối) yêu cầu hủy. | Duyệt hủy đơn đã trả bằng Ví → hoàn đúng tiền vào ví qua ledger `Refund` và trả lại tồn kho đúng 1 lần; đơn Cash đã thu tiền bị khóa hủy theo policy. | [ ] Đạt / [ ] Chưa đạt |
| **TC-24** | Đặt món bằng **ZaloPay** & giữ chỗ 15 phút *(khi bật Sandbox)* | Khách | Đặt đơn chọn `ZaloPay`. | Đơn ở trạng thái `AwaitingPayment`, giữ tồn & lượt voucher trong 15 phút (`ReservedUntilUtc`); hết hạn chưa thanh toán `OrderCheckoutWorker` tự trả tồn & lượt voucher. | [ ] Đạt / [ ] Chưa đạt |

---

## 5. Kho, Hóa đơn & Báo cáo Doanh thu (Inventory / Invoices / Reports)

| Mã TC | Chức năng / Route | Vai trò | Các bước thao tác | Kết quả mong đợi | Kết quả thực tế |
| --- | --- | --- | --- | --- | --- |
| **TC-25** | Nhập kho, Điều chỉnh & Biến động kho (`/admin/inventory`) | Admin | 1. Kiểm tra tồn món vừa bán ở TC-21 (đã giảm đúng số lượng).<br>2. Nhập thêm `+20` (`Receive`).<br>3. Điều chỉnh `-2` (`Adjust`) kèm lý do.<br>4. Thử điều chỉnh làm âm tồn. | Tồn cập nhật chính xác; chặn tồn âm; lịch sử hiện đủ `Receive`/`Sale`/`Adjust`/`Refund` theo giờ Việt Nam (`UTC+07:00`). | [ ] Đạt / [ ] Chưa đạt |
| **TC-26** | Phát hành, Xem, In & Xuất CSV Hóa đơn (`/admin/invoices`, `/client/invoices`) | Admin + Khách | 1. Admin xem hóa đơn tiền giờ (TC-17) và phát hành hóa đơn cho đơn món (TC-21/22), bấm In / Xuất CSV.<br>2. Khách mở `/client/invoices`. | Hóa đơn tiền giờ và hóa đơn món ăn tách riêng; giữ nguyên snapshot giá/voucher lúc mua; CSV xuất sạch; khách chỉ thấy hóa đơn của chính mình. | [ ] Đạt / [ ] Chưa đạt |
| **TC-27** | Báo cáo Doanh thu & Đối chiếu (`/admin/reports`, `/admin/dashboard`) | Admin | Chọn khoảng ngày hôm nay tại `/admin/reports`, đối chiếu doanh thu tiền giờ, doanh thu đồ ăn, hoàn tiền và tổng thực thu. | **Nạp ví (TC-09) KHÔNG bị tính là doanh thu**; doanh thu khớp tổng đơn món + phí phiên đã thu trừ hoàn tiền (TC-23). | [ ] Đạt / [ ] Chưa đạt |

---

## 6. Giải đấu, OP.GG & Chia đội ML / Balanced (Tournaments / OP.GG / ML)

| Mã TC | Chức năng / Route | Vai trò | Các bước thao tác | Kết quả mong đợi | Kết quả thực tế |
| --- | --- | --- | --- | --- | --- |
| **TC-28** | Tạo & Mở đăng ký giải đấu (`/admin/tournaments`) | Admin | Tạo giải VALORANT mới (lệ phí `0đ` hoặc có phí, mốc thời gian hợp lệ) → chuyển sang `RegistrationOpen`. | Lưu SQL, phát SignalR; chặn tạo nếu mốc thời gian không hợp lệ. | [ ] Đạt / [ ] Chưa đạt |
| **TC-29** | Khách đăng ký giải & hủy đăng ký (`/client/tournaments`) | Khách | 1. Khách `0901234567` đăng ký giải nhập Riot ID hợp lệ (`Name#TAG`).<br>2. Thử đăng ký trùng.<br>3. Thử hủy đăng ký. | Đăng ký thành công; chặn đăng ký trùng; hủy trước hạn hoàn lệ phí đúng policy. | [ ] Đạt / [ ] Chưa đạt |
| **TC-30** | Làm mới thống kê OP.GG thật (`/admin/tournaments`, `/client/tournaments`) | Admin / Khách | Bấm **Làm mới OP.GG** cho 1 đăng ký (khi `node Backend/integrations/opgg/index.js` đang chạy). *(Lưu ý: để chạy tiếp TC-31 trên DB mới, cần làm mới OP.GG thành công cho đủ cả 10 đăng ký `Registered`.)* | Lưu snapshot JSON canonical + SHA-256 vào `RegistrationStatsSnapshots`; nếu OP.GG lỗi/rate-limit hiển thị lỗi thật, không bịa chỉ số. | [ ] Đạt / [ ] Chưa đạt |
| **TC-31** | Preview chia đội (`ML` vs `Balanced`) & Xác nhận lưu đội (`/admin/tournaments`) | Admin | **Điều kiện đầu vào:** Giải đấu có **đúng 10 đăng ký ở trạng thái `Registered`** (đủ 2 đội 5 người) và **cả 10 người đều đã có snapshot OP.GG hợp lệ** (nếu thiếu dù chỉ 1 người, API trả `422 STATS_UNAVAILABLE`).<br>1. Chuyển giải đấu sang `RegistrationClosed`.<br>2. Bấm **Preview** chiến lược `ML`.<br>3. Chọn chiến lược `Balanced` (`rank-snake-v1`) → bấm **Xác nhận lưu đội**. | Khi chưa nạp model đạt gate, `ML` trả `503 MODEL_UNAVAILABLE` (không âm thầm fallback); `Balanced` chia đều 2 đội 5 người, trả `planToken`; Xác nhận lưu `Teams`/`TeamMembers`/`PlanSnapshot` + `AuditLogs`, khách thấy đội của mình tại `/client/tournaments`. | [ ] Đạt / [ ] Chưa đạt |
| **TC-32** | Chạy bộ kiểm thử tự động (bằng chứng kỹ thuật cho giảng viên) | Kỹ thuật | Chạy `CyberManagement.API.Checks`, `CyberManagement.TeamBalancing.Checks` và các script `test:*` của Frontend trên nền tích hợp `0eb3059` (`52047e0`). | Backend API Checks: **971 pass** (InMemory); ML Checks: **111 pass** (fixture); Frontend: **151 unit tests + 3 render smoke pass** (`104` ca chịu ảnh hưởng SCRUM-39 đã chạy lại trên `52047e0`). | [ ] Đạt / [ ] Chưa đạt |

---

## 7. Tóm tắt giới hạn thật khi báo cáo giảng viên

1. **Không khóa máy trạm Windows:** Dự án tập trung hệ thống web quản lý + thanh toán + realtime LAN; không xây ứng dụng desktop điều khiển hệ điều hành máy trạm.
2. **ZaloPay Sandbox:** Tích hợp **ZaloPay Sandbox chính thức** (`sb-openapi.zalopay.vn`), có HMAC/Query/Callback/hết hạn 15 phút và chống xử lý lặp; không dùng tiền thật.
3. **ML chia đội (ML.NET 5.0.1):** Đã xây đủ pipeline chuẩn bị dữ liệu, chống rò rỉ (temporal split + quarantine), huấn luyện SDCA Logistic Regression, bootstrap CI 95% và gate chất lượng (pass 111 test fixture). Do chưa có tập trận thật ≥ 1.000 trận / 200 người đạt gate nên mặc định `ML` trả `503 MODEL_UNAVAILABLE` và vận hành bằng thuật toán dự phòng **`Balanced` (`rank-snake-v1`)**.
4. **Cần đồng bộ trước khi nộp:** Chạy `CyberManagement.Inventory.Checks --export-schema` để đồng bộ lại [Backend/database/schema.dbml](../Backend/database/schema.dbml) với 29 migrations hiện tại.
