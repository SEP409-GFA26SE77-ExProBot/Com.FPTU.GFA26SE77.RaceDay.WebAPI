# Hướng dẫn luồng đăng ký nhóm và nhận vé qua email

Cập nhật: 31/12/2026. Tài liệu mô tả code hiện tại của WebAPI và cách các client sử dụng luồng này.

## 1. Phạm vi và nguyên tắc

- Mọi **nhóm tạo mới** đều dùng luồng nhận vé qua email, không cần khai báo ID giải để bật tính năng. Giải vẫn phải đáp ứng điều kiện mở đăng ký, cự ly, suất và cấu hình gửi lời mời.
- Đại diện đăng ký 2–10 VĐV, mỗi người dùng một email riêng và giấy tờ riêng. Một nhóm có thể đăng ký nhiều cự ly trong cùng giải.
- Chưa cần có tài khoản khi đại diện nhập thông tin thành viên. Hệ thống không tự cấp tài khoản hoặc gửi mật khẩu cho thành viên.
- Email nhận vé đã có tài khoản đang hoạt động và đã xác thực: vé vào thẳng tài khoản đó sau thanh toán, không cần mở link. Chưa có tài khoản: thành viên tự đăng ký hoặc đăng nhập, xác thực email rồi nhận vé. Tái sử dụng IAM hiện có, không bổ sung OAuth/Google Login.
- Đơn cá nhân và vé nhóm cũ không tự động chuyển sang luồng mới. Nhận diện từng vé bằng `RequiresTicketClaim`.
- Nhận vé, duyệt hồ sơ, nhận kit, check-in có mặt và thi đấu là các bước độc lập.

## 2. Dữ liệu và quyền sở hữu

Schema thực tế không có bảng riêng tên `Ticket`, `GroupMember` hoặc `CheckIn` cho luồng này. Một thành viên/một suất vé là một bản ghi `EventRegistration`.

| Thành phần | Bảng/thuộc tính | Ý nghĩa |
|---|---|---|
| Tài khoản | `iam.users`, `iam.profiles` | IAM quản lý đăng nhập, thông tin tài khoản và xác thực email. |
| OTP | `iam.email_otps` | OTP xác minh email, tái sử dụng dịch vụ IAM. |
| Nhóm | `event.registration_groups` | `OwnerUserId` là người đại diện/người mua, lưu tổng tiền và trạng thái nhóm. |
| Thành viên/vé | `event.event_registrations` | `GroupId` liên kết nhóm; `UserId` vẫn là người mua, không đổi khi nhận vé. |
| Người nhận vé | `ParticipantUserId`, `ClaimedAtUtc` | Tài khoản VĐV và thời điểm nhận vé thành công. |
| Email đích | `RecipientEmailNormalized` | Email nhận vé được trim và chuyển chữ thường. |
| Phiên bản vé | `TicketRevision` | Thay đổi khi gửi lại link, tạm khóa hoặc cấp lại; dùng để vô hiệu hóa link/QR cũ. |
| Hàng đợi email | `ClaimQueuedAtUtc`, `ClaimSentAtUtc`, `ClaimRetryAtUtc`, `ClaimExpiresAtUtc` | Điều phối gửi lời mời ngay trên bản ghi đăng ký. |
| Có mặt | `PresentAtUtc`, `PresentByUserId` | Check-in của vé theo luồng mới. |
| Nhận kit | `KitCollectedAtUtc`, `KitCollectedByUserId` | Mốc trao kit, độc lập với có mặt. |
| Lịch sử | `RegistrationTimelineEntry` | Ghi nhận các thao tác như nhận kit, check-in, sửa email, khóa và cấp lại vé. |

Các quan hệ với tài khoản IAM là quan hệ nghiệp vụ qua ID. `GroupId` có khóa ngoại tới nhóm trong Event.

```mermaid
flowchart LR
    O["Tài khoản người mua"] -->|OwnerUserId| G["RegistrationGroup"]
    G -->|GroupId: nhiều suất| R["EventRegistration"]
    O -->|UserId: giữ nguyên| R
    P["Tài khoản VĐV đã xác thực email"] -->|ParticipantUserId sau nhận vé| R
    R --> C["Có mặt: PresentAtUtc"]
    R --> K["Nhận kit: KitCollectedAtUtc"]
```

**Phân quyền đọc:**

- Đại diện dùng API nhóm để xem tên, email đích, cự ly và trạng thái từng người. Với vé mới, DTO nhóm che thông tin cá nhân nhạy cảm và không cấp QR cá nhân của thành viên.
- VĐV dùng API đăng ký cá nhân để xem vé đã liên kết với mình. Người mua không được lấy chi tiết vé người khác chỉ vì `UserId` trên đăng ký vẫn là người mua.
- `RunnerUserId` lấy `ParticipantUserId` với vé mới, lấy `UserId` với vé cũ. Các chức năng liên quan VĐV cần sử dụng đúng danh tính này.
- `IsProxy` trong dữ liệu đăng ký biểu thị **đăng ký hộ**, không phải thao tác nhận kit hộ. DTO cá nhân có thể chiếu lại cờ này theo người xem.

## 3. Luồng tổng thể

