# Frontend React / Vite

Frontend có mã nguồn, package/lockfile, cấu hình Vite, tài nguyên public và
kiểm tra trình duyệt trong cùng thư mục này. Xem [bản đồ src](src/README.md)
và [kiến trúc repository](../docs/architecture.md). Hành vi bản demo admin được ghi trong [ADMIN_DEMO.md](ADMIN_DEMO.md).

## Chạy

Cần Node.js 22 trở lên. Từ thư mục gốc repository:

```powershell
cd frontend
npm.cmd ci
npm.cmd run dev
```

Mở URL Vite in ra. Các lệnh sau cũng chạy trong `frontend/`:

```powershell
npm.cmd run build
npm.cmd run test:frontend:models
npm.cmd run test:frontend:render
npm.cmd run test:frontend
```

Kiểm tra trình duyệt cần Chrome hoặc Edge; có thể chỉ định executable bằng
`CHROME_PATH`. Kết quả/ảnh kiểm tra nằm ở `.tools/frontend-retest/` tại gốc
repository. `npm.cmd run test:frontend -- opgg-live` kiểm tra nguồn OP.GG thật
và cần mạng; các suite mặc định dùng fixture cho OP.GG.

## Voucher quản trị (SCRUM-19)

Mở **Voucher** tại `/admin/promotions`: form tạo/sửa hỗ trợ phần trăm/số tiền
cố định, thời hạn theo giờ Việt Nam, ngưỡng đơn, trần giảm và hạn mức toàn hệ
thống/mỗi khách. Ô trần/hạn mức để trống là không giới hạn. Tắt thay cho xóa.
`promotion.view` được xem; `promotion.manage` được sửa. Cashier mặc định chỉ đọc.

Dùng [API/rule voucher của Trường](../Backend/docs/voucher-api.md).
Loading/lỗi/empty lấy từ API thật; lỗi server giữ nguyên nội dung form.
Event `PromotionChanged` chỉ gửi cho nhân viên có `promotion.view`; UI đọc lại
danh sách khi có event/kết nối lại. Không dùng localStorage để lưu voucher.

```powershell
npm.cmd --prefix frontend run test:vouchers
# Từ gốc repo, đặt AUTH_CHECKS_SQL_CONNECTION tới SQL Server thử nghiệm có quyền tạo DB:
npm.cmd --prefix frontend run test:vouchers:sql
```

Suite live tự tạo/migrate/xóa DB GUID riêng, đăng nhập qua UI và dùng API/Hub
thật. Cần Chrome/Edge hoặc `CHROME_PATH`; không trỏ tới DB nghiệp vụ.

## Auth frontend

Trang nhân viên giữ nguyên `roleName` từ API cho bảng, bộ lọc và thống kê.
Không fallback về nhân viên demo: khi đang tải hoặc tải lỗi, ẩn bảng/thống kê,
vô hiệu nút thêm và hiển thị trạng thái tải hoặc lỗi kèm nút **Thử lại**.
Sau khi lưu/khóa/mở khóa, danh sách cũ bị vô hiệu cho đến khi tải lại thành công.
Response rỗng là danh sách rỗng thật, không phải lỗi và không sinh dữ liệu mẫu.
Form tạo/sửa tải catalog từ `GET /api/admin/roles`, tra tên vai trò hiện tại
sang `roleId` và không giả định ID cố định. Khi sửa hồ sơ mà không đổi vai trò,
request bỏ `roleId`; nếu catalog lỗi hoặc rỗng, form báo lỗi và không cho lưu.
Mật khẩu ban đầu có 12–72 ký tự, ít nhất một chữ và một số; API kiểm tra độc lập
với form và trả lỗi 400 nếu không đạt policy.
Form sửa gửi `expectedVersion` lấy từ chính hồ sơ đang hiển thị. Nếu API trả 409,
giữ dữ liệu chưa lưu, hiện lỗi và nút **Tải lại danh sách**; không tự ghi đè hay
tự retry bằng token mới. Sau tải lại, mở form để sửa trên phiên bản server mới.
Kiểm tra hồi quy bằng `npm.cmd run test:frontend -- staff-roles` (API fixture).

Form nhân viên gọi và chờ `POST /api/employees` hoặc `PUT /api/employees/{id}`
trước khi báo lưu và tải lại danh sách; không dùng `saveAccount`/commit kho demo.
Proxy Vite (dev/preview) chuyển cả `/api/employees` tới backend, không chỉ các
route `/api/admin`; base API client vẫn là `/api`, không lặp thành `/api/api`.
Kiểm tra trình duyệt với SQL thật (cần `AUTH_CHECKS_SQL_CONNECTION` cho SQL test
và `DOTNET_EXE` nếu SDK không có trong PATH), từ gốc repository:
`node frontend\tests\run-computers-live.mjs staff-live`.
Runner tái sử dụng host kiểm thử SQL, tạo/xóa database riêng; không dùng DB ứng dụng.
Suite đăng nhập thật, tạo/sửa tên–điện thoại–role bằng UI, đọc SQL độc lập và reload
trình duyệt để đối chiếu; kiểm tra API 400 không báo thành công, không ghi kho demo.

