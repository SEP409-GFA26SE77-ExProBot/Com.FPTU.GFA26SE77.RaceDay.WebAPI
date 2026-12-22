# RaceDay | Minh chứng chuyển khoản giải thưởng

## Phạm vi và bảo mật

Ảnh mới lưu trên R2 trong bucket riêng. Upload trả reference cố định `/api/v1/event/prize-evidence/{id}`. Chỉ DTO sau kiểm tra quyền mới cấp URL GET ký sẵn trong 5 phút cho ảnh đã gắn. Ai có URL đều xem được đến khi hết hạn. Không ghi URL vào log, analytics, localStorage hay báo cáo lỗi. Response DTO chứa URL có `Cache-Control: private, no-store`.

| API (prefix /api/v1/event) | Thay đổi |
|---|---|
| POST /organizer/uploads?purpose=prize-payment | Multipart như cũ, fileUrl là reference cố định |
| POST /uploads?purpose=prize-receipt và POST /uploads?purpose=prize-dispute | Multipart như cũ, fileUrl là reference cố định |
| POST /organizer/{eventId}/prize-awards/{awardId}/confirm-paid | Gửi reference upload nguyên văn trong evidenceLinks |
| POST /registrations/{registrationId}/prize/received và POST /registrations/{registrationId}/prize/not-received | Gửi reference ảnh mới, khiếu nại cho phép bỏ ảnh |
| GET /prize-evidence/{id}?ticket={ticket} | Giữ lại để xem ảnh cũ trong PostgreSQL |
| GET /organizer/{eventId}/prize-awards, GET /registrations/mine, GET /registrations/{registrationId}, PUT /registrations/{registrationId}/prize/bank-account | Giữ schema, mỗi phần tử của ba mảng ảnh có thể là URL ký, URL public cũ hoặc đường dẫn cũ có ticket |

## Tích hợp UserWeb

- Phân biệt reference UUID từ upload với URL hiển thị. Preview bằng blob của file đã chọn. Reference chưa gắn không dùng để GET ảnh private.
- Trong `src/api/prize-evidence.ts`, giữ multipart và gửi lại nguyên giá trị `stored.fileUrl` khi xác nhận. Xóa lựa chọn upload đã lưu theo format cũ và yêu cầu upload lại nếu chưa xác nhận.
- Gallery dùng URL ký nguyên văn làm src, không gắn JWT. Khi gặp 403 hoặc sắp hết 5 phút, gọi lại GET prize-awards hoặc GET registration tương ứng bằng JWT rồi thay URL từ DTO. Chỉ tự thử lại một lần. Không upload hoặc xác nhận lại để refresh.
- Giữ hỗ trợ URL public cũ và đường dẫn legacy có ticket. Các URL ký trong ví dụ được rút gọn, không dùng để gọi thật.

Các endpoint WebAPI tính từ origin API. Gửi `Authorization: Bearer <accessToken>` theo policy `PublicUser`. Chủ giải hoặc Admin thao tác phía BTC. Chỉ chủ registration đồng thời là người trúng giải thao tác phía Runner. Các ID là UUID. Không thêm phân trang hoặc bộ lọc cho các GET.

Hai POST xác nhận bắt buộc body JSON có `evidenceLinks`. Mỗi bên upload riêng từ 1 đến 5 ảnh, mỗi request upload đúng một file. Dùng nguyên `fileUrl` tương đối do upload trả về. Không gắn host, query hoặc ticket vào giá trị gửi xác nhận. Không dùng `fileName` thay cho `fileUrl`.

1. BTC lấy `items[].id` làm `awardId` từ danh sách trao thưởng. Khi `canConfirmPaid` là true, BTC chuyển khoản bên ngoài hệ thống, upload biên lai rồi gọi confirm-paid. API không chuyển tiền tự động.
2. Runner lấy `id` của vé làm `registrationId`. Khi trạng thái `paid`, xem ảnh BTC, upload ảnh nhận tiền và gọi received. Nếu chưa nhận, dùng not-received với ảnh tùy chọn.
3. Khi BTC chuyển lại từ `not_received`, upload ảnh mới. Hash SHA-256 chặn dùng lại cùng nội dung đã gắn vào award. Chỉ ảnh lần hiện tại xuất hiện trong DTO. Database giữ lịch sử metadata, R2 giữ nội dung từng lần. Nếu nhận HTTP 409, tải lại trạng thái và ảnh trước khi thao tác tiếp.
4. `paid` có trước migration có thể thiếu ảnh BTC. Runner vẫn phải gửi ảnh nhận. Giải chỉ có hiện vật tiếp tục tự hoàn thành. Khi chưa công bố, `prize` có thể null. Khi không trúng, `status` có thể là `not_eligible`. Ba mảng ảnh luôn là [] nếu không có ảnh trên DTO giải thưởng.