```mermaid
flowchart TD
    A["Đại diện đăng nhập, nhập 2–10 thành viên"] --> B["Kiểm tra email, giấy tờ, cự ly và suất"]
    B --> C["Tạo nhóm và các đơn pending_payment"]
    C --> D["Thanh toán một lần cho nhóm"]
    D --> E["Backend xử lý thanh toán và từng suất hợp lệ"]
    E --> Z{"Email nhận vé đã có tài khoản đã xác thực?"}
    Z -->|Có| P
    Z -->|Chưa| F["Xếp hàng gửi link nhận vé từng người"]
    E --> H["Tự duyệt hoặc chờ BTC duyệt từng hồ sơ"]
    F --> I["Thành viên mở link, lấy ngữ cảnh lời mời"]
    I --> J{"Trạng thái tài khoản?"}
    J -->|new| K["Form đăng ký chung: điền sẵn thông tin, tự chọn username và password"]
    K --> L["Nhập OTP xác thực email"]
    J -->|pending| L
    L --> M["Đăng nhập"]
    J -->|existing| M
    J -->|locked| X["Liên hệ hỗ trợ"]
    M --> N["Accept: email đã xác thực khớp lời mời"]
    N --> P["Vé xuất hiện trong tài khoản VĐV"]
    H --> Q{"Đã nhận vé, confirmed, có BIB và không bị khóa?"}
    P --> Q
    Q -->|Có| R["Xem QR cá nhân"]
    R --> S["Staff tra cứu, đối chiếu đúng VĐV có mặt"]
    S --> T["Xác nhận có mặt riêng từng người"]
```

Nếu đã đăng nhập đúng tài khoản active và email đã xác thực, thành viên có thể nhận vé ngay bằng phiên hiện tại. Không cần nhập OTP lại cho mỗi vé.

### 3.1. Tạo nhóm và thanh toán

1. Hồ sơ của đại diện phải đủ thông tin và có ảnh giấy tờ, thiếu thì trả `code = PROFILE_INCOMPLETE`. Với từng thành viên, đại diện nhập **email trước**: email đã có tài khoản thì form tự điền và khóa ô (họ tên, giới tính hiện đủ; ngày sinh, điện thoại, số giấy tờ đã che), chỉ nhập ô hồ sơ còn thiếu; chưa có tài khoản thì nhập như thường. Rà lại **họ tên – email – cự ly** trước khi tạo đơn.
2. Backend kiểm tra 2–10 người, tối đa một `isSelf`, email và CCCD/hộ chiếu không trùng trong nhóm, không xung đột với suất đang được giữ trên cùng giải, cự ly hợp lệ và đủ chỗ.
3. Nếu chọn “Tôi cũng tham gia”, backend yêu cầu email tài khoản đã xác thực và dùng email IAM cho suất chính chủ; không tin email tự nhập thay thế cho suất này.
4. Tạo một nhóm và N đăng ký `pending_payment`, mỗi đăng ký có `RequiresTicketClaim = true`. Giá và thời hạn giữ chỗ được chốt theo chức năng hiện có.
5. Checkout nhóm tạo thanh toán cha và các phần thanh toán theo VĐV. Không checkout từng vé để thay cho checkout nhóm.
6. Sau khi backend xử lý thanh toán, chỉ các suất còn hợp lệ được xếp hàng gửi email. Thành viên đã có tài khoản thì vé được gắn ngay vào tài khoản và email là thư báo có vé, không phải link nhận vé. Không coi màn hình báo thanh toán thành công của client là bằng chứng hoàn tất.
7. Suất chính chủ của đại diện được tự liên kết sau thanh toán; đại diện chỉ mua hộ sẽ không có vé cá nhân của các thành viên.

**Duyệt hồ sơ theo từng người:** không có bệnh lý đặc biệt thì có thể tự duyệt và cấp BIB sau thanh toán, nhưng cự ly phải có dải BIB được cấu hình hợp lệ. Có bệnh lý đặc biệt thì giữ `pending_approval` để BTC duyệt. Không duyệt cả nhóm chỉ vì một thành viên cần duyệt.

Ví dụ A không có bệnh lý, B có bệnh lý: A có thể được duyệt tự động, B chờ duyệt. Cả hai có thể nhận lời mời và liên kết tài khoản khi đơn ở `pending_approval` hoặc `confirmed`; chỉ người đủ điều kiện mới thấy QR và check-in được. B bị từ chối không biến A thành đơn cá nhân: A vẫn có `GroupId` và quyền vé riêng. Trạng thái tiền/hoàn tiền tiếp tục đi qua nghiệp vụ Payment hiện có.

### 3.2. Nhận vé và xác thực email

Phần này dành cho email chưa có tài khoản đã xác thực. Nếu VĐV tạo tài khoản bằng đúng email đó mà không mở link, vé đang chờ được gắn khi VĐV mở «Đăng ký của tôi».

Email chứa link dạng:

```text
https://<USER_WEB_ORIGIN>/claim-ticket#<token>
```

Client lấy token sau dấu `#`, gọi `ticket-claims/context` để nhận `{ email, fullName, phone, account }`.

