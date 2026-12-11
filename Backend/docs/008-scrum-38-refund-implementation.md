# SCRUM-38 — Sửa tích hợp hoàn tiền ZaloPay với dev

## Phạm vi

Bản sửa dựa trên cây ghép được cung cấp trong SCRUM-38-merged-review.zip, không phải nhánh 4002113 đứng riêng. Tái sử dụng DTO trong DTOs/Orders/OrderCancellationDtos.cs và các route trong OrdersController, OrderRefundManagement của dev. Xóa OrderRefundsController, IOrderRefundService (kèm DTO trùng) và OrderRefundService cũ. Giữ gateway, worker và RefundAttempts.

- Hủy đơn/món đã thanh toán tạo nghĩa vụ Pending chưa duyệt. Server lưu snapshot bất biến của ID dòng và net VND có tiền hoàn trong Payments.RefundSourceSnapshot cùng transaction hủy. Hủy toàn đơn giữ khóa OrderRefund:{orderId}:All; hủy từng nhóm dòng dùng khóa ổn định theo dòng đầu tiên trong nhóm. Các nhóm rời nhau được giữ riêng, không bỏ qua lần hủy sau chỉ vì có khoản Pending trước đó.
- Duyệt theo quyền order.view và payment.refund, version và idempotency; kiểm tra nguồn đã hủy, hạn mức gốc và nguồn đang giữ. Replay trả đúng khoản hoàn, không chọn khoản mới nhất. Không tự ghi Succeeded. Worker chỉ gửi khoản đã duyệt, khớp receipt đã áp dụng, nguồn và số tiền; một attempt/mã hoàn lưu trước HTTP. Timeout hoặc NotFound giữ Pending và query cùng mã. Query cuối mới cập nhật Payment/attempt/chứng từ trong một transaction, không ghi ledger ví; event sau commit.
- Khoản thay thế dùng route dev, sao chép nguồn và amount, kiểm tra tiền nhiệm Failed và không còn attempt chưa chốt, dùng mã mới chỉ sau duyệt. Bản sửa giữ giới hạn một thay thế trực tiếp của dev. Không tự chuyển Failed thành Pending/Succeeded.
- Migration cộng thêm 20261211190000_AddRefundSourceSnapshot (nullable), không chỉnh migration cũ, không xóa dữ liệu. Snapshot/designer cập nhật thủ công từ model hiện có, phải kiểm bằng EF và SQL fixture trước merge. Script SQL tổng hợp hiện tại đã thiếu một số migration nền; dùng EF MigrateAsync trên DB thử thay vì tự chạy script cũ.
- Dữ liệu lịch sử không có snapshot: dòng có OrderDetailId xác định rõ nguồn; full late/All chỉ được worker chấp nhận nếu toàn bộ đơn đã đóng, mọi dòng Cancelled, đúng toàn khoản thu và không trùng nguồn. Khoản aggregate từng phần cũ không có snapshot phải đối soát thủ công (không đoán source theo tổng tiền hoặc các dòng hiện tại). GET của aggregate cũ không tự bịa sourceItems. Khoản thay thế aggregate cũ thiếu snapshot bị chặn. Không backfill đại trà.
- Cấu hình Sandbox, chứng cứ giao dịch thực tế và LAN không được tạo giả; NU1903 là vấn đề thư viện nền, cần báo owner.

## Hồi quy trên cây tích hợp

Chỉ chạy các suite SQL khi được phép tạo/áp migration/xóa DB thử độc lập. AuthCheckDatabase luôn tạo DB CyberManagement_AuthChecks_<guid> riêng, dọn đúng DB đó sau test. Không chạy trên DB production. Chạy từ root:

```powershell
dotnet build Backend/CyberManagement.slnx
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --zalopay-gateway-checks
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True'
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --order-zalopay-only
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --order-cancellations-only
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --settlement-only
npm.cmd --prefix frontend ci --include=dev
npm.cmd --prefix frontend run test:zalopay-payments
```

