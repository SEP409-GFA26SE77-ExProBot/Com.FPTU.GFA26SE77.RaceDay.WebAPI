# RaceDay · Bàn giao triển khai nhận vé nhóm theo email

**Đầu bài cho model tiếp theo.** Dùng tài liệu này làm đặc tả khi chủ dự án xác nhận triển khai. Đọc hướng dẫn của từng repo và kiểm tra lại code trên nhánh đang làm. Phạm vi gồm WebAPI, UserWeb, RunnerMobile, StaffMobile và AdminWeb. Việc bàn giao chưa bao gồm chạy migration, chuyển vé thật, gửi email thật hay deploy.

## Luồng người dùng đã chốt

1. Đại diện đăng nhập, nhập từng VĐV và email riêng, rà lại bảng **họ tên – email – cự ly**, rồi thanh toán một lần. Giữ quy tắc nhóm 2–10 người, kiểm tra suất và CCCD/hộ chiếu hiện có. Mỗi VĐV chỉ có một suất còn hiệu lực trong giải; kiểm tra cả đăng ký cá nhân và nhóm khác.
2. Sau khi backend xác nhận **từng suất đã thanh toán và giữ được chỗ**, gửi link nhận vé tới email của VĐV đó. Nếu nhóm bị hoàn một phần, chỉ gửi cho các suất hợp lệ. Vé có thể được nhận khi hồ sơ còn chờ BTC duyệt.
3. VĐV mở link trên UserWeb. Nếu chưa có tài khoản, cho tạo ngay trong luồng nhận vé: email đã điền sẵn theo lời mời, VĐV tự chọn username và mật khẩu, xác minh OTP rồi đăng nhập. Lấy họ tên từ hồ sơ lời mời ở server. Không tạo tài khoản khi đại diện nhập email, không gửi mật khẩu qua email, không thêm OAuth.
4. Nếu đã có tài khoản, đăng nhập bằng username và mật khẩu hiện tại, hoặc dùng phiên hợp lệ đang mở. Chỉ liên kết khi tài khoản active, email IAM đã xác thực khớp email lời mời và link còn hiệu lực. Tài khoản đã verified không phải nhập OTP mới cho mỗi vé. Sai tài khoản thì cho đổi tài khoản và giữ lời mời chưa dùng.
5. VĐV thấy vé trong tài khoản của mình. Chỉ hiển thị QR khi vé đã nhận, hồ sơ đã duyệt, có BIB và vé còn hiệu lực. Đại diện thấy từng thành viên đã nhận vé và có mặt hay chưa. Nếu đại diện cũng chạy, suất chính chủ dùng email IAM đã xác thực và được liên kết sau thanh toán; nếu chỉ mua hộ thì không có vé cá nhân.
6. Tại quầy, BTC đối chiếu **người thực tế có mặt** rồi xác nhận đúng một vé. VĐV chưa nhận vé thì hỗ trợ gửi lại link và nhận trước. Cho phép nhận kit hộ qua thao tác riêng. Theo dõi độc lập thanh toán, đăng ký/duyệt, nhận vé, có mặt, nhận kit, xuất phát và kết quả.

## Khi nhập sai email

| Tình huống | Hành vi cần triển khai |
|---|---|
| Trước thanh toán | Cho đại diện sửa và kiểm tra trùng lại trước khi trả tiền. Nếu đã tạo đơn giữ chỗ, phải kiểm tra trạng thái ở server trước khi sửa; nếu thanh toán đã hoàn tất thì xử lý như dòng dưới. |
| Đã thanh toán, chưa nhận | Đại diện yêu cầu hỗ trợ. Chỉ BTC đúng giải được đối chiếu hồ sơ, nhập lý do và sửa email. Cùng một transaction: kiểm tra lại vé chưa nhận, kiểm tra email mới, thu hồi link cũ và xếp hàng gửi link mới. Giữ nguyên suất, BIB nếu có và người thanh toán. |
| Địa chỉ đúng nhưng link hết hạn hoặc thất lạc | Đại diện/BTC có quyền gửi lại về địa chỉ đang lưu. Gửi lại tạo phiên bản link mới và vô hiệu bản cũ. Link hết hạn không làm mất suất. |
| Nhập nhầm địa chỉ có thật và người khác đã nhận | OTP chứng minh quyền truy cập hộp thư. Khi có tranh chấp, BTC tạm khóa QR và các đường check-in qua BIB/CCCD của vé đó, đối chiếu giấy tờ và lịch sử nhận/check-in. Chỉ cấp lại sau quyết định BTC có lưu vết; thu hồi quyền truy cập của người nhận sai và vô hiệu QR/link cũ trước khi phát lời mời mới. Không tự xóa lịch sử nếu vé đã qua quầy. Đây là xử lý sai sót, không phải chức năng chuyển nhượng. |