| `account` | Cách xử lý |
|---|---|
| `new` | Mở form đăng ký tài khoản hiện có, điền sẵn họ tên, email, điện thoại. Họ tên và điện thoại được sửa; email chỉ đọc. Tự chọn username, password, xác nhận password; gửi đăng ký theo lời mời, sau đó xác minh OTP và đăng nhập. |
| `pending` | Tái sử dụng tài khoản chưa xác thực: nhập OTP hoặc gửi lại OTP. Không gọi đăng ký lại để đổi username/password của tài khoản này. |
| `existing` | Đăng nhập bằng tài khoản hiện có, hoặc dùng phiên đúng tài khoản đang mở. |
| `locked` | Thông báo tài khoản bị khóa, hướng dẫn liên hệ hỗ trợ. |

Sau xác minh và đăng nhập, gọi `ticket-claims/accept` với Bearer token của VĐV và token lời mời. Server đọc trạng thái IAM hiện tại: tài khoản phải active, `EmailVerified = true` và email chuẩn hóa khớp email đích. Sai tài khoản thì đổi tài khoản, giữ lời mời để tiếp tục.

UserWeb và RunnerMobile dùng lại form đăng ký, xác thực và đăng nhập chung, không có form tạo tài khoản riêng trong màn nhận vé. Lời mời được giữ qua các bước; đúng tài khoản đã xác thực thì tự nhận vé và mở chi tiết, không cần bấm nhận vé lần nữa. UserWeb dùng `/register?claim=1`, `/verify-email?claim=1` và `/login?from=%2Fclaim-ticket`; token vẫn được giữ trong cookie HttpOnly của BFF, không đưa vào query đăng ký/đăng nhập.

Họ tên và điện thoại sửa trong form chỉ lưu vào tài khoản, không thay đổi hồ sơ đăng ký giải trên vé. Để trống điện thoại tùy chọn được giữ nguyên khi nhận vé hoặc đọc hồ sơ sau đó. Nếu email đích sai, đại diện/người có quyền sửa email nhận vé rồi gửi lại lời mời qua chức năng hiện có.

Nhận thành công chỉ gán `ParticipantUserId` và `ClaimedAtUtc`, không đổi người mua và không tự duyệt hồ sơ. Gọi accept lại bằng cùng tài khoản trả lại cùng `registrationId` nếu link vẫn hợp lệ; hết hạn hoặc bị đổi phiên bản thì link không còn dùng được.

### 3.3. Vé cá nhân và nhóm quản lý

- **Vé của tôi:** `GET /api/v1/event/registrations/mine`; lấy chi tiết bằng `GET /api/v1/event/registrations/{registrationId}`.
- **Nhóm tôi quản lý:** `GET /api/v1/event/registration-groups/mine`; chỉ trả nhóm thuộc người gọi có vé theo luồng mới.
- `confirmed` chưa đủ để hiển thị QR. Cần đúng người nhận, vé không bị tạm khóa, có BIB, giải chưa bị hủy và VĐV đã bấm «Tôi muốn check-in» (`POST /api/v1/event/registrations/{registrationId}/activate-ticket`; hồ sơ VĐV thiếu thông tin hoặc ảnh giấy tờ thì trả `code = PROFILE_INCOMPLETE`). Quét QR khi VĐV chưa bấm trả `code = TICKET_NOT_ACTIVATED`. Luôn sử dụng `qrPayload` do server cấp, không tự dựng QR dự phòng.
- Trưởng nhóm xem được BIB của mọi thành viên nhưng không có QR của họ. Vé đăng ký hộ kiểu cũ (`IsProxy`, không `RequiresTicketClaim`) không có tài khoản chính chủ: không sinh QR, quét QR cũ bị từ chối; staff tra CCCD/BIB của chính VĐV.
- QR mới chứa `registration_id`, `event_id`, `bib`, `revision`, `sig`; chữ ký ràng buộc thêm người nhận vé. Không lấy `user_id` của người mua để dựng QR mới.

## 4. Check-in, nhận kit và thi đấu

### 4.1. Xác nhận có mặt

1. Staff đăng nhập và chọn đúng giải được phân công.
2. Quét QR cá nhân hoặc tra BIB/CCCD bằng `POST /api/v1/event/check-in/preview`.
3. Quét QR hay tra BIB/CCCD đều chỉ mở khung đối chiếu. Staff so người thực tế với thông tin và ảnh giấy tờ (`GET /api/v1/event/registrations/{registrationId}/identity-photo`), bấm «Xác nhận check-in» thì client mới gửi `POST /api/v1/event/check-in`. Riêng preview không ghi nhận có mặt.
4. Với vé mới, chỉ cho xác nhận khi `canConfirmPresence = true` và VĐV thực tế có mặt. Body ghi check-in phải có `confirmPresence: true`, không kèm thông tin người nhận hộ.
5. Server yêu cầu đăng ký `confirmed`, đã liên kết tài khoản, có BIB, vé không bị khóa và giải chưa hủy; sau đó ghi `PresentAtUtc`/`PresentByUserId`.
6. Quét lại không ghi đè thời điểm có mặt đầu tiên. Chỉ xác nhận người được chọn, không check-in toàn nhóm.

Trong DTO, `checkedInAtUtc` của vé mới được chiếu từ `PresentAtUtc`; vé cũ dùng `CheckedInAtUtc`. Không đọc cột legacy rồi suy ra có mặt cho vé đã chuyển đổi.

