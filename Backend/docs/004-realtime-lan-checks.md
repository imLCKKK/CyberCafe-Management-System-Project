# SCRUM-8 — Kịch bản nghiệm thu hai máy LAN

**Ghi nhận ngày 14/11/2026 theo xác nhận Trưởng nhóm trong phiên review Sprint 1.** Trưởng nhóm cho biết đã thử hai máy LAN và chạy ổn. Hướng dẫn và bằng chứng local bên dưới được giữ theo thời điểm kiểm tra, các số đo local chỉ mô tả hai browser context trên một máy.

Mốc 08/11/2026 ghi nhận người dùng chưa có máy B, local integration đã chạy với hai browser context tách biệt để mỗi tài khoản có localStorage riêng.

## 1. Tái hiện kiểm thử tự động trên một máy

Từ root, sau khi dependency theo lockfile đã cài, SQL Server và Chrome/Edge sẵn sàng:

```powershell
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=15'
node frontend/tests/run-realtime-live.mjs
Remove-Item Env:AUTH_CHECKS_SQL_CONNECTION
```

Nếu Node chưa có trong PATH, dùng đường dẫn Node đã cài. `DOTNET_EXE` và `CHROME_PATH` hỗ trợ vị trí executable khác mặc định. Không cần thêm package. Runner tự build test project, bind loopback, tạo DB ngẫu nhiên, chạy 10 lượt UI cùng kiểm tra quyền/restart/missed event rồi gửi `stop` để dọn DB, kể cả khi browser suite fail. Thành công phải có dòng `Removed isolated auth-check database: CyberManagement_AuthChecks_...` và exit code 0. Không dùng kill cưỡng bức; nếu tiến trình bị ngắt bất thường, ghi lại tên DB fixture để owner DB xử lý đúng DB đó.

Artifact nằm trong `.tools/frontend-retest/<UTC>/`, gồm `realtime-live.json` (số đo thô, `lanAccepted: false`), ảnh và summary. Thư mục này là output local, không tự có trên máy reviewer.

## 2. Chuẩn bị máy A và B

- A chạy SQL/API/Vite; B cùng LAN mở browser. Cả hai dùng cùng origin `http://<IP-LAN-A>:5173` và một API process. Xác nhận IP bằng `ipconfig`; ghi IP/OS/browser/commit/thời điểm chạy vào biên bản. Không điền IP giả vào kết quả.
- Dùng **test host** dưới đây để có DB riêng và tài khoản thử, không seed lên DB nghiệp vụ. API chỉ nghe loopback, Vite chuyển tiếp API/Hub cho B; không cần mở cổng SQL hay API cho B.
- Máy A cần cho máy B truy cập cổng Vite 5173 trên mạng LAN tin cậy. Nếu firewall chặn thì owner cấu hình quyền truy cập phù hợp; hướng dẫn này không tự thay firewall hoặc triển khai production. Không mở debugger/CDP ra LAN.

Terminal 1 trên A, từ root:

```powershell
.\scripts\dotnet-local.cmd build Backend\tests\CyberManagement.API.Checks --no-restore
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=15'
$env:REALTIME_CHECKS_URL = 'http://127.0.0.1:5089'
.\scripts\dotnet-local.cmd run --project Backend\tests\CyberManagement.API.Checks --no-build --no-restore --no-launch-profile -- --realtime-host
```

Đợi dòng JSON `"type":"ready"`. Terminal này giữ stdin mở, nhận `restart` hoặc `stop`; Ctrl+C cũng dừng/dọn DB. Không dùng tài khoản/khóa test cố định này ngoài fixture và LAN thử.

Terminal 2 trên A:

```powershell
$env:API_PROXY_TARGET = 'http://127.0.0.1:5089'
npm.cmd --prefix frontend run dev -- --host 0.0.0.0 --port 5173 --strictPort
```