Các mẫu JSON 200 bên dưới minh họa StoredFile và DTO. URL và tên file là ví dụ. Không có wrapper `data`. Hai nhánh received và not-received là lựa chọn loại trừ nhau.

## 1. Upload

Backend kiểm tra quyền, trạng thái, định dạng và tính SHA-256 trước khi gọi `IPrivateFileStorage.PutAsync`. Key có dạng `prize-evidence/{id dạng N}`. StoredFile.fileUrl trỏ đến reference dạng UUID có gạch nối. Không gửi URL ký, URL ngoài, query hay ticket trong trường ảnh.

Khi xác nhận, WebAPI đối chiếu chính xác từng URL với metadata đã lưu, kiểm tra uploader, award, purpose, attempt và trạng thái đính kèm. Cấm gửi trùng URL hoặc dùng lại nội dung đã gắn vào award theo SHA-256. URL không đăng ký bị từ chối kể cả khi đúng domain. Backend không tải URL do client gửi. Trước khi đổi trạng thái, backend đọc lại object bằng ObjectKey và đối chiếu SHA-256. Thiếu object hoặc hash sai trả INVALID_EVIDENCE.

`POST /api/v1/event/organizer/uploads?purpose=prize-payment` — multipart/form-data gồm `file` và `awardId`. Chỉ giải có tiền, trạng thái `notified` hoặc `not_received`. HTTP 200 StoredFile

```json
{
  "fileName": "proof.png",
  "fileUrl": "/api/v1/event/prize-evidence/c0c32358-3eee-43a4-9eeb-32297d9f8df8",
  "contentType": "image/png",
  "sizeBytes": 68
}
```

`POST /api/v1/event/uploads?purpose=prize-receipt` hoặc `POST /api/v1/event/uploads?purpose=prize-dispute` — multipart/form-data gồm `file` và `registrationId`. Chỉ trạng thái `paid`. HTTP 200 StoredFile, cùng schema cho hai purpose

```json
{
  "fileName": "receipt.webp",
  "fileUrl": "/api/v1/event/prize-evidence/568f28e0-8936-4ed9-b8fa-565edea5ff8a",
  "contentType": "image/webp",
  "sizeBytes": 42
}
```

Giới hạn 5 MiB (5.242.880 byte), JPG/JPEG image/jpeg, PNG image/png, WEBP image/webp. Backend kiểm tra extension, MIME và chữ ký file. Không upload ảnh ngân hàng vào API cũ khi thiếu purpose. Thiếu purpose vẫn dùng luồng hồ sơ BTC hoặc giấy khám Runner. Các purpose banner, document, shirt, bib không yêu cầu ID giải thưởng.

## 2. BTC xác nhận

`POST /api/v1/event/organizer/{eventId}/prize-awards/{awardId}/confirm-paid`. Hai ID trên path phải khớp. Cần tài khoản ngân hàng đã đăng ký. Body application/json

```json
{
  "evidenceLinks": [
    "/api/v1/event/prize-evidence/c0c32358-3eee-43a4-9eeb-32297d9f8df8"
  ]
}
```

HTTP 200 OrganizerPrizeAwardDto

```json
{
  "id": "7da66bec-ce0d-4903-8040-00cf951e3875",
  "registrationId": "b3e3c68f-a32b-4692-aa21-19691e254ec3",
  "distanceId": "b7747b44-a669-4d1c-9df7-8c406198773d",
  "distanceName": "10K",
  "gender": "male",
  "rank": 1,
  "title": "Top",
  "amount": 50000.0,
  "reward": null,
  "status": "paid",
  "runnerName": "Runner",
  "bibNumber": "1001",
  "email": "test@example.org",
  "phone": "0901111222",
  "bankName": "ACB",
  "bankAccountNumber": "123456789",
  "bankAccountHolder": "A",
  "notifiedAtUtc": "2026-12-17T18:15:05.830858",
  "bankUpdatedAtUtc": "2026-12-17T18:15:05.830858",
  "paidAtUtc": "2026-12-17T18:15:05.830858",
  "notReceivedAtUtc": null,
  "notReceivedCount": 0,
  "receivedAtUtc": null,
  "canConfirmPaid": false,
  "paymentEvidenceLinks": [
    "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/c0c323583eee43a49eeb32297d9f8df8?X-Amz-Expires=300&..."
  ],
  "receiptEvidenceLinks": [],
  "disputeEvidenceLinks": []
}
```