**StaffMobile:** vé theo luồng mới cần mạng để kiểm tra quyền và trạng thái tại server, không đưa vào hàng đợi check-in offline. Luồng offline của vé cũ vẫn được giữ; không tự thêm `confirmPresence` khi phát lại các lượt cũ.

### 4.2. Nhận kit

Phát kit là bước sau khi check-in đã được máy chủ ghi nhận. Vé phải `confirmed`, có check-in và không bị tạm khóa; vé nhận qua email phải đã được nhận hợp lệ. `POST /api/v1/event/check-in/{registrationId}/kit/photo?eventId={eventId}` gửi ảnh xác nhận; endpoint JSON `/kit` được giữ theo cấu hình yêu cầu ảnh hiện có. Ngoài khung giờ, cả check-in lẫn phát kit bị từ chối với mã `KIT_OUTSIDE_WINDOW` cho mọi vai trò, kể cả BTC/Admin. `outsideWindowReason` của client cũ không mở ngoại lệ.

**StaffMobile và AdminWeb đã bỏ thao tác nhận kit hộ và không gửi `proxyName`/`proxyIdNumber` khi phát kit.** Người dùng phải đối chiếu và trao kit trực tiếp cho VĐV, tách riêng với xác nhận có mặt. Đây là thay đổi client; WebAPI vẫn giữ khả năng nhận kit hộ qua `KitHandoverRequest`, chưa thay đổi hợp đồng API backend.

Nhận kit không tự ghi có mặt. Vé legacy vẫn giữ điều kiện phải check-in trước khi xác nhận kit.

### 4.3. Tách các trạng thái

| Mốc | Nguồn dữ liệu | Không được suy ra |
|---|---|---|
| Thanh toán | Payment và trạng thái nhóm | Đã nhận vé hoặc đã được duyệt. |
| Đăng ký/duyệt | `Status`: `pending_payment`, `pending_approval`, `confirmed`, `rejected`, `cancelled`, `finished` | `confirmed` đồng nghĩa VĐV đã đến. |
| Nhận vé | `ParticipantUserId`, `ClaimedAtUtc` | Hồ sơ đã được duyệt hoặc đã nhận kit. |
| Nhận kit | `KitCollectedAtUtc` | VĐV có mặt hoặc đã chạy. |
| Check-in có mặt | `PresentAtUtc` với vé mới; DTO `checkedInAtUtc` | VĐV đã xuất phát hoặc hoàn thành. |
| Thi đấu/kết quả | `RaceStatus`, các mốc start/chip/finish và kết quả | Chỉ cần có kit hoặc đến giờ súng là đã chạy. |

Vé mới không được tự chuyển `running` chỉ vì đến giờ súng (`MarkGunStart` bỏ qua `RequiresTicketClaim`). Theo dõi thi đấu theo các thao tác và dữ liệu xuất phát/kết quả hiện có.

Ví dụ nhóm 5 người đã nhận đủ vé, có thể đã nhận kit ở buổi phát trước đó nhưng chỉ 3 người đến giải: **nhận vé 5/5, nhận kit 5/5, check-in 3/5**. Hai người vắng không được tự đánh dấu có mặt hoặc đang chạy.

## 5. API và payload chính

Các đường dẫn dưới đây là API backend. Các ID và token minh họa cần thay bằng giá trị thực; không đưa khóa bí mật vào client.

| Method | Đường dẫn | Người gọi và mục đích |
|---|---|---|
| POST | `/api/v1/event/{eventId}/registration-groups/check-member` | Đại diện; body `{ idNumber, isSelf }`, kiểm tra giấy tờ trước khi nhập tiếp. Không thay thế toàn bộ validation lúc tạo nhóm. |
| POST | `/api/v1/event/{eventId}/registration-groups/lookup-member` | Đại diện; body `{ email }`, trả `status` = `found`, `no_account`, `already_registered`, `self` hoặc `unavailable`; khi `found` có thông tin đã che và `missingFields`. |
| POST | `/api/v1/event/{eventId}/registration-groups` | Đại diện; body `{ members: [GroupMemberInput, ...], liabilityAccepted: true }`, trả nhóm và các đăng ký. |
| GET | `/api/v1/event/registration-groups/{groupId}` | Chủ nhóm xem thông tin nhóm theo quyền. |
| POST | `/api/v1/event/registration-groups/{groupId}/cancel` | Chủ nhóm hủy nhóm chưa thanh toán và nhả chỗ. |
| POST | `/api/v1/payment/checkout/group` | Người mua; body `{ groupId, returnUrl, cancelUrl }`. |
| POST | `/api/v1/event/ticket-claims/context` | Không cần đăng nhập nhưng phải có token lời mời hợp lệ. |
| POST | `/api/v1/event/ticket-claims/register` | Không cần đăng nhập; tạo tài khoản mới theo token lời mời. Trả `204`. |
| POST | `/api/v1/iam/auth/verify-email` | Xác minh email qua OTP. |
| POST | `/api/v1/iam/auth/resend-otp` | Gửi lại OTP xác minh email; khác với gửi lại link nhận vé. |
| POST | `/api/v1/iam/auth/login` | Đăng nhập bằng username và password hiện có. |
| POST | `/api/v1/event/ticket-claims/accept` | Bearer token của VĐV nhận vé; trả `{ registrationId }`. |
| GET | `/api/v1/event/registration-groups/mine` | Đại diện xem các nhóm mình quản lý theo luồng mới. |
| POST | `/api/v1/event/registration-groups/{groupId}/members/{registrationId}/resend` | Chủ nhóm hoặc người có quyền quản lý giải gửi lại link đúng thành viên; trả `204`. |
| POST | `/api/v1/event/check-in/preview` | Admin, organizer của giải hoặc staff được phân công tra cứu. |
| GET | `/api/v1/event/registrations/{registrationId}/identity-photo` | Staff đã điểm danh, chủ giải hoặc Admin xem ảnh giấy tờ của vé đã xác nhận, chỉ trong giờ check-in của cự ly; mỗi lần xem được ghi nhật ký. |
| POST | `/api/v1/event/check-in` | Cùng quyền tra cứu, xác nhận từng VĐV có mặt. |
| GET | `/api/v1/event/check-ins?eventId={eventId}&groupId={groupId}` | Staff/organizer xem trạng thái nhóm đúng giải; `groupId` là tùy chọn. |
| POST | `/api/v1/event/check-in/{registrationId}/kit?eventId={eventId}` | Cùng quyền check-in, ghi nhận trao kit riêng. |