Mở `http://<IP-LAN-A>:5173/admin/auth` trên cả hai máy và đăng nhập bằng form UI: A dùng `admin` / `Admin-check-password-2026!`; B dùng `waiter01` / `Waiter-check-password-2026!`. Chọn trang **Máy** sau khi đăng nhập. Auth, request máy và Hub cùng dùng phiên `cybermanagement.auth.v1`; không gán token qua helper hoặc sessionStorage để bỏ qua bước tích hợp.

Không in/copy token vào log hoặc biên bản. Hai máy phải thấy `LAN-PC-01` và nhãn đã kết nối trực tiếp; B chỉ xem, không có nút đổi trạng thái. Ghi `globalThis.__lanMarker = 'no-f5'` vào Console B để kiểm tra trang không reload.

## 3. Đo 10 lượt bằng cùng đồng hồ

Dùng **một video/camera có cả màn hình A và B**, biết FPS, thấy rõ thời điểm click ở A và trạng thái mới ở B. Từ số frame tính `độ trễ = (frame B đổi - frame A click) / FPS`. Đây là phép đo từ click đến hiển thị, bao gồm request/commit/event/refetch/render, chặt hơn chỉ đo sau commit. Nếu không quay được hai màn hình trong cùng video, cần công cụ đo có cùng đồng hồ trước khi ghi số; không trừ `Date.now()` của hai máy chưa chứng minh đồng bộ.

Trên B giữ dialog `LAN-PC-01` mở. A luân phiên **Chuyển bảo trì / Đưa máy vào sử dụng** 10 lần, đợi B xong mỗi lượt, không F5 và không bấm Tải lại trên B. Ghi từng lượt với frame bắt đầu/kết thúc/FPS/độ trễ, trạng thái đích và pass/fail. Có thể dùng bảng:

| Lượt | Đích | Frame A | Frame B | FPS | Giây | ≤ 2 giây | Không F5 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1–10 (mỗi lượt một dòng khi chạy) | | | | | | | |

Chỉ đạt khi cả 10 lượt tối đa 2 giây và dialog/list B đúng SQL. Giữ số liệu thất bại nếu có, không chỉ báo trung bình hoặc bỏ lượt chậm. Đối chiếu Network: A PATCH 200, B tự GET `/api/admin/computers`; không xuất HAR chứa Authorization/query token.

## 4. Reconnect, restart và quyền

1. B bật DevTools Network Offline. Tại terminal test host A gõ `restart`; chờ `"type":"restarted"`. Kiểm tra trạng thái máy vẫn còn sau restart. A đổi trạng thái khi B còn offline. B Online lại, phải tự chuyển từ mất/kết nối lại sang đã kết nối, đọc API và thấy trạng thái bị bỏ lỡ; A đổi tiếp thì B vẫn cập nhật. Không dùng F5. Kiểm tra `globalThis.__lanMarker` còn `no-f5`. Ghi thời gian phục hồi riêng, không trộn với độ trễ 10 lượt khi mạng ổn định.
2. B dùng token Waiter hiện tại thử PATCH trạng thái (body có `expectedStatus` đúng) bằng `fetch`; phải 403 và SQL không đổi. Xác minh A có quyền sửa, B chỉ quyền xem. Anonymous POST `/hubs/realtime/negotiate?negotiateVersion=1` phải 401.
3. Mở tab riêng trên B cho customer test (`/api/auth/customer/login`, phone `0900000010`, password `Customer-check-password-2026!`). Không dùng token staff cho tab này. Đăng ký SDK thật trước khi connect qua helper:

```javascript
const r = await fetch('/api/auth/customer/login', {
  method:'POST', headers:{'Content-Type':'application/json'},
  body:JSON.stringify({phone:'0900000010',password:'Customer-check-password-2026!'})
});
if (!r.ok) throw Error(`Customer login HTTP ${r.status}`);
const {accessToken} = await r.json();
globalThis.__received = [];
globalThis.__customerReady = false;
globalThis.__customerClient = (await import('/src/shared/realtime/sharedRealtime.js')).createSignalRClient(accessToken);
__customerClient.subscribe({events:['ComputerChanged','CheckBarrier'],
  onReady:()=>{globalThis.__customerReady=true},
  onEvent:(name,message)=>__received.push({name,eventId:message.eventId})});
```