## 3. Runner xác nhận

`POST /api/v1/event/registrations/{registrationId}/prize/received`. Body application/json

```json
{
  "evidenceLinks": [
    "/api/v1/event/prize-evidence/568f28e0-8936-4ed9-b8fa-565edea5ff8a"
  ]
}
```

HTTP 200 RegistrationPrizeDto

```json
{
  "status": "received",
  "awardId": "7da66bec-ce0d-4903-8040-00cf951e3875",
  "title": "Top",
  "rank": 1,
  "gender": "male",
  "amount": 50000.0,
  "reward": null,
  "bankName": "ACB",
  "bankAccountNumber": "123456789",
  "bankAccountHolder": "A",
  "notifiedAtUtc": "2026-12-17T18:15:05.830858",
  "bankUpdatedAtUtc": "2026-12-17T18:15:05.830858",
  "paidAtUtc": "2026-12-17T18:15:05.830858",
  "notReceivedAtUtc": null,
  "receivedAtUtc": "2026-12-17T18:15:06.8479464Z",
  "canSubmitBankAccount": false,
  "canConfirmReceived": false,
  "canReportNotReceived": false,
  "paymentEvidenceLinks": [
    "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/c0c323583eee43a49eeb32297d9f8df8?X-Amz-Expires=300&..."
  ],
  "receiptEvidenceLinks": [
    "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/568f28e089364ed9b8fa565edea5ff8a?X-Amz-Expires=300&..."
  ],
  "disputeEvidenceLinks": []
}
```

## 4. Runner báo chưa nhận

`POST /api/v1/event/registrations/{registrationId}/prize/not-received`. Body JSON tùy chọn. `note` tối đa 500 ký tự, `evidenceLinks` tối đa 5 phần tử gồm fileUrl prize-dispute và/hoặc URL trang kết quả. URL HTTP(S) có segment results, result, leaderboard hoặc ket-qua và path không có đuôi file được lưu dưới dạng tham chiếu Report/Complaint. Backend không truy cập URL đó. Ảnh minh chứng được liên kết theo award và lần chuyển, nội dung báo cáo ghi mã giải thưởng và lần chuyển nếu có ảnh. Không đưa ticket vào Report/Complaint.

```json
{
  "note": "Chưa nhận tiền",
  "evidenceLinks": [
    "/api/v1/event/prize-evidence/1311468c-802d-4944-b324-a1ad9af2c960"
  ]
}
```

Nếu không có ảnh, có thể gửi `{"note":"Chưa nhận được tiền thưởng","evidenceLinks":[]}`.

HTTP 200 RegistrationPrizeDto

```json
{
  "status": "not_received",
  "awardId": "7da66bec-ce0d-4903-8040-00cf951e3875",
  "title": "Top",
  "rank": 1,
  "gender": "male",
  "amount": 50000.0,
  "reward": null,
  "bankName": "ACB",
  "bankAccountNumber": "123456789",
  "bankAccountHolder": "A",
  "notifiedAtUtc": "2026-12-17T18:15:05.830858",
  "bankUpdatedAtUtc": "2026-12-17T18:15:05.830858",
  "paidAtUtc": "2026-12-17T18:15:05.830858",
  "notReceivedAtUtc": "2026-12-17T18:15:06.8351509Z",
  "receivedAtUtc": null,
  "canSubmitBankAccount": true,
  "canConfirmReceived": false,
  "canReportNotReceived": false,
  "paymentEvidenceLinks": [
    "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/c0c323583eee43a49eeb32297d9f8df8?X-Amz-Expires=300&..."
  ],
  "receiptEvidenceLinks": [],
  "disputeEvidenceLinks": ["https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/1311468c802d4944b324a1ad9af2c960?X-Amz-Expires=300&..."]
}
```

### 4.1. Chi tiết khiếu nại và báo cáo chuyển thưởng

`GET /api/v1/event/complaints/detail?complaintId={complaintId}` yêu cầu JWT. Người gửi, chủ giải hoặc Admin được xem. API trả 401 nếu chưa xác thực, 404 nếu không tìm thấy hoặc không có quyền. Quyền Manager xem Report không tự cấp quyền xem Complaint.