`GroupMemberInput` gồm cự ly, `isSelf`, họ tên, email, điện thoại, ngày sinh, giới tính, giấy tờ, thể chất, nhóm máu, liên hệ khẩn cấp, áo và khai báo sức khỏe. Xem `GroupMemberInputValidator` để biết trường bắt buộc; không gửi chỉ email nếu form đăng ký hiện tại vẫn yêu cầu các trường còn lại. Thành viên đã có tài khoản: để trống `fullName`, `phone`, `dateOfBirth`, `gender`, `idNumber`, server lấy từ hồ sơ; chỉ gửi các ô nằm trong `missingFields`.

Các bước nhận vé lần lượt dùng các body:

```json
{ "token": "<token-trong-fragment-link>" }
```

Body trên dùng cho context và accept; accept phải thêm header `Authorization: Bearer <access-token>`.

```json
{ "token": "<token>", "username": "runner.new", "password": "<mat-khau-tu-chon>", "fullName": "Nguyễn Văn An", "phone": "0901234567" }
```

Body đăng ký lời mời không nhận email thay thế từ client. `fullName` và `phone` là giá trị đã kiểm tra/chỉnh sửa trong form; `phone: ""` bỏ trống điện thoại. Client cũ không gửi hai trường này vẫn dùng dữ liệu từ vé. Mật khẩu tối thiểu 8 ký tự; username tuân theo validation IAM.

```json
{ "email": "runner@example.com", "otp": "123456" }
```

Body xác minh email. Gửi lại OTP chỉ dùng `{ "email": "runner@example.com" }`; login dùng `{ "username": "runner.new", "password": "<mat-khau>" }`.

Tra cứu rồi xác nhận có mặt bằng BIB:

```json
{ "eventId": "<event-id>", "bib": "100001" }
```

```json
{ "eventId": "<event-id>", "bib": "100001", "confirmPresence": true }
```

Khi dùng QR, thay `bib` bằng `qrPayload` là chuỗi JSON **nguyên vẹn** từ QR. Không rút QR có chữ ký thành BIB rồi gửi lại. Khi dùng giấy tờ, thay bằng `idNumber`.

Không có body hoặc UI xin ngoại lệ ngoài giờ. Check-in offline gửi thêm `capturedAtUtc` là giờ quét thật: trong giờ quy định và còn trong 24 giờ thì được ghi nhận dù đồng bộ sau khi đóng; quét ngoài giờ, quá 24 giờ hoặc thời điểm không hợp lệ bị từ chối. Client không tự gửi lại kèm lý do. Lượt đang chờ đồng bộ chưa đủ điều kiện phát kit; giờ phát kit kiểm tra theo thời điểm xác nhận ở server.

## 6. Link an toàn và gửi email

- Token hiện tại có dạng `<registrationId dạng N: 32 ký tự>.<HMAC-SHA256: 64 ký tự hex>`. Đây là HMAC theo ID và `TicketRevision`, không phải token ngẫu nhiên lưu hash trong bảng riêng.
- Thời hạn là thời điểm sớm hơn giữa **48 giờ sau lúc xếp hàng** và giờ xuất phát cự ly; nếu cự ly thiếu giờ thì dùng giờ giải. Giờ xuất phát được đổi từ giờ địa phương theo chức năng `RaceLocalTime`.
- Mở link/đọc context không nhận vé. Chỉ accept hợp lệ mới liên kết tài khoản.
- Chữ ký link và email verified là hai điều kiện riêng. Biết link không đủ để nhận vé bằng tài khoản khác email.
- Gửi lại link tạo `TicketRevision` mới, vô hiệu link cũ; khoảng cách gửi lại tối thiểu 2 phút tính theo `ClaimQueuedAtUtc`. Không gửi lại cho vé đã nhận, bị khóa hoặc không còn trạng thái nhận vé hợp lệ.
- Worker chạy mỗi 15 giây, lấy tối đa 25 đăng ký đến lượt, có cơ chế giữ lượt/retry khoảng 2 phút. Email không nhất thiết tới ngay khi API trả thành công.
- `ClaimSentAtUtc` phản ánh lượt gửi được worker hoàn tất, không chứng minh thư đã vào inbox. Khi lỗi cần xem worker, email sender, SMTP và spam/bounce.
- Không log token/OTP/mật khẩu, không đưa link nhận vé vào QR check-in và không chuyển token sang các dịch vụ bên ngoài.