Đợi `__customerReady === true`, A đổi máy vài lượt. Trên A dùng token admin trong session helper POST `/api/admin/__checks/customer-barrier`; kiểm tra HTTP 200, chỉ ghi `eventId` trả về. B phải nhận `CheckBarrier` có đúng `eventId` nhưng không có `ComputerChanged` trước marker (`__received`). Marker theo cùng kết nối xác nhận không nhận event trước đó, không suy đoán bằng sleep. Customer GET danh sách máy phải 403. Kết thúc gọi `__customerClient.dispose()`.

Console A để gửi marker qua đúng Vite proxy:

```javascript
const {apiRequest} = await import('/src/shared/auth/api.js');
const marker = await apiRequest('/admin/__checks/customer-barrier', {method:'POST'});
console.log(marker.eventId); // Chỉ event ID, không in token.
```

Các endpoint `/api/admin/__checks/*` chỉ nằm trong test project và yêu cầu Admin; không có trong production API. Kiểm tra tách account cùng ID, client không tự join nhóm và JWT hết hạn đã có trong bộ backend checks; kết quả LAN bổ sung bằng chứng môi trường thật.

4. Đăng xuất trên B và xác nhận socket Hub cũ đóng trong Network. Đăng nhập tài khoản khác bằng UI, mở trang Máy và xác nhận kết nối mới cùng đúng quyền của tài khoản mới. Không có event từ kết nối cũ. Lỗi 401/403 trong reconnect được kiểm tra riêng bằng SDK thật trong `frontend/tests/realtime-sdk.test.mjs`; retry phải dừng, chỉ phiên mới mới mở kết nối mới.

## 5. Kết thúc và bàn giao

Gõ `stop` tại terminal host A; xác nhận log dọn đúng DB ngẫu nhiên. Dừng Vite, xóa biến môi trường test và đóng các tab/tài khoản thử. Bàn giao commit/nhánh, hai IP, thời điểm, browser, video/FPS, 10 dòng số đo, min/max, kết quả reconnect/restart/quyền và lỗi quan sát. Che token/connection string nếu ảnh có Console/Network.

Trạng thái được ghi nhận ngày 14/11/2026 gồm local integration đạt và Trưởng nhóm xác nhận đã thử hai máy LAN chạy ổn trong phiên review Sprint 1. Bộ số đo thô, IP và thời điểm thực hiện LAN được ghi theo bằng chứng của lần thử thực tế khi bàn giao, các artifact local giữ rõ phạm vi một máy.

## 6. Ma trận kiểm tra Scrum 39

Dùng lại test host, Vite và một origin như mục 2. Địa chỉ người dùng mở trên cả hai máy là
`http://<IPv4-LAN-A>:5173`, chẳng hạn `http://192.168.1.20:5173` nếu đó là IP tìm thấy bằng
`ipconfig` trên A. API nghe `127.0.0.1:5089` trên A. Vite chuyển tiếp `/api` và
`/hubs/realtime`, gồm WebSocket Upgrade. Trình duyệt dùng request cùng origin nên cấu hình
CORS mặc định đủ cho cách chạy này. Để trống `VITE_API_BASE_URL` và `VITE_REALTIME_URL`
nếu trước đó đã trỏ frontend sang API khác. `VITE_API_PROXY_TARGET` có ưu tiên cao hơn
`API_PROXY_TARGET`; cả hai phải trỏ cùng API nếu cùng được đặt.

Giữ một phiên Admin trên A. Trên B, dùng các hồ sơ trình duyệt riêng cho Admin hoặc Waiter
và hai khách thử `0900000010`, `0900000011` ở `/client/auth` (mật khẩu fixture theo mục 4).
Mở tab đo và tab đối chiếu quyền trước khi thao tác. Hai tab dùng chung hồ sơ trình duyệt sẽ
dùng chung phiên đăng nhập, vì vậy cần tách hồ sơ khi thử các tài khoản đồng thời.
Chạy lượt nạp ví trước khi mở phiên. Nhập tồn cho `LAN check food` trước khi đặt món.
Tạo voucher thử còn hạn và tạo giải với `LAN check game`, giờ mở đăng ký đã đến và
giờ đóng đăng ký còn ở tương lai. Test host đã tạo sẵn máy và 10 giải cho lượt chốt đội.