HTTP 200 trả trực tiếp `ComplaintDetailDto`. Ví dụ trích các trường liên quan, URL minh họa đã rút gọn.

```json
{
  "id": "d70016a2-b738-4130-ba3c-da207c158c1b",
  "status": "Pending",
  "evidenceLinks": [],
  "paymentEvidenceLinks": ["https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/payment-key?..."],
  "disputeEvidenceLinks": ["https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/dispute-key?..."]
}
```

```ts
type ComplaintDetailDto = ComplaintDto & {
  paymentEvidenceLinks: string[];
  disputeEvidenceLinks: string[];
};
```

| Field | Cách hiển thị |
|---|---|
| `evidenceLinks` | Link thông thường, gồm URL trang kết quả. Giữ xử lý link hiện có. |
| `paymentEvidenceLinks` | Ảnh BTC đã chuyển tiền của lần chuyển bị khiếu nại. |
| `disputeEvidenceLinks` | Ảnh Runner đã gửi khi báo chưa nhận tiền trong cùng lần chuyển. |

- UserWeb dùng response **detail** để mở gallery. Hai mảng ảnh có thể rỗng độc lập. Chỉ hiện “Không có link bằng chứng” nếu cả ba mảng rỗng. Không dùng DTO danh sách, phản hồi trả lời khiếu nại hoặc ảnh của lần chuyển mới nhất để thay thế.
- Hai GET `/api/v1/event/{eventId}/reports/mine` và `/api/v1/event/manager/reports` trả cùng hai trường ảnh trong `items[]` theo quyền Report hiện có. Lấy lại đúng Report theo ID sau khi refresh.
- Response chứa ảnh dùng `Cache-Control: private, no-store`. URL R2 ký 300 giây. Giữ nguyên URL trong `<img>`, không gắn JWT, không qua Next Image optimizer, không hiển thị query trong nhãn hoặc log. Khi hết hạn hoặc gặp 403 từ R2, gọi lại GET ban đầu bằng JWT một lần. Nếu là Complaint, giữ nguyên `complaintId`. Không gửi lại POST. HTTP 503 `EVIDENCE_STORAGE_UNAVAILABLE` khi không ký được URL.
- Ảnh public cũ giữ URL cũ. Ảnh PostgreSQL dùng đường dẫn tương đối kèm ticket và JWT như mục 6. Ticket của Manager trên Report gắn với tài khoản được cấp.
- Dữ liệu mới lưu ID minh chứng đã gắn, AwardId, RegistrationId và lần chuyển cùng các link thông thường trong JSON của Complaint và Report. Không lưu URL ký. Dữ liệu cũ được đối chiếu qua audit, metadata giải và thời điểm tạo Report. Nếu thiếu liên kết đáng tin cậy hoặc có nhiều lần chuyển phù hợp, API không cấp ảnh suy đoán. Không cần tạo lại khiếu nại.

## 5. Xem trạng thái

`GET /api/v1/event/organizer/{eventId}/prize-awards`. Chủ giải hoặc Admin. HTTP 200 OrganizerPrizeAwardsDto

```json
{
  "items": [
    {
      "id": "7da66bec-ce0d-4903-8040-00cf951e3875",
      "registrationId": "b3e3c68f-a32b-4692-aa21-19691e254ec3",
      "distanceId": "b7747b44-a669-4d1c-9df7-8c406198773d",
      "distanceName": "10K",
      "gender": "male",
      "rank": 1,
      "title": "Top",
      "amount": 50000.0,
      "reward": null,
      "status": "paid",
      "runnerName": "Runner",
      "bibNumber": "1001",
      "email": "test@example.org",
      "phone": "0901111222",
      "bankName": "ACB",
      "bankAccountNumber": "123456789",
      "bankAccountHolder": "A",
      "notifiedAtUtc": "2026-12-17T18:15:05.830858",
      "bankUpdatedAtUtc": "2026-12-17T18:15:05.830858",
      "paidAtUtc": "2026-12-17T18:15:05.830858",
      "notReceivedAtUtc": null,
      "notReceivedCount": 0,
      "receivedAtUtc": null,
      "canConfirmPaid": false,
      "paymentEvidenceLinks": [
        "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/c0c323583eee43a49eeb32297d9f8df8?X-Amz-Expires=300&..."
      ],
      "receiptEvidenceLinks": [],
      "disputeEvidenceLinks": []
    }
  ],
  "distances": [
    {
      "distanceId": "b7747b44-a669-4d1c-9df7-8c406198773d",
      "name": "10K",
      "distanceKm": 10,
      "resultsPublished": false,
      "resultsPublishedAtUtc": null,
      "prizeCount": 0
    }
  ]
}
```