## 7. Sai email, link hết hạn và vé đã liên kết

| Tình huống | Cách xử lý |
|---|---|
| Nhập sai email trước khi tạo đơn | Đại diện sửa form và rà lại danh sách. |
| Đã có đơn chưa thanh toán | Không giả định sửa form là sửa đơn đã lưu. Dùng luồng hủy nhóm chưa thanh toán rồi đăng ký lại; kiểm tra trạng thái thanh toán ở server trước khi hủy. |
| Đã thanh toán, chưa nhận vé | Liên hệ BTC/admin để sửa email bằng API quản lý, có lý do và kiểm tra trùng; gửi link mới, vô hiệu link cũ. Đại diện không có quyền tự gọi API sửa email này. |
| Vé đã nhận nhưng sai người/email | BTC đối chiếu, tạm khóa vé rồi cấp lại. Không tự đổi chủ vé chỉ bằng email trên form. |
| Email đã có tài khoản | Đăng nhập hoặc xác thực tài khoản pending, không tạo tài khoản mới đè thông tin cũ. |
| Username đã tồn tại | Chọn username khác nếu đang tạo tài khoản mới; giữ email của lời mời. |
| Email trùng trong nhóm hoặc đã có suất hiệu lực trên giải | Từ chối và yêu cầu sửa/đối soát, không tạo hai suất cho cùng người. |
| Link hết hạn hoặc link cũ sau resend | Xin đại diện/BTC gửi lại nếu vé và thời điểm còn cho phép nhận. Gửi lại không vượt quá hạn xuất phát. |
| Vé đã nhận bằng cùng tài khoản | Accept có tính lặp an toàn khi link còn hợp lệ; có thể xem vé từ tài khoản. |
| Vé đã nhận bởi tài khoản khác | Không ghi đè liên kết; liên hệ BTC xử lý. |

API quản lý (đòi quyền admin hoặc organizer của đúng giải):

- `PATCH /api/v1/event/organizer/registrations/{registrationId}/recipient-email`
- `POST /api/v1/event/organizer/registrations/{registrationId}/suspend-ticket`

Ví dụ sửa email chưa nhận:

```json
{ "email": "correct@example.com", "reason": "Đối chiếu VĐV, sửa email nhập nhầm.", "reissue": false }
```

Tạm khóa dùng `{ "reason": "Đang đối chiếu quyền sở hữu vé." }`. Sau khi đã khóa và xác minh hồ sơ, cấp lại qua PATCH với `reissue: true`. Cấp lại xóa liên kết tài khoản và mốc có mặt cũ, ghi lịch sử thu hồi mốc có mặt, đổi phiên bản và xếp hàng link mới. Lịch sử nhận kit không tự xóa theo thao tác cấp lại.

## 8. Web, mobile và cấu hình URL

| Client | Hành vi hiện tại |
|---|---|
| UserWeb | Mở `/claim-ticket#<token>`, đăng ký/xác minh OTP/đăng nhập và nhận vé trong web. |
| RunnerMobile | Có “Nhận vé từ email” để dán link và làm luồng trong app, OTP 6 ô; có “Nhóm tôi quản lý”. Nhận trên web xong thì đăng nhập cùng tài khoản trong app sẽ thấy vé, không phải claim lại. |
| Android App Links | App đã có phần nhận link. Mở thẳng app từ email còn phụ thuộc domain được cấu hình và xác minh liên kết Android; không giả định mọi URL web/local sẽ tự mở app. |
| StaffMobile | Quét QR hay tra BIB/CCCD đều mở khung đối chiếu có nút xem ảnh giấy tờ, bấm xác nhận từng người; phát kit trực tiếp cho VĐV; đã bỏ nhập thông tin nhận hộ. |
| AdminWeb | Quét QR hay tra CCCD đều mở khung đối chiếu có nút xem ảnh giấy tờ, bấm xác nhận mới ghi. Check-in xong mới phát kit; không có form nhận hộ hoặc lý do ngoại lệ ngoài giờ. |

Hai cấu hình nhận vé của WebAPI:

| Key .NET / tên biến môi trường | Vai trò |
|---|---|
| `Event:TicketClaim:WebOrigin` / `Event__TicketClaim__WebOrigin` | Origin **UserWeb**, dùng dựng link email. Không phải URL WebAPI. Chỉ nhận origin không có path/query/fragment hay user-info. |
| `Event:TicketClaim:SigningKey` / `Event__TicketClaim__SigningKey` | Khóa bí mật riêng phía server, tối thiểu 32 ký tự để ký/kiểm tra link nhận vé. |

Production dùng HTTPS. HTTP loopback như `http://localhost:3000` chỉ được chấp nhận khi `ASPNETCORE_ENVIRONMENT=Development`. Trên điện thoại, `localhost` là chính điện thoại; link local không tự trỏ về máy chạy web/API.