## Thứ tự triển khai

| Bước | Việc cần làm và điểm bắt đầu trong source | Điều kiện hoàn tất |
|---|---|---|
| 1. Phân loại quyền | Đọc `RegistrationGroupCommands.cs`, `EventRegistration.cs`, `EventDbContext.cs`, `EventRepositories.cs`. Rà nơi dùng `reg.UserId`, `!IsProxy`, `QrPayload` trong Event, Payment, Finance, Photo, RaceMonitoring, chứng nhận, khiếu nại, giải thưởng và thông báo. | Có danh sách nơi cần quyền **người mua**, **người chạy** hoặc **staff đúng giải**. Đặc biệt kiểm tra cả API trả danh sách lẫn chi tiết. |
| 2. Dữ liệu và quy tắc trùng | Giữ `event.registration_groups.OwnerUserId` và `event.event_registrations.UserId` cho người đại diện/người mua. Mỗi registration đã là một thành viên và một suất. Bổ sung người nhận nullable, email nhận chuẩn hóa, thời điểm nhận, phiên bản chính sách/QR, dữ liệu lời mời và mốc có mặt trực tiếp. `IsProxy` tiếp tục mô tả nguồn gốc đăng ký. | Ràng buộc DB bảo vệ một email/một tài khoản cho một suất hiệu lực trong giải, kể cả hai request đồng thời. Chuẩn hóa email như IAM: trim + lowercase. Xử lý hết hạn giữ chỗ, hủy, khôi phục thanh toán muộn và dữ liệu cũ trước khi bật unique index. |
| 3. Phát lời mời sau thanh toán | Nối vào nhánh từng người trong `PaymentCompletedEventHandler.cs`. Lưu yêu cầu gửi cùng transaction Event và dùng worker gửi qua `IEmailSender`; bus mặc định không bảo đảm outbox của Event. Kiểm tra cả `RegistrationAutoApproval.cs`, duyệt tay trong `RegistrationCommands.cs` và `RegistrationEmailTemplates.cs` để email cũ không phát QR cho vé mới. | Retry webhook/worker không sinh thêm quyền nhận; lỗi SMTP có thể gửi lại. Không gửi link cho suất phải hoàn hoặc chỉ dựa vào trang thanh toán thành công. |
| 4. Nhận vé và IAM | Thêm API tạo ngữ cảnh lời mời, nhận vé, gửi lại, sửa email trước claim. Giữ luồng IAM register/verify-email/resend-otp/login; bổ sung đăng ký ba trường trong ngữ cảnh lời mời. Đọc `RegisterUserCommand.cs`: hiện đăng ký lại email pending có thể thay thông tin tài khoản. Trong luồng mời phải điều hướng xác minh/khôi phục thay vì tự thay thông tin của tài khoản pending. | Backend đọc trạng thái IAM hiện tại, không tin email client gửi. Ghi người nhận và tiêu thụ token nguyên tử. Retry cùng người trả lại cùng vé; người khác không ghi đè được. |
| 5. Vé, QR và hai giao diện runner | Tách API “vé của tôi” khỏi “nhóm tôi quản lý”, trả DTO theo quyền. Sửa UserWeb ở `register-group`, `my-registrations`, `GroupTicketCard.tsx`, `registration-qr.ts` và chuỗi register → verify-email → login. Sửa RunnerMobile ở `registration_groups_api.dart`, `group_ticket_card.dart`, `registration_detail_screen.dart`. QR v2 dùng chữ ký hiện có, ràng buộc giải, registration và phiên bản. | Đại diện chỉ thấy thông tin quản lý cần thiết; không lấy được QR, token hoặc dữ liệu nhạy cảm của người khác qua API. Vé đã nhận xuất hiện ở web và app cùng tài khoản. Không tự dựng QR dự phòng khi API chưa cấp. |
| 6. Tại quầy và thi đấu | Sửa `CheckInCommands.cs`, `PreviewCheckInQuery.cs`, `TicketQr.cs` và điều kiện kit/start trong domain. Áp dụng cùng điều kiện cho QR/BIB/CCCD. Cập nhật StaffMobile (`check_in_controller.dart`, datasource và hàng đợi offline) cùng AdminWeb (`CheckInScanner.tsx`, `CheckInGroupDialog.tsx`). Rà luồng scanner tương ứng trên UserWeb. | Quét hoặc đồng bộ hai lần không ghi có mặt hai lần. Offline hiển thị chờ đồng bộ cho đến khi server chấp nhận. Phát kit hộ không đánh dấu có mặt; kit và giờ súng không đủ để suy ra người đó đã chạy. |
| 7. Chuyển dữ liệu và phát hành | Kiểm kê theo **cự ly chưa xuất phát**, gồm cả nhóm cũ đã mua/chưa thanh toán. Đối soát email trống/trùng, QR đã gửi, kit hộ, giao dịch hoàn và lượt quét offline. Giữ lịch sử; không tự gán vé cũ theo email hoặc coi mọi `CheckedInAtUtc` cũ là bằng chứng có mặt. | Thử trên bản sao đã ẩn thông tin cá nhân. Bật theo cự ly sau khi BTC đã xử lý xung đột, thông báo người mua và nâng scanner. Vô hiệu QR v1 của vé đã chuyển. Nếu phải dừng rollout, giữ nguyên claim/check-in đã xác nhận. |