`GET /api/v1/event/registrations/{registrationId}`. HTTP 200 RegistrationDto. Chỉ trả dữ liệu prize cho chủ vé. `GET /api/v1/event/registrations/mine` trả HTTP 200 RegistrationDto[] là mảng các object cùng cấu trúc, không có wrapper. Hai GET không nhận body. Ví dụ một vé trong mảng và response chi tiết

```json
{
  "id": "b3e3c68f-a32b-4692-aa21-19691e254ec3",
  "eventId": "4e800db4-22c6-47a5-9759-b8e833d8f79c",
  "distanceId": "b7747b44-a669-4d1c-9df7-8c406198773d",
  "userId": "cec8ee27-b4b2-4ca0-8e5d-3bb97f4afa5b",
  "status": "confirmed",
  "fullName": "Runner",
  "email": "test@example.org",
  "phone": "0901111222",
  "dateOfBirth": null,
  "gender": "male",
  "idNumber": null,
  "heightCm": null,
  "weightKg": null,
  "bloodType": null,
  "emergencyName": null,
  "emergencyPhone": null,
  "shirtType": null,
  "shirtSize": null,
  "shirtColor": null,
  "medicalCodes": null,
  "healthCertFileName": null,
  "healthCertUrl": null,
  "bibNumber": "1001",
  "rejectionReason": null,
  "ticketCode": "RD-4e800db422c647a59759b8e833d8f79c-1001-cec8ee27b4b24ca08e5d3bb97f4afa5b",
  "qrPayload": {
    "user_id": "cec8ee27-b4b2-4ca0-8e5d-3bb97f4afa5b",
    "bib": "1001",
    "event_id": "4e800db4-22c6-47a5-9759-b8e833d8f79c",
    "distance": 10,
    "sig": "7e753cc102a48310072546f401b65ef7"
  },
  "eventName": "Run",
  "distanceLabel": "OTHER · 10K",
  "distanceKm": 10,
  "price": 0,
  "currency": "VND",
  "pricePhaseKey": null,
  "pricePhaseName": null,
  "createdAtUtc": "2026-12-17T18:15:05.8382949Z",
  "checkedInAtUtc": null,
  "checkedInByUserId": null,
  "finishedAtUtc": null,
  "resultSeconds": null,
  "raceStatus": "not_started",
  "slotHeldUntilUtc": null,
  "startedAtUtc": null,
  "startChipAtUtc": null,
  "kitCollectedAtUtc": null,
  "kitNotReceivedReportedAtUtc": null,
  "canReportKitNotReceived": false,
  "resultsPublished": false,
  "timeline": [],
  "prize": {
    "status": "received",
    "awardId": "7da66bec-ce0d-4903-8040-00cf951e3875",
    "title": "Top",
    "rank": 1,
    "gender": "male",
    "amount": 50000.0,
    "reward": null,
    "bankName": "ACB",
    "bankAccountNumber": "123456789",
    "bankAccountHolder": "A",
    "notifiedAtUtc": "2026-12-17T18:15:05.830858",
    "bankUpdatedAtUtc": "2026-12-17T18:15:05.830858",
    "paidAtUtc": "2026-12-17T18:15:05.830858",
    "notReceivedAtUtc": null,
    "receivedAtUtc": "2026-12-17T18:15:06.8479464Z",
    "canSubmitBankAccount": false,
    "canConfirmReceived": false,
    "canReportNotReceived": false,
    "paymentEvidenceLinks": [
      "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/c0c323583eee43a49eeb32297d9f8df8?X-Amz-Expires=300&..."
    ],
    "receiptEvidenceLinks": [
      "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/568f28e089364ed9b8fa565edea5ff8a?X-Amz-Expires=300&..."
    ],
    "disputeEvidenceLinks": []
  },
  "groupId": null,
  "isProxy": false,
  "bibName": null,
  "eventCancelled": false,
  "eventCancellationReason": null
}
```

Response HTTP 200 của `GET /api/v1/event/registrations/mine` khi danh sách có một vé như trên