| Luồng | Thao tác cho mỗi lượt | Màn hình/API quan sát ở B | Đối chiếu quyền |
| --- | --- | --- | --- |
| Máy | Luân phiên đặt bảo trì và đưa vào sử dụng | Máy và chi tiết máy tự cập nhật | Waiter xem được, khách không nhận `ComputerChanged` |
| Phiên | Mở/đóng 5 cặp trên một máy và một ví có đủ tiền | Home đọc lại `/api/client/home`, dashboard đọc danh sách phiên đang mở | Khách khác không nhận `SessionChanged` hoặc hóa đơn |
| Ví | Tạo và duyệt 10 yêu cầu nạp tại quầy bằng DB thử | Trang Ví/Home của đúng khách đọc số dư và lịch sử mới | Khách khác và Waiter không nhận `WalletChanged` của ví đó |
| Tồn kho | Nhập mỗi lượt 1 đơn vị của sản phẩm thử qua `POST /api/admin/inventory/movements`, dùng UUID mới cho từng lượt | Dashboard/Quản lý kho đọc lại tồn; Home đọc menu khi nhận `MenuChanged` | Khách nhận tín hiệu chung về menu, event kho dành cho quyền `stockreceipt.view` |
| Giải | Mở/đóng đăng ký luân phiên cho giải có hạn đăng ký còn hiệu lực | Trang Giải/Home đọc lại giải đã công bố | Waiter không có `tournament.view`; khách không nhận event tạo/sửa bản nháp |
| Voucher | Bật/tắt luân phiên voucher thử qua `PUT /api/admin/vouchers/{id}/status`, dùng phiên bản hiện tại | Trang Voucher nhận `PromotionChanged` và tải lại dữ liệu | Khách và Waiter không nhận event nội bộ |
| Đơn | Tạo/hủy luân phiên đơn tiền mặt chưa thu trong phiên thử | Home/dashboard cập nhật đơn và menu/kho cập nhật tồn | Đơn theo chủ tài khoản hoặc quyền xem đơn |
| Đội | Dùng lần lượt `LAN teams 01` đến `LAN teams 10`, chọn đề xuất cân bằng và chốt đúng một lần cho mỗi giải | Admin giữ chi tiết giải và thấy hai đội đã lưu. Trang Giải của khách thấy trạng thái đã chia đội | Waiter nhận 403 ở thao tác chốt và không nhận `TournamentChanged` |

Đo 10 lượt riêng cho mỗi dòng theo mục 3 và ghi rõ phương pháp đo.
Runner local mục 1 đo máy từ click đến DOM và đo phiên/ví/đơn/tồn/giải/đội/voucher từ lúc gửi mutation
đến khi SDK nhận event và GET trả dữ liệu mới. Runner lưu `rounds` và `apiRefetchMs`
trong `realtime-live.json`. Với bộ test phiên, đặt lại `AUTH_CHECKS_SQL_CONNECTION` như mục 1.

```powershell
npm.cmd --prefix frontend run test:frontend -- sessions-billing realtime computers-api
dotnet run --project Backend/tests/CyberManagement.API.Checks --no-restore -- --sessions-only
```

Mẫu ghi kết quả cho một lượt đo. Dùng cùng video hoặc cùng đồng hồ cho cả hai mốc.

| Luồng | Lượt | Thao tác ở A | Kết quả ở B | Frame A | Frame B | FPS | Giây | Đạt ≤ 2 s | B tự cập nhật | Bằng chứng |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| | | | | | | | | | | |