- Đổi domain UserWeb: kiểm tra `WebOrigin` và cấu hình liên kết ứng dụng tương ứng.
- Đổi URL backend: cập nhật địa chỉ API của các client theo cấu hình triển khai; không đổi `WebOrigin` thành URL backend.
- Không đổi SigningKey chỉ vì đổi URL backend. Đổi khóa sẽ vô hiệu các link đang được ký bằng khóa cũ.
- SMTP dùng cấu hình email hiện có; cấu hình claim không thay thế SMTP. QR check-in dùng cơ chế khóa `Event:TicketQrSecret`/`Jwt:SigningKey` hiện có, khác khóa link claim.
- Không còn cấu hình danh sách ID giải để bật nhóm mới. Các vé cũ vẫn dựa trên cờ dữ liệu từng đăng ký.

Tài liệu này chỉ mô tả cấu hình; không yêu cầu tự sửa `.env`. Khi cần sửa cấu hình thực tế phải giải thích giá trị, mục đích, tác động và báo chủ dự án trước. Thay đổi cấu hình của tiến trình đang chạy thường cần reload/restart để có hiệu lực.

## 9. Tương thích dữ liệu cũ và tính nhất quán

- Migration `20261218083135_AddGroupTicketClaims` bổ sung các cột claim/presence và index trên bảng đăng ký, không tự liên kết vé cũ theo email. Có migration trong source không đồng nghĩa mọi database triển khai đã áp dụng.
- Các index unique có điều kiện chặn trùng `(EventId, RecipientEmailNormalized)`, `(EventId, ParticipantUserId)` và giấy tờ của các suất có email đích; bản ghi rejected/cancelled được loại khỏi điều kiện active của các index này.
- Luồng tạo đơn trên PostgreSQL dùng transaction và advisory lock theo giải, kết hợp kiểm tra nghiệp vụ và unique index. Không bỏ qua kiểm tra DB chỉ vì FE đã kiểm tra email/CCCD.
- `TicketRevision`, `ParticipantUserId`, `PresentAtUtc`, `KitCollectedAtUtc` là các concurrency token. Claim kiểm tra lại khi có xung đột; endpoint ghi có mặt/kit retry một lần khi gặp `DbUpdateConcurrencyException`.
- Endpoint chuyển đổi vé cũ theo cự ly nằm dưới `/api/v1/event/organizer/{eventId}/distances/{distanceId}/ticket-claim-cutover`: **GET để rà soát**, POST mới áp dụng chuyển đổi. Chỉ dùng sau khi BTC đối soát email, giấy tờ, tài khoản và trạng thái cự ly chưa xuất phát; không tự chạy khi thử luồng nhóm mới.
- Chuyển đổi giữ lịch sử check-in legacy và kit, không dùng lịch sử đó để tự xác nhận có mặt mới. QR cũ của vé chuyển đổi không được dùng thay QR mới.

## 10. Các ca kiểm thử và xử lý lỗi

1. Tạo nhóm mới ở các giải khác nhau mà không khai báo ID giải; nhóm 2 và 10 người hợp lệ, 1/11 người bị từ chối.
2. Email trùng khác hoa/thường/khoảng trắng, CCCD trùng, xung đột với đơn cá nhân/nhóm khác, và hai yêu cầu đồng thời: chỉ giữ đúng số suất hợp lệ.
3. Đại diện chỉ mua hộ không thấy vé/QR thành viên trong danh sách cá nhân. Đại diện cũng tham gia chỉ nhận quyền vé của chính mình.
4. Tài khoản mới: đăng ký theo token, nhận OTP, nhập sai/đúng/hết hạn, gửi lại OTP, đăng nhập và accept. Email không được thay từ client.
5. Tài khoản existing/pending/locked, username trùng, sai tài khoản đang đăng nhập: không tạo đè credentials hoặc gán sai vé.
6. Mở link để preview không nhận vé; resend làm link cũ hết hiệu lực; accept lặp cùng tài khoản không tạo liên kết thứ hai.
7. A không có bệnh lý và có dải BIB: tự duyệt. B có bệnh lý: chờ duyệt. Thiếu dải BIB: kiểm tra lý do chưa tự duyệt, không mặc định lỗi claim.
8. Vé đã nhận nhưng pending_approval chưa có QR; bị từ chối, khóa, hủy giải hoặc QR sai chữ ký/phiên bản không được check-in.
9. Nhóm 5 người, 3 người đến: chỉ 3 thao tác ghi có mặt. Nhận kit và giờ súng không tự tạo 2 lượt còn lại.
10. Staff sai giải bị từ chối; preview không ghi có mặt; quét lặp giữ mốc đầu tiên; StaffMobile vé mới mất mạng không xếp hàng xác nhận.
11. StaffMobile, AdminWeb và UserWeb không có cách xin ngoại lệ ngoài giờ. Phát kit chỉ sau check-in đã đồng bộ và trong giờ quy định; ngoài giờ bị từ chối kể cả gửi lý do hoặc dùng tài khoản BTC/Admin. Phát kit không tự ghi check-in.
12. Sửa email/cấp lại đồng thời với accept, resend hoặc quét QR: không phục hồi link/QR cũ hay ghi đè chủ vé hiện tại.
13. Email nhận vé đã có tài khoản đã xác thực: vé hiện trong «Đăng ký của tôi» của thành viên ngay sau thanh toán, không cần mở email. Tài khoản đã có vé khác trên cùng giải thì không gắn, vé giữ nguyên để BTC xử lý.