```json
[
  {
    "id": "b3e3c68f-a32b-4692-aa21-19691e254ec3",
    "eventId": "4e800db4-22c6-47a5-9759-b8e833d8f79c",
    "distanceId": "b7747b44-a669-4d1c-9df7-8c406198773d",
    "userId": "cec8ee27-b4b2-4ca0-8e5d-3bb97f4afa5b",
    "status": "confirmed",
    "fullName": "Runner",
    "email": "test@example.org",
    "phone": "0901111222",
    "dateOfBirth": null,
    "gender": "male",
    "idNumber": null,
    "heightCm": null,
    "weightKg": null,
    "bloodType": null,
    "emergencyName": null,
    "emergencyPhone": null,
    "shirtType": null,
    "shirtSize": null,
    "shirtColor": null,
    "medicalCodes": null,
    "healthCertFileName": null,
    "healthCertUrl": null,
    "bibNumber": "1001",
    "rejectionReason": null,
    "ticketCode": "RD-4e800db422c647a59759b8e833d8f79c-1001-cec8ee27b4b24ca08e5d3bb97f4afa5b",
    "qrPayload": {
      "user_id": "cec8ee27-b4b2-4ca0-8e5d-3bb97f4afa5b",
      "bib": "1001",
      "event_id": "4e800db4-22c6-47a5-9759-b8e833d8f79c",
      "distance": 10,
      "sig": "7e753cc102a48310072546f401b65ef7"
    },
    "eventName": "Run",
    "distanceLabel": "OTHER · 10K",
    "distanceKm": 10,
    "price": 0,
    "currency": "VND",
    "pricePhaseKey": null,
    "pricePhaseName": null,
    "createdAtUtc": "2026-12-17T18:15:05.8382949Z",
    "checkedInAtUtc": null,
    "checkedInByUserId": null,
    "finishedAtUtc": null,
    "resultSeconds": null,
    "raceStatus": "not_started",
    "slotHeldUntilUtc": null,
    "startedAtUtc": null,
    "startChipAtUtc": null,
    "kitCollectedAtUtc": null,
    "kitNotReceivedReportedAtUtc": null,
    "canReportKitNotReceived": false,
    "resultsPublished": false,
    "timeline": [],
    "prize": {
      "status": "received",
      "awardId": "7da66bec-ce0d-4903-8040-00cf951e3875",
      "title": "Top",
      "rank": 1,
      "gender": "male",
      "amount": 50000.0,
      "reward": null,
      "bankName": "ACB",
      "bankAccountNumber": "123456789",
      "bankAccountHolder": "A",
      "notifiedAtUtc": "2026-12-17T18:15:05.830858",
      "bankUpdatedAtUtc": "2026-12-17T18:15:05.830858",
      "paidAtUtc": "2026-12-17T18:15:05.830858",
      "notReceivedAtUtc": null,
      "receivedAtUtc": "2026-12-17T18:15:06.8479464Z",
      "canSubmitBankAccount": false,
      "canConfirmReceived": false,
      "canReportNotReceived": false,
      "paymentEvidenceLinks": [
        "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/c0c323583eee43a49eeb32297d9f8df8?X-Amz-Expires=300&..."
      ],
      "receiptEvidenceLinks": [
        "https://account.r2.cloudflarestorage.com/raceday-private/prize-evidence/568f28e089364ed9b8fa565edea5ff8a?X-Amz-Expires=300&..."
      ],
      "disputeEvidenceLinks": []
    },
    "groupId": null,
    "isProxy": false,
    "bibName": null,
    "eventCancelled": false,
    "eventCancellationReason": null
  }
]
```

`PUT /api/v1/event/registrations/{registrationId}/prize/bank-account` giữ body cũ. Ví dụ request application/json

```json
{"bankName":"ACB","accountNumber":"123456789","accountHolder":"A"}
```

HTTP 200 RegistrationPrizeDto khi cập nhật lần đầu

```json
{
  "status":"notified","awardId":"7da66bec-ce0d-4903-8040-00cf951e3875",
  "title":"Top","rank":1,"gender":"male","amount":50000.0,"reward":null,
  "bankName":"ACB","bankAccountNumber":"123456789","bankAccountHolder":"A",
  "notifiedAtUtc":"2026-12-17T18:15:05.830858","bankUpdatedAtUtc":"2026-12-17T18:15:05.830858",
  "paidAtUtc":null,"notReceivedAtUtc":null,"receivedAtUtc":null,
  "canSubmitBankAccount":true,"canConfirmReceived":false,"canReportNotReceived":false,
  "paymentEvidenceLinks":[],"receiptEvidenceLinks":[],"disputeEvidenceLinks":[]
}
```