Ghi thêm mã nhánh/commit, hai IPv4, trình duyệt, thời điểm, kết quả kiểm tra quyền, thời gian
reconnect và người chạy lại hướng dẫn. Nếu một lượt lỗi, giữ lượt đó và gắn kết quả đo lại
với thay đổi đã sửa. Trạng thái nghiệm thu LAN của SCRUM-39 chỉ cập nhật sau khi có đủ bằng chứng này.

Thử ngắt mạng B khi phiên đang mở, restart API A, kiểm tra phiên/máy vẫn còn trong SQL.
Đóng phiên khi B còn offline, đưa B online và xác nhận Home tự đọc lại số dư/phiên/hóa đơn.
Gửi lại cùng khóa đóng phiên và đối chiếu tổng `SessionCharge`, biến động ví, khoản thu và
dòng hóa đơn. Ca tự hết tiền dùng ví thử có số dư nhỏ, kiểm tra actor System và một hóa đơn
cho phần phí chưa phát hành. Bộ `--sessions-only` chạy ca này trên SQL cô lập.

Nếu B không mở được trang, dùng `Test-NetConnection <IPv4-LAN-A> -Port 5173` trên B và
xác nhận hai máy cùng LAN, mạng khách không cô lập thiết bị và Vite bind `0.0.0.0`. Nếu
trang mở nhưng API trả 502 hoặc proxy báo `ECONNREFUSED`, kiểm tra dòng `ready` của
test host và cổng đích của Vite. Nếu API hoạt động nhưng Hub rớt, xem request negotiate,
WebSocket Upgrade hoặc transport dự phòng trong Network. `401` cần đăng nhập lại,
`403` cần đối chiếu quyền theo bảng. Nếu trình duyệt báo CORS, kiểm tra request đang
trỏ sang origin nào và đưa API/Hub về cùng origin Vite. Che token trước khi bàn giao log.

## 7. Kết quả chạy SCRUM-39 trên một máy ngày 07/12/2026

Lần chạy lúc 20:54 (UTC+07) trên nhánh `SCRUM-39-Finalize-Sessions-Dashboard-Realtime`
gồm hai hồ sơ trình duyệt loopback, Vite, Kestrel và SQL Server cô lập.

| Luồng | 10 lượt theo thứ tự (ms) | Tối đa (ms) |
| --- | --- | ---: |
| Máy | 105, 48, 49, 59, 46, 64, 47, 47, 50, 61 | 105 |
| Phiên | 581, 143, 36, 31, 68, 68, 77, 77, 18, 81 | 581 |
| Ví | 252, 156, 75, 105, 42, 78, 86, 80, 79, 61 | 252 |
| Đơn | 662, 235, 72, 90, 111, 121, 109, 144, 107, 117 | 662 |
| Tồn kho | 210, 42, 23, 23, 18, 19, 18, 25, 19, 23 | 210 |
| Giải | 162, 15, 23, 12, 12, 72, 70, 14, 76, 79 | 162 |
| Đội | 304, 128, 111, 47, 98, 99, 44, 41, 32, 50 | 304 |
| Voucher | 59, 11, 11, 9, 10, 65, 8, 11, 56, 58 | 65 |

Phiên đang mở và trạng thái máy giữ nguyên qua restart. Gửi lại yêu cầu đóng trả cùng kết quả
và chỉ có một hóa đơn. Trình duyệt quan sát reconnect và tự đọc thay đổi đã bỏ lỡ. Phép thử
đối chiếu quyền của Admin, Waiter, chủ ví và khách khác. Hai lần chạy trước đã thu được mẫu
nhưng thất bại ở phép đếm transport khi đổi tài khoản; lần chạy đạt xác nhận vòng đời kết nối
trực tiếp bằng Hub filter của test host.

73 kiểm tra phiên SQL/API đạt. Bộ trình duyệt Home, máy và realtime với fixture HTTP/SDK
đạt, gồm lỗi API, thử lại và viewport 320/390 px. File số đo gốc nằm tại
`.tools/frontend-retest/2026-12-07T13-54-45-674Z/realtime-live.json` trên máy chạy.
Nghiệm thu trên hai máy vật lý và xác nhận người thứ hai chạy lại hướng dẫn đang chờ máy B.