### Quy tắc cho link và API mới

- Đề xuất token ngẫu nhiên 32 byte, dùng một lần, hết hạn sau 48 giờ hoặc sớm hơn nếu đóng nhận vé. Lưu hash để kiểm tra. Nếu cần lưu bí mật để worker retry cùng link, mã hóa riêng và xóa khi hết nhu cầu. Chỉ dựng link từ origin HTTPS được cấu hình.
- GET mở từ email không được tiêu thụ vé. Giữ ngữ cảnh qua phiên ngắn hạn phía server/cookie an toàn xuyên suốt OTP và đăng nhập. Không đưa token vào tham số quay lại, analytics, log hay dịch vụ tạo QR ngoài. Với thao tác ghi dùng cookie, kiểm tra CSRF/origin.
- Đề xuất dưới `/api/v1/event`: `POST ticket-claims/context`, `POST ticket-claims/accept`, `GET registration-groups/mine`, thao tác `resend` cho đúng thành viên và `PATCH` email nhận vé cho BTC. Tái sử dụng API nhóm, checkout, preview, check-in, kit hiện có. Giới hạn tần suất gửi lại. Không cung cấp API công khai dò email có tài khoản.
- Nhận vé, gửi lại, sửa email và thu hồi phải kiểm tra phiên bản/trạng thái ngay lúc ghi. Nếu một thao tác đã thắng, thao tác còn lại đọc lại kết quả. Một QR cũ hoặc bản ghi offline phải bị kiểm tra lại khi đồng bộ.

## Các ca bắt buộc trước khi nghiệm thu

1. Hai nhóm hoặc một đơn cá nhân và một đơn nhóm đồng thời dùng cùng email/CCCD. Hệ thống giữ đúng một suất hiệu lực, không trừ dư chỗ.
2. Nhóm thanh toán thành công nhưng chỉ một số suất khôi phục được sau khi hết giữ chỗ. Chỉ những suất hợp lệ nhận lời mời; tiền hoàn thuộc người mua.
3. Tài khoản mới, đã verified, pending, locked, username trùng, phiên sai email và OTP sai/hết hạn. Không trường hợp nào gắn nhầm vé hoặc thay mật khẩu của người có tài khoản.
4. Mail scanner mở link, link cũ sau resend, sửa email đồng thời với claim, claim từ hai tab, worker dừng sau khi gửi. Mỗi vé có tối đa một người nhận hiện hành.
5. Email sai trước/sau thanh toán và sai sau khi đã nhận. Sau khi khóa vé tranh chấp, QR, BIB, CCCD và đồng bộ offline đều không thể ghi thêm check-in cho vé đó.
6. Đại diện xem nhóm, thành viên chỉ xem vé mình, staff khác giải bị từ chối. Gọi trực tiếp API danh sách/chi tiết không lộ QR người khác. Thành viên nhận chứng nhận/kết quả; đại diện vẫn theo dõi đơn thanh toán.
7. **Nhóm 5 người, 5 vé đã nhận, 5 kit đã lấy hộ, chỉ 3 VĐV đến:** màn nhóm hiển thị nhận vé **5/5**, phát kit **5/5**, có mặt **3/5**. Hai người vắng không tự thành đang chạy khi đến giờ súng.
8. Vé cũ đã qua quầy, QR v1, một nhóm nhiều cự ly có giờ xuất phát khác nhau và một máy staff còn dữ liệu offline. Không ghi đè lịch sử hoặc tái kích hoạt QR đã thu hồi.

Khi bàn giao kết quả triển khai, ghi rõ repo đã sửa, migration đã soạn, bài test đã chạy, kết quả thực tế và các bước vận hành còn cần chủ dự án/BTC xác nhận.