## 6. Xem ảnh

Với URL ký R2 hoặc URL public cũ đã kiểm tra origin và prefix, hiển thị trực tiếp qua `<img src={fileUrl} alt="Minh chứng" referrerPolicy="no-referrer" />`. Không dùng Axios có interceptor gắn JWT cho request này.

Với ảnh cũ, dùng `GET /api/v1/event/prize-evidence/{id}?ticket={ticket}` không body. URL có ticket do API cấp trong DTO. Ticket ràng buộc ID và có hiệu lực 5 phút. Mỗi lần đọc vẫn kiểm tra JWT và quyền trên award. Khi ticket hết hạn, lấy lại DTO để nhận ticket mới. HTTP 200 trả bytes từ PostgreSQL với Content-Type ảnh và Cache-Control private, no-store. Thu hồi blob URL khi gỡ component.

```ts
async function readProof(path: string, apiOrigin: string, token: string) {
  const url = new URL(path, apiOrigin);
  if (url.origin !== new URL(apiOrigin).origin || !url.pathname.startsWith('/api/v1/event/prize-evidence/'))
    throw new Error('Invalid evidence URL');
  const response = await fetch(url, { headers: { Authorization: 'Bearer ' + token } });
  if (!response.ok) throw new Error(String(response.status));
  return URL.createObjectURL(await response.blob());
}
```

## 7. Lỗi

| HTTP | Trường hợp |
|---|---|
| 400 | PAYMENT_EVIDENCE_REQUIRED, RECEIPT_EVIDENCE_REQUIRED, INVALID_EVIDENCE, EVIDENCE_LIMIT_EXCEEDED, INVALID_FILE_FORMAT, FILE_SIZE_EXCEEDED |
| 401 | Chưa xác thực hoặc token hết hạn |
| 403 | EVIDENCE_ACCESS_DENIED, PRIZE_ACCESS_DENIED hoặc ticket không hợp lệ |
| 404 | PRIZE_AWARD_NOT_FOUND, kể cả khi dùng API ảnh cũ cho ID ảnh mới với ticket hợp lệ |
| 503 | EVIDENCE_STORAGE_UNAVAILABLE khi storage báo lỗi upload, đọc hoặc ký URL |
| 409 | INVALID_PRIZE_STATUS, CONCURRENT_PRIZE_UPDATE hoặc xung đột EF Core |

Ví dụ khi gửi `{"evidenceLinks":[]}` từ BTC ở trạng thái hợp lệ

```json
{
  "error": "Vui lòng đính kèm ảnh minh chứng.",
  "code": "PAYMENT_EVIDENCE_REQUIRED"
}
```

Lỗi DomainException không có mã, FluentValidation và xung đột EF có thể chỉ có `error`. Lỗi binding body thiếu, xác thực hoặc routing có thể không có JSON. Kiểm tra HTTP status trước khi đọc body.

## 8. Kiểu TypeScript

