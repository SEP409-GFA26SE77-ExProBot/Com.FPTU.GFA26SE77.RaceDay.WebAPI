# RaceDay | Minh chứng chuyển khoản giải thưởng

## Phạm vi và bảo mật

**Ảnh mới được lưu công khai trên Cloudflare R2.** Bất kỳ ai có URL đều có thể xem ảnh mà không cần JWT, kể cả trước khi xác nhận giải. URL không có ticket hay thời hạn 5 phút. Chỉ dùng ảnh giả lập hoặc đã che dữ liệu nhạy cảm khi thử nghiệm. Chưa đưa chứng từ thật lên R2 trước khi team chấp thuận chính sách bảo mật.

| API (prefix /api/v1/event) | Thay đổi |
|---|---|
| POST /organizer/uploads?purpose=prize-payment | Multipart như cũ, fileUrl là URL public |
| POST /uploads?purpose=prize-receipt và POST /uploads?purpose=prize-dispute | Multipart như cũ, fileUrl là URL public |
| POST /organizer/{eventId}/prize-awards/{awardId}/confirm-paid | Gửi URL upload nguyên văn trong evidenceLinks |
| POST /registrations/{registrationId}/prize/received và POST /registrations/{registrationId}/prize/not-received | Gửi URL ảnh mới, khiếu nại cho phép bỏ ảnh |
| GET /prize-evidence/{id}?ticket={ticket} | Giữ lại để xem ảnh cũ trong PostgreSQL |
| GET /organizer/{eventId}/prize-awards, GET /registrations/mine, GET /registrations/{registrationId}, PUT /registrations/{registrationId}/prize/bank-account | Giữ schema, mỗi phần tử của ba mảng ảnh có thể là URL public hoặc đường dẫn cũ có ticket |

## Tích hợp UserWeb

- Trong `src/lib/prize-evidence.ts`, cập nhật `isUploadPath` để nhận URL HTTPS có origin và prefix trùng cấu hình public của team, thư mục `prize-evidence/`. Giữ nhận diện đường dẫn có ticket cho ảnh cũ. Phân biệt hai loại theo từng ảnh trong cùng DTO.
- Trong `src/api/prize-evidence.ts`, giữ multipart và gửi lại nguyên giá trị `stored.fileUrl` khi xác nhận. Xóa lựa chọn upload đã lưu theo format cũ và yêu cầu upload lại nếu chưa xác nhận.
- Trong `PrizeEvidenceGallery.tsx`, dùng trực tiếp URL public làm src. Chỉ gọi API có Bearer và refresh ticket khi 403 cho ảnh cũ. Không gửi JWT tới domain R2. Thông báo khi upload lỗi 503 và cho phép thử lại.
- Giữ field DTO, hiển thị cảnh báo công khai trước khi upload. Domain `cdn.example` trong ví dụ là minh họa, thay bằng cấu hình theo môi trường.

Các endpoint WebAPI tính từ origin API. Gửi `Authorization: Bearer <accessToken>` theo policy `PublicUser`. Chủ giải hoặc Admin thao tác phía BTC. Chỉ chủ registration đồng thời là người trúng giải thao tác phía Runner. Các ID là UUID. Không thêm phân trang hoặc bộ lọc cho các GET.

Hai POST xác nhận bắt buộc body JSON có `evidenceLinks`. Mỗi bên upload riêng từ 1 đến 5 ảnh, mỗi request upload đúng một file. Dùng nguyên `fileUrl` tuyệt đối do upload trả về. Không gắn host, query hoặc ticket vào giá trị gửi xác nhận. Không dùng `fileName` thay cho `fileUrl`.

1. BTC lấy `items[].id` làm `awardId` từ danh sách trao thưởng. Khi `canConfirmPaid` là true, BTC chuyển khoản bên ngoài hệ thống, upload biên lai rồi gọi confirm-paid. API không chuyển tiền tự động.
2. Runner lấy `id` của vé làm `registrationId`. Khi trạng thái `paid`, xem ảnh BTC, upload ảnh nhận tiền và gọi received. Nếu chưa nhận, dùng not-received với ảnh tùy chọn.
3. Khi BTC chuyển lại từ `not_received`, upload ảnh mới. Hash SHA-256 chặn dùng lại cùng nội dung đã gắn vào award. Chỉ ảnh lần hiện tại xuất hiện trong DTO. Database giữ lịch sử metadata, R2 giữ nội dung từng lần. Nếu nhận HTTP 409, tải lại trạng thái và ảnh trước khi thao tác tiếp.
4. `paid` có trước migration có thể thiếu ảnh BTC. Runner vẫn phải gửi ảnh nhận. Giải chỉ có hiện vật tiếp tục tự hoàn thành. Khi chưa công bố, `prize` có thể null. Khi không trúng, `status` có thể là `not_eligible`. Ba mảng ảnh luôn là [] nếu không có ảnh trên DTO giải thưởng.

Các mẫu JSON 200 bên dưới lấy từ StoredFile và DTO serialize với JSON web trong integration test, dữ liệu là fixture. URL và tên file là ví dụ. Không có wrapper `data`. Hai nhánh received và not-received là lựa chọn loại trừ nhau.

## 1. Upload