OrderZaloPayChecks mới đi qua HTTP cancellation/list/detail/approve (không chỉnh DB để giả hủy), hai worker cùng gửi, query bằng mã đã lưu, replay approve, đối chiếu hóa đơn tiền net bằng 0 sau hoàn đủ và không ghi ví, trả tồn đúng một lần. Có thêm hai lần hủy riêng khi khoản đầu Pending; kiểm nguồn, hạn mức, replay đúng ID và hai khoản hoàn riêng. Gateway trong các suite này là fixture, không phải giao dịch thật.

## Sandbox và bằng chứng nghiệm thu

Dùng môi trường chính thức của nhóm; xem 009-zalopay-reconciliation-handoff.md và 005-zalopay-sandbox-contract.md. Không cần chạy lại S1 probe-only để thay cho callback thực. Script start-zalopay-integration.ps1 và listener callback-only 5100 đã có; cần merchant/URL HTTPS thật do nhóm thống nhất và app Sandbox có số dư. Không mở toàn bộ API ra Internet. Dùng retained DB của harness, chỉ migrate sau duyệt và giữ nguyên bằng chứng cũ. Không đưa Key1/Key2/token/QR/URL checkout vào Git hay log chia sẻ.

Dùng script read-zalopay-sandbox-evidence.ps1 đã mở rộng để đọc trước/sau các thao tác khi trạng thái ổn định (chỉ SELECT trên DB demo thuộc checkout; cần migration mới). Script xuất ID nội bộ, ledger, số tiền Payment và invoice đã liên kết, snapshot nguồn, trạng thái attempt, LastApi và mã kết quả; không xuất mã gateway đầy đủ hay secret. Số liệu invoice của script là tổng SQL thô, cần đối chiếu API InvoiceDto và chứng từ của đơn. Không xem snapshot trước/sau là bằng chứng gateway nếu chưa có receipt hoặc QueryRefund thực tế.

1. TopUp: snapshot trước, thực hiện nạp 20.000 VND bằng app Sandbox, xác minh thành công, snapshot sau và replay/query/restart; delta ví 20.000, đúng một ledger và intent.AppliedAtUtc; lần lặp delta 0.
2. Order: tạo đơn 30.000 VND, phát hành invoice, snapshot trước, thanh toán Sandbox thành công, snapshot sau; đúng một Payment Succeeded, amount bằng receipt, ví không đổi; restart/query/replay không thêm tiền hay Payment.
3. Refund: hủy đơn đã Paid còn Pending, snapshot nghĩa vụ chưa duyệt, GET refundId/orderVersion rồi POST approve với Idempotency-Key riêng; snapshot sau gửi nhưng trước xác nhận nếu quan sát được. Chỉ khi QueryRefund xác nhận mới chụp snapshot Succeeded (đúng amount/attempt, Payment gốc, invoice net, tồn trả một lần và ví không đổi). Nếu provider từ chối hoặc chưa rõ, ghi đúng trạng thái và blocker. Ca hủy một phần/thu muộn giữ bằng chứng riêng.
4. LAN: phối hợp owner đo hai máy trên cùng LAN theo 004-realtime-lan-checks.md; ghi event, nhóm nhận và độ trễ thực, không dùng fixture thay số đo.

## Trạng thái kiểm chứng bản sửa này

Chỉ kiểm tra tĩnh và áp patch trên bản sao của ZIP. Môi trường sửa không có .NET SDK, SQL Server hay tài khoản Sandbox; build, test, migration, script evidence, live Sandbox và LAN **chưa chạy**. Không suy từ 257 test của nhánh 4002113 sang cây ghép mới. Không tự duyệt Done/merge/push. Trưởng nhóm xác nhận cuối.

Follow-up downgrade regression: the new AddRefundSourceSnapshot migration refuses to drop non-null source snapshots (SQL error 51026). Settlement checks explicitly exercise the historical receipt migration SQL guard (51023) and a real downgrade to the predecessor of AddRefundSourceSnapshot, checking that history, source snapshots and applied receipts remain unchanged. Both checks require the isolated SQL fixture; no production downgrade is intended.