```ts
interface PaymentUpload { file: File; awardId: string }
interface RunnerUpload { file: File; registrationId: string }
interface SubmitPrizeBankAccountRequest { bankName: string; accountNumber: string; accountHolder: string }
interface StoredFile { fileName: string; fileUrl: string; contentType: string; sizeBytes: number }
interface ConfirmPrizeEvidenceRequest { evidenceLinks: string[] }
interface ReportPrizeNotReceivedRequest { note?: string | null; evidenceLinks?: string[] | null }
interface PrizeEvidenceLinks {
  paymentEvidenceLinks: string[];
  receiptEvidenceLinks: string[];
  disputeEvidenceLinks: string[];
}
interface RegistrationTimelineItemDto { step: string; occurredAtUtc: string; note: string | null }
interface RegistrationPrizeDto extends PrizeEvidenceLinks {
  status: string;
  awardId: string | null;
  title: string | null;
  rank: number | null;
  gender: string | null;
  amount: number | null;
  reward: string | null;
  bankName: string | null;
  bankAccountNumber: string | null;
  bankAccountHolder: string | null;
  notifiedAtUtc: string | null;
  bankUpdatedAtUtc: string | null;
  paidAtUtc: string | null;
  notReceivedAtUtc: string | null;
  receivedAtUtc: string | null;
  canSubmitBankAccount: boolean;
  canConfirmReceived: boolean;
  canReportNotReceived: boolean;
}
interface OrganizerPrizeAwardDto extends PrizeEvidenceLinks {
  id: string;
  registrationId: string;
  distanceId: string;
  distanceName: string;
  gender: string;
  rank: number;
  title: string;
  amount: number;
  reward: string | null;
  status: string;
  runnerName: string;
  bibNumber: string | null;
  email: string;
  phone: string;
  bankName: string | null;
  bankAccountNumber: string | null;
  bankAccountHolder: string | null;
  notifiedAtUtc: string;
  bankUpdatedAtUtc: string | null;
  paidAtUtc: string | null;
  notReceivedAtUtc: string | null;
  notReceivedCount: number;
  receivedAtUtc: string | null;
  canConfirmPaid: boolean;
}
interface OrganizerPrizeDistanceDto {
  distanceId: string;
  name: string;
  distanceKm: number;
  resultsPublished: boolean;
  resultsPublishedAtUtc: string | null;
  prizeCount: number;
}
interface OrganizerPrizeAwardsDto {
  items: OrganizerPrizeAwardDto[];
  distances: OrganizerPrizeDistanceDto[];
}
interface RegistrationDto {
  id: string;
  eventId: string;
  distanceId: string;
  userId: string;
  status: string;
  fullName: string;
  email: string;
  phone: string;
  dateOfBirth: string | null;
  gender: string | null;
  idNumber: string | null;
  heightCm: number | null;
  weightKg: number | null;
  bloodType: string | null;
  emergencyName: string | null;
  emergencyPhone: string | null;
  shirtType: string | null;
  shirtSize: string | null;
  shirtColor: string | null;
  medicalCodes: unknown | null;
  healthCertFileName: string | null;
  healthCertUrl: string | null;
  bibNumber: string | null;
  rejectionReason: string | null;
  ticketCode: string | null;
  qrPayload: unknown | null;
  eventName: string | null;
  distanceLabel: string | null;
  distanceKm: number | null;
  price: number | null;
  currency: string | null;
  pricePhaseKey: string | null;
  pricePhaseName: string | null;
  createdAtUtc: string;
  checkedInAtUtc: string | null;
  checkedInByUserId: string | null;
  finishedAtUtc: string | null;
  resultSeconds: number | null;
  raceStatus: string;
  slotHeldUntilUtc: string | null;
  startedAtUtc: string | null;
  startChipAtUtc: string | null;
  kitCollectedAtUtc: string | null;
  kitNotReceivedReportedAtUtc: string | null;
  canReportKitNotReceived: boolean;
  resultsPublished: boolean;
  timeline: RegistrationTimelineItemDto[] | null;
  prize: RegistrationPrizeDto | null;
  groupId: string | null;
  isProxy: boolean;
  bibName: string | null;
  eventCancelled: boolean;
  eventCancellationReason: string | null;
}
```

## 9. Cấu hình và giới hạn

Đặt `Storage__Provider=R2`, `Storage__R2__PrivateBucket=raceday-private` khác `Storage__R2__Bucket`. Dùng chung AccountId, AccessKeyId, SecretAccessKey, client S3 và cấu hình public hiện có. Cần quyền PUT, GET, DELETE private. Không fallback sang Local hay public. Kiểm tra riêng r2.dev, custom domains và Workers trong Cloudflare trước khi dùng chứng từ thật. GET S3 không ký bị chặn chưa chứng minh các đường khác đã đóng.

Áp dụng migration `20261222120000_AddPrizeEvidenceObjectKey` sau AddPrizeEvidenceFileUrl trước khi chạy code mới. Cột ObjectKey text nullable. Ảnh mới chỉ lưu metadata, digest, ObjectKey và FileUrl tương đối trong PostgreSQL. URL ký được tạo khi trả DTO. Nếu ghi DB lỗi, backend thử xóa object vừa tạo. Lỗi dọn dẹp hoặc upload chưa xác nhận có thể để lại object cần đối soát. Không có tác vụ tự dọn.

Ảnh legacy có FileUrl và ObjectKey null tiếp tục dùng prize_evidence_content. Ảnh public đã gắn tiếp tục trả URL cũ và vẫn công khai. Ảnh public chưa gắn cần upload lại. Kế hoạch riêng sau phê duyệt gồm copy sang private, kiểm tra lại SHA-256, cập nhật ObjectKey và FileUrl reference trong transaction, kiểm tra quyền xem rồi mới xóa bản public và xử lý cache CDN. Không có backfill trong lần này.
