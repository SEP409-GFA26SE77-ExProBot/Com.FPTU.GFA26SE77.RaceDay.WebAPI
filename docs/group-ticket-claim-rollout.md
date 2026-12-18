# Chạy thử nhận vé nhóm trên web

Hai migration cần được kiểm tra trong môi trường thử nghiệm: `AddGroupTicketClaims` (Event) và `ProtectTicketClaimAccounts` (IAM). Mọi đăng ký nhóm mới trên tất cả giải áp dụng luồng nhận vé qua email. Cập nhật WebAPI, UserWeb và AdminWeb cùng đợt; các máy quầy dùng AdminWeb cho vé mới.

- `Event__TicketClaim__WebOrigin`: origin HTTPS của UserWeb (HTTP loopback được dùng trong Development). Các máy API và worker phải dùng chung.
- `Event__TicketClaim__SigningKey`: bí mật riêng cho lời mời, tối thiểu 32 ký tự. Giữ ổn định giữa các máy. Đổi khóa làm mất hiệu lực link cũ và cần gửi lại.
- Dùng SMTP thử nghiệm để nghiệm thu. Link mở `/claim-ticket` trên UserWeb.

Tại quầy, với vé nhận qua email, AdminWeb tra vé khi có mạng, xác nhận có mặt sau khi đối chiếu VĐV, và phát kit bằng thao tác riêng. App mobile cũ chưa có nút cho quy trình mới. Offline cũ không có quyền ghi nhận có mặt trên vé đã chuyển.

## Vé nhóm cũ

Chỉ thao tác sau khi BTC xác nhận dữ liệu và mốc đổi QR của cự ly. Gọi GET `/api/v1/event/organizer/{eventId}/distances/{distanceId}/ticket-claim-cutover` để xem ứng viên, xung đột và lịch sử check-in/kit. Dùng POST cùng route để áp dụng khi toàn bộ hồ sơ đủ điều kiện. Nếu BTC đã xác minh email sai của vé đặt hộ, body POST có thể chứa danh sách `{ registrationId, email, reason }` để sửa cùng transaction chuyển đổi. Không chuyển cự ly đã xuất phát, đã có dữ liệu chạy, hay có email trùng. Giữ thông tin nhận kit cũ và yêu cầu đối chiếu lại việc có mặt. Lời mời của những suất đã trả tiền được xếp hàng sau khi transaction chuyển đổi thành công.

Thử trước trên bản sao dữ liệu đã ẩn danh. Chưa chạy migration, chuyển đổi dữ liệu hoặc gửi email thật trong quá trình triển khai code.

Không cần danh sách ID giải. Vé đã tạo theo cơ chế cũ được chuyển bằng quy trình đối soát ở trên; các giải/cự ly đã thi giữ lịch sử.