Khi email không tới: xác định đang chờ **OTP** hay **link nhận vé**, kiểm tra đúng email đích, trạng thái đăng ký, thời hạn, các mốc hàng đợi/đã gửi, log worker và email sender, rồi kiểm tra SMTP và spam. Không đưa token, OTP hoặc thông tin SMTP bí mật vào log/chụp màn hình báo lỗi.

Các test backend liên quan đã có trong repo (lệnh tham khảo, không phải bước chạy migration hoặc gửi email thật):

```powershell
dotnet test tests/RaceDay.Modules.Event.UnitTests/RaceDay.Modules.Event.UnitTests.csproj --filter "FullyQualifiedName~GroupTicketClaimTests|FullyQualifiedName~RegistrationGroupTests|FullyQualifiedName~CheckInWorkflowTests"
dotnet test tests/RaceDay.Modules.Event.IntegrationTests/RaceDay.Modules.Event.IntegrationTests.csproj --filter "FullyQualifiedName~TicketClaimPersistenceTests"
```

## 11. File nguồn cần tra cứu

| File | Nội dung |
|---|---|
| [EventModule.cs](../src/Modules/Event/RaceDay.Modules.Event.Api/EventModule.cs) | Routes, quyền endpoint, transaction khi tạo nhóm và retry ghi vé. |
| [RegistrationGroupCommands.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/RegistrationGroupCommands.cs) | DTO, validation, tạo/hủy/đọc nhóm và tóm tắt thành viên. |
| [PaymentCompletedEventHandler.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/PaymentCompletedEventHandler.cs) | Xử lý từng suất sau thanh toán, queue email, tự liên kết suất chính chủ. |
| [TicketAutoClaim.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/TicketAutoClaim.cs) / [WaitingTicketClaimer.cs](../src/Modules/Event/RaceDay.Modules.Event.Infrastructure/Registrations/WaitingTicketClaimer.cs) | Gắn vé vào tài khoản có sẵn theo email nhận vé. |
| [RegistrationAutoApproval.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/RegistrationAutoApproval.cs) | Điều kiện tự duyệt và cấp BIB. |
| [TicketClaims.cs](../src/Modules/Event/RaceDay.Modules.Event.Infrastructure/Registrations/TicketClaims.cs) | Context, đăng ký theo lời mời, accept, resend, sửa email, khóa/cấp lại, cutover và worker email. |
| [TicketClaimPolicy.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/TicketClaimPolicy.cs) | Cấu hình, chuẩn hóa email, thời hạn và chống trùng email. |
| [EventRegistration.cs](../src/Modules/Event/RaceDay.Modules.Event.Domain/Registrations/EventRegistration.cs) | Người mua/người nhận, trạng thái, claim, presence, kit và timeline. |
| [RegistrationCommands.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/RegistrationCommands.cs) | DTO, che dữ liệu, danh sách và chi tiết vé theo người nhận. |
| [TicketQr.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/TicketQr.cs) | QR legacy và QR v2 theo registration, revision, participant. |
| [PreviewCheckInQuery.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/PreviewCheckInQuery.cs) / [CheckInCommands.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/CheckInCommands.cs) | Tra cứu, xác nhận có mặt, danh sách và kiểm tra QR/BIB/CCCD. |
| [RaceDayProgress.cs](../src/Modules/Event/RaceDay.Modules.Event.Application/Registrations/RaceDayProgress.cs) | API nghiệp vụ phát kit, báo chưa nhận kit và các mốc liên quan. |
| [EventDbContext.cs](../src/Modules/Event/RaceDay.Modules.Event.Infrastructure/Persistence/EventDbContext.cs) | Mapping bảng, concurrency token và index. |
| [AddGroupTicketClaims](../src/Modules/Event/RaceDay.Modules.Event.Infrastructure/Persistence/Migrations/20261218083135_AddGroupTicketClaims.cs) | Migration schema cho claim và presence. |
| [RegisterUserCommand.cs](../src/Modules/Iam/RaceDay.Modules.Iam.Application/Auth/Register/RegisterUserCommand.cs) | `InvitationOnly`, bảo vệ tài khoản tồn tại và phát OTP khi tạo mới. |
| [VerifyEmailCommand.cs](../src/Modules/Iam/RaceDay.Modules.Iam.Application/Auth/VerifyEmail/VerifyEmailCommand.cs) / [EmailOtpService.cs](../src/Modules/Iam/RaceDay.Modules.Iam.Infrastructure/Identity/EmailOtpService.cs) | Xác minh email và vòng đời OTP. |

Một số comment/Swagger cũ vẫn mô tả QR của mọi thành viên thuộc người mua hoặc kit luôn sau check-in. Khi tích hợp luồng mới, đối chiếu implementation và nhánh `RequiresTicketClaim` nêu trong tài liệu này; không suy rộng mô tả legacy cho tất cả vé.
