# Client Home — SCRUM-24 và SCRUM-39

Trang `/client/home` dùng theme NEXORA CYBER. Máy, loại/cấu hình, phiên đang mở, snapshot giá, phí đã thu và số dư đọc từ `GET /api/client/home`, giới hạn theo khách đăng nhập. Không lấy máy/phiên/tiền giờ từ `useClientDemo` hoặc localStorage.

Lịch sử hoạt động đọc từng nguồn riêng qua API ví chính chủ, hóa đơn và
`GET /api/client/orders`. Mỗi nguồn có trạng thái tải, lỗi và thử lại riêng.
Khi có event liên quan hoặc reconnect, `useRealtimeQuery` đọc lại API và gộp các
event đến trong một request thành một lượt đọc tiếp theo. Đổi tài khoản sẽ hủy
request và bỏ kết quả thuộc tài khoản cũ. Phiên và menu có lượt đọc dự phòng mỗi 30 giây.

Đồng hồ chỉ hiển thị thời gian; browser không tính khoản ghi sổ. `totalCost` là tổng đã thu phía server. Thời gian còn lại là ước tính theo số dư và snapshot giá, chưa tính các khoản chi tương lai. Không cộng lại SessionCharges vào TotalCost.

Thực đơn và giải đấu tiếp tục dùng API của module tương ứng. Bấm dấu `+` chuyển sang `/client/ordering` với navigation state `{ openCart: true, initialCartItems: [{ ProductId, Quantity: 1 }] }`; thao tác này chưa ghi đơn hoặc trừ ví.

Tên hiển thị lấy từ tài khoản đã xác thực. Chi tiết đơn hiển thị snapshot món
và tổng đơn do SQL trả về. `useHomeData.js` và `homeModel.js` phục vụ các caller demo cũ.
Home hiển thị thông tin máy trong thẻ phiên, còn thanh đầu trang dùng điều hướng và thời gian.

Dashboard quản trị đọc máy, phiên, kho và giải theo quyền từng module.
`GET /api/admin/orders` nạp 8 đơn mới nhất. Dashboard chỉ hiển thị số tiền cho
người có `report.view`. `GET /api/client/orders` nạp 20 đơn của khách hiện tại.
`GET /api/admin/reports` tổng hợp 7 ngày theo UTC+07
từ sổ ví dịch vụ và khoản Cash/ZaloPay đã xác nhận, có trừ hoàn tiền. Quyền đọc là `report.view`.

Từ repository root:

```powershell
npm.cmd --prefix frontend run build
npm.cmd --prefix frontend run test:frontend:render
node --test frontend/tests/session-api.test.mjs
node frontend/tests/run.mjs sessions-billing
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --sessions-only
```

Browser suite dùng HTTP/SDK fixtures cho CRUD, bảo trì, mở/đóng phiên, loading/lỗi/empty,
event/reconnect và bố cục 320 px. SQL suite yêu cầu `AUTH_CHECKS_SQL_CONNECTION` và
dùng database thử riêng. Kịch bản LAN và cách đọc số liệu ở [hướng dẫn LAN](../../../../Backend/docs/004-realtime-lan-checks.md).