Người có `employee.view` nhưng thiếu `employee.manage` (Manager theo catalog)
chỉ xem bảng/chi tiết/thống kê: không có nút thêm/sửa/khóa và không mount form
gọi catalog role. API vẫn kiểm tra quyền độc lập.
Mọi nhân viên có nút **Đổi mật khẩu** ở sidebar, kể cả không có `employee.view`.
Form gửi `currentPassword/newPassword/confirmNewPassword` tới
`POST /api/auth/change-password`, không gửi EmployeeId. Lỗi 400 hiện trong form,
không đăng xuất; chặn gửi lặp khi đang lưu. Chỉ báo thành công sau 204,
đóng/xóa form; không giữ mật khẩu khi mở lại và không thu hồi JWT đang dùng.

Đăng nhập nhân viên và khách dùng chung API client tại `src/shared/auth/api.js`.
Nhân viên gọi `POST /api/auth/login` bằng `username/password`; khách gọi
`POST /api/auth/customer/login` bằng `phone/password`. Sau đăng nhập, frontend
đọc `/api/auth/me` hoặc `/api/auth/customer/me` để xác nhận phiên và lấy danh
tính/quyền từ server. JWT được giữ trong `localStorage`; role và permissions
không được khôi phục từ storage. API là nơi thực thi quyền cuối cùng.

Khi chạy dev, khởi động API tại `http://127.0.0.1:5088` rồi chạy Vite. Mặc định
Vite proxy `/api` tới API này. Có thể đặt trong `frontend/.env.local`:

```dotenv
VITE_API_PROXY_TARGET=http://127.0.0.1:5088
VITE_API_BASE_URL=/api
```

`VITE_API_PROXY_TARGET` chỉ dùng cho proxy dev. Khi deploy frontend và API khác
origin, đặt `VITE_API_BASE_URL` thành base URL API, ví dụ
`https://api.example.test/api`, và cấu hình CORS phía API cho origin frontend.
Không đặt signing key, mật khẩu seed hoặc credential trong biến `VITE_*`.

Chạy test API client bằng `npm.cmd run test:auth`. Kiểm tra tích hợp thủ công
cần SQL Server/API đã cấu hình theo [Backend auth guide](../backend/docs/001-monorepo.md):

Từ thư mục gốc repo, chạy HTTP/persistence checks backend bằng:

```powershell
.\scripts\dotnet-local.cmd run --project backend\tests\CyberManagement.API.Checks
```

Mặc định harness dùng InMemory và tự seed tài khoản kiểm thử. Để chạy cùng bộ
checks qua SQL Server, cung cấp `AUTH_CHECKS_SQL_CONNECTION` trỏ tới SQL Server
test mà tài khoản có quyền tạo/xóa database. Harness tạo database tên ngẫu nhiên,
chạy migration/seed rồi xóa database đó; không trỏ tới database dùng chung hoặc
production. Không commit connection string. Bộ checks bao gồm login hợp lệ/sai,
seed lặp và gọi `/api/admin/roles` bằng role thiếu quyền để xác nhận `403`.

- Đăng nhập đúng nhân viên và khách; xác nhận `/me` trả đúng role/permissions và
	điều hướng vào khu vực tương ứng.
- Đăng nhập sai mật khẩu nhận `401` và hiện lỗi; nhân viên vô hiệu hóa hoặc khách
	bị khóa nhận `403`.
- Đăng nhập với từng role seed; sidebar chỉ hiện module có permission. Mở trực
	tiếp route thiếu quyền phải quay về trang tổng quan; gọi trực tiếp API nghiệp
	vụ thiếu quyền vẫn phải nhận `403`.
- Làm token hết hạn (đặt lifetime dev tối thiểu 1 phút), gọi API hoặc chờ hết
	hạn; token bị xóa và UI chuyển về đúng màn đăng nhập với thông báo hết phiên.
- Đăng xuất gửi endpoint đúng loại tài khoản và xóa token cả khi API logout lỗi;
	đăng xuất ở tab khác cũng đóng phiên UI.

Module nghiệp vụ dùng `apiRequest(path, options)` từ
`src/shared/auth/api.js`. Hàm tự gắn bearer token, trả JSON/text đã parse, và
ném `Error` có `status`/`body`; response `401` xóa phiên và phát event
`cybermanagement:auth-expired`. Module vẫn phải để API xác minh permission;
không dùng role phía UI để thay thế `[Authorize]`.

## Trạng thái tích hợp

Các màn hình nghiệp vụ hiện vẫn dùng dữ liệu demo trong localStorage, chưa kết
nối API ASP.NET Core/SQL Server và chưa đồng bộ giữa hai máy. Auth cung cấp
contract phiên dùng chung; mỗi module cần nối endpoint nghiệp vụ và quyền tương
ứng. Vite tiếp tục gắn middleware OP.GG từ `../Backend/integrations/opgg/`.