Client gửi multipart tới WebAPI. Sau khi kiểm tra quyền, trạng thái và định dạng ảnh, backend tính SHA-256 và gọi `IFileStorage.UploadAsync` với folder `prize-evidence`. Storage tạo key từ thời gian, GUID ngẫu nhiên và đuôi file. Backend lưu metadata và FileUrl sau khi upload thành công, trả trực tiếp StoredFile.

Khi xác nhận, WebAPI đối chiếu chính xác từng URL với metadata đã lưu, kiểm tra uploader, award, purpose, attempt và trạng thái đính kèm. Cấm gửi trùng URL hoặc dùng lại nội dung đã gắn vào award theo SHA-256. URL không đăng ký bị từ chối kể cả khi đúng domain. Backend không tải URL do client gửi.

`POST /api/v1/event/organizer/uploads?purpose=prize-payment` — multipart/form-data gồm `file` và `awardId`. Chỉ giải có tiền, trạng thái `notified` hoặc `not_received`. HTTP 200 StoredFile

```json
{
  "fileName": "proof.png",
  "fileUrl": "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png",
  "contentType": "image/png",
  "sizeBytes": 68
}
```

`POST /api/v1/event/uploads?purpose=prize-receipt` hoặc `POST /api/v1/event/uploads?purpose=prize-dispute` — multipart/form-data gồm `file` và `registrationId`. Chỉ trạng thái `paid`. HTTP 200 StoredFile, cùng schema cho hai purpose

```json
{
  "fileName": "receipt.webp",
  "fileUrl": "https://cdn.example/prize-evidence/20261221093000-568f28e089364ed9b8fa565edea5ff8a.webp",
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
    "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png"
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
    "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png"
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
    "https://cdn.example/prize-evidence/20261221093000-568f28e089364ed9b8fa565edea5ff8a.webp"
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
    "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png"
  ],
  "receiptEvidenceLinks": [
    "https://cdn.example/prize-evidence/20261221093000-568f28e089364ed9b8fa565edea5ff8a.webp"
  ],
  "disputeEvidenceLinks": []
}
```

## 4. Runner báo chưa nhận

`POST /api/v1/event/registrations/{registrationId}/prize/not-received`. Body JSON tùy chọn. `note` tối đa 500 ký tự, `evidenceLinks` tối đa 5 phần tử gồm fileUrl prize-dispute và/hoặc URL trang kết quả. URL HTTP(S) có segment results, result, leaderboard hoặc ket-qua và path không có đuôi file được lưu dưới dạng tham chiếu Report/Complaint. Backend không truy cập URL đó. Ảnh public được liên kết theo award và lần chuyển, nội dung báo cáo ghi mã giải thưởng và lần chuyển nếu có ảnh. Không đưa ticket vào Report/Complaint.

```json
{
  "note": "Chưa nhận tiền",
  "evidenceLinks": [
    "https://cdn.example/prize-evidence/20261221093900-1311468c802d4944b324a1ad9af2c960.jpg"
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
    "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png"
  ],
  "receiptEvidenceLinks": [],
  "disputeEvidenceLinks": ["https://cdn.example/prize-evidence/20261221093900-1311468c802d4944b324a1ad9af2c960.jpg"]
}
```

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
        "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png"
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
      "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png"
    ],
    "receiptEvidenceLinks": [
      "https://cdn.example/prize-evidence/20261221093000-568f28e089364ed9b8fa565edea5ff8a.webp"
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
        "https://cdn.example/prize-evidence/20261221093000-c0c323583eee43a49eeb32297d9f8df8.png"
      ],
      "receiptEvidenceLinks": [
        "https://cdn.example/prize-evidence/20261221093000-568f28e089364ed9b8fa565edea5ff8a.webp"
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

Với URL public đã kiểm tra origin và prefix, hiển thị trực tiếp qua `<img src={fileUrl} alt="Minh chứng" referrerPolicy="no-referrer" />`. Không dùng Axios có interceptor gắn JWT cho request này.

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
| 503 | EVIDENCE_STORAGE_UNAVAILABLE khi storage báo lỗi upload |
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

Dùng cấu hình R2 hiện có của team với `Storage__Provider=R2`, `Storage__R2__Bucket`, `Storage__PublicBaseUrl` và thông tin xác thực backend hiện có. Không cần bucket hoặc biến cấu hình mới. Provider Local vẫn dùng cơ chế local của team nếu được chọn.

Migration `20261221090052_AddPrizeEvidenceFileUrl` thêm cột text nullable `FileUrl` và unique index trong `event.prize_evidence`. Những dòng cũ có FileUrl null tiếp tục dùng `event.prize_evidence_content`. Không chuyển ảnh cũ lên R2. Không xóa bảng hoặc dữ liệu cũ. Ảnh mới chỉ ghi metadata, URL và SHA-256 trong database.

Interface chung chỉ hỗ trợ upload. Xác nhận dựa trên kết quả upload và metadata, không kiểm tra lại object đã bị xóa hoặc thay đổi trên R2. Nếu cần xác minh lại, team cần phê duyệt cơ chế đọc object theo key tin cậy. Nếu lưu metadata thất bại sau upload, có thể còn object công khai. Đối soát log `Reconcile prize evidence` với FileUrl trong database trước khi dọn thủ công. Không tự động xóa object.
