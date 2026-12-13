# RaceDay -- Hướng dẫn chi tiết API Mẫu áo, Size áo và Mẫu BIB

> Phạm vi: 3 API nghiệp vụ Apparel và API upload ảnh được mở rộng để
> nhận `purpose=shirt|bib`.
>
> **Lưu ý quan trọng:** Các JSON bên dưới là ví dụ request/response dựa
> trên DTO và route được cung cấp. Response upload thực tế, tên
> multipart field, status code và chi tiết validation phải đối chiếu
> Swagger/source code đang chạy. Không tự giả định tên field upload nếu
> Swagger chưa xác nhận.

------------------------------------------------------------------------

## 1. Danh sách endpoint

  --------------------------------------------------------------------------------------------------------------
  \#             Method         Endpoint                                          Ai sử dụng?     Dùng để làm
                                                                                                  gì?
  -------------- -------------- ------------------------------------------------- --------------- --------------
  1              `POST`         `/api/v1/event/organizer/uploads?purpose=shirt`   Organizer       Upload ảnh áo
                                                                                                  (mặt trước
                                                                                                  hoặc mặt sau)

  2              `POST`         `/api/v1/event/organizer/uploads?purpose=bib`     Organizer       Upload ảnh
                                                                                                  thiết kế BIB

  3              `GET`          `/api/v1/event/organizer/{eventId}/apparel`       Organizer       Lấy cấu hình
                                                                                                  apparel đã lưu

  4              `PUT`          `/api/v1/event/organizer/{eventId}/apparel`       Organizer       Ghi/thay thế
                                                                                                  cấu hình áo,
                                                                                                  size và BIB

  5              `GET`          `/api/v1/event/{eventId}/apparel`                 Runner/Public   Xem apparel
                                                                                                  của giải
                                                                                                  public
  --------------------------------------------------------------------------------------------------------------

Ba API nghiệp vụ là các endpoint số 3, 4, 5. Hai endpoint upload là cùng
một route upload hiện có, sử dụng query `purpose` khác nhau.

## 2. Quy trình gọi API đúng thứ tự

``` text
Organizer
   |
   |-- POST /organizer/uploads?purpose=shirt  (ảnh mặt trước)
   |-- POST /organizer/uploads?purpose=shirt  (ảnh mặt sau)
   |-- POST /organizer/uploads?purpose=bib    (ảnh BIB)
   |          |
   |          `-- Nhận URL ảnh từ response upload
   |
   |-- PUT /organizer/{eventId}/apparel
   |          |
   |          `-- Gửi JSON chứa các URL ảnh và bảng size
   |
   `-- GET /organizer/{eventId}/apparel
              |
              `-- Kiểm tra dữ liệu đã lưu

Runner
   |
   `-- GET /{eventId}/apparel
              |
              `-- Nhận URL ảnh, hiển thị ảnh và bảng size
```

## 3. Chuẩn bị chung

Thay các giá trị mẫu sau bằng thông tin môi trường thực tế:

  ----------------------------------------------------------------------------------------
  Placeholder             Ý nghĩa                 Ví dụ
  ----------------------- ----------------------- ----------------------------------------
  `<BASE_URL>`            Host backend            `https://localhost:7080`

  `<EVENT_ID>`            GUID của giải           `a1b2c3d4-e5f6-4789-8123-123456789abc`

  `<ACCESS_TOKEN>`        JWT của Organizer       Token đăng nhập hợp lệ
  ----------------------------------------------------------------------------------------

Với các API Organizer, gửi header:

``` http
Authorization: Bearer <ACCESS_TOKEN>
```

Với API PUT, thêm:

``` http
Content-Type: application/json
```

API Public GET thông thường không cần token nếu endpoint được cấu hình
anonymous.

------------------------------------------------------------------------

# PHẦN A -- UPLOAD ẢNH

## 4. Upload ảnh mẫu áo

**Method:** `POST`

**URL:**

``` http
POST <BASE_URL>/api/v1/event/organizer/uploads?purpose=shirt
```

**Mục đích:** Upload một ảnh áo lên storage. Gọi endpoint này riêng cho
từng file: - Một lần cho ảnh mặt trước. - Một lần cho ảnh mặt sau.

### 4.1. Input gửi lên

-   Header: `Authorization: Bearer <ACCESS_TOKEN>`.
-   Body: `multipart/form-data`.
-   Nội dung: file ảnh cần upload.
-   Query: `purpose=shirt`.

**Ví dụ cURL (tên field file cần xác nhận theo Swagger):**

``` bash
curl -X POST \
  "<BASE_URL>/api/v1/event/organizer/uploads?purpose=shirt" \
  -H "Authorization: Bearer <ACCESS_TOKEN>" \
  -F "<MULTIPART_FILE_FIELD>=@shirt-front.png"
```

Thay `<MULTIPART_FILE_FIELD>` bằng đúng tên field file hiển thị trong
Swagger của endpoint upload. Ví dụ, nếu Swagger hiển thị field `file`,
dùng `-F "file=@shirt-front.png"`.

Để upload mặt sau, gọi lại cùng endpoint:

``` bash
curl -X POST \
  "<BASE_URL>/api/v1/event/organizer/uploads?purpose=shirt" \
  -H "Authorization: Bearer <ACCESS_TOKEN>" \
  -F "<MULTIPART_FILE_FIELD>=@shirt-back.png"
```

### 4.2. Output mong đợi

Endpoint upload được mô tả là trả về thông tin file đã lưu (`stored`) và
URL file (`fileUrl` theo mô tả API). Hình dạng JSON chính xác cần xem
response schema trong Swagger.

Ví dụ minh họa nếu response có thuộc tính `fileUrl`:

``` json
{
  "fileUrl": "https://storage.example.com/event-apparel/shirt-front.png"
}
```

Lấy URL trả về để điền vào: - `shirt.imageUrl`: ảnh mặt trước. -
`shirt.backImageUrl`: ảnh mặt sau.

**Không tự gõ URL giả** vào PUT. Phải sử dụng URL thực tế do upload API
trả về.

## 5. Upload ảnh mẫu BIB

**Method:** `POST`

**URL:**

``` http
POST <BASE_URL>/api/v1/event/organizer/uploads?purpose=bib
```

**Input:** - Header: `Authorization: Bearer <ACCESS_TOKEN>`. - Body:
`multipart/form-data`. - File: ảnh thiết kế BIB. - Query: `purpose=bib`.

**Ví dụ cURL:**

``` bash
curl -X POST \
  "<BASE_URL>/api/v1/event/organizer/uploads?purpose=bib" \
  -H "Authorization: Bearer <ACCESS_TOKEN>" \
  -F "<MULTIPART_FILE_FIELD>=@race-bib.png"
```

Thay `<MULTIPART_FILE_FIELD>` bằng tên field thực tế trong Swagger.

**Output minh họa:**

``` json
{
  "fileUrl": "https://storage.example.com/event-apparel/race-bib.png"
}
```

Dùng URL nhận được làm `bib.imageUrl` trong API PUT.

### 5.1. Ghi nhớ khi upload

  Mục đích           Query             URL trả về dùng cho
  ------------------ ----------------- ----------------------
  Ảnh áo mặt trước   `purpose=shirt`   `shirt.imageUrl`
  Ảnh áo mặt sau     `purpose=shirt`   `shirt.backImageUrl`
  Ảnh BIB            `purpose=bib`     `bib.imageUrl`

Cả ba file đều upload qua cùng endpoint, chỉ khác file và mục đích lưu.
Theo đoạn code được cung cấp, `shirt` và `bib` được lưu vào folder
`event-apparel`.

------------------------------------------------------------------------

# PHẦN B -- API APPAREL CỦA ORGANIZER

## 6. API GET -- Organizer xem cấu hình apparel

**Method:** `GET`

**URL:**

``` http
GET <BASE_URL>/api/v1/event/organizer/<EVENT_ID>/apparel
```

**Input:**

-   Path: `eventId` -- GUID của giải.
-   Header: `Authorization: Bearer <ACCESS_TOKEN>`.
-   Không có request body.
-   Không có query parameter.

**Ví dụ cURL:**

``` bash
curl -X GET \
  "<BASE_URL>/api/v1/event/organizer/<EVENT_ID>/apparel" \
  -H "Authorization: Bearer <ACCESS_TOKEN>"
```

**Output JSON minh họa:**

``` json
{
  "shirt": {
    "name": "RaceDay Official Shirt",
    "description": "Áo chạy chính thức của giải",
    "imageUrl": "https://storage.example.com/event-apparel/shirt-front.png",
    "backImageUrl": "https://storage.example.com/event-apparel/shirt-back.png",
    "availableSizes": [
      {
        "size": "S",
        "chestWidth": 46,
        "shirtLength": 65,
        "sleeveLength": 19
      },
      {
        "size": "M",
        "chestWidth": 49,
        "shirtLength": 68,
        "sleeveLength": 20
      }
    ]
  },
  "bib": {
    "name": "RaceDay BIB",
    "description": "Mẫu BIB chính thức",
    "imageUrl": "https://storage.example.com/event-apparel/race-bib.png"
  }
}
```

**Khi nào dùng?** - Khi Organizer mở trang quản lý mẫu áo/BIB. - Khi cần
tải cấu hình hiện tại lên form để chỉnh sửa. - Sau khi PUT thành công,
gọi GET để kiểm tra dữ liệu đã được lưu.

> Đây là JSON minh họa theo các DTO được cung cấp. Tên field và wrapper
> thực tế cần khớp với `EventApparelDto` và query handler.

## 7. API PUT -- Organizer lưu/thay thế cấu hình apparel

**Method:** `PUT`

**URL:**

``` http
PUT <BASE_URL>/api/v1/event/organizer/<EVENT_ID>/apparel
```

**Input:** - Path: `eventId` -- GUID của giải. - Header:
`Authorization: Bearer <ACCESS_TOKEN>`. - Header:
`Content-Type: application/json`. - Body: JSON gồm hai thuộc tính
`shirt` và `bib`.

### 7.1. Request body đầy đủ

``` json
{
  "shirt": {
    "name": "RaceDay Official Shirt",
    "description": "Áo chạy chính thức của giải",
    "imageUrl": "https://storage.example.com/event-apparel/shirt-front.png",
    "backImageUrl": "https://storage.example.com/event-apparel/shirt-back.png",
    "availableSizes": [
      {
        "size": "S",
        "chestWidth": 46,
        "shirtLength": 65,
        "sleeveLength": 19
      },
      {
        "size": "M",
        "chestWidth": 49,
        "shirtLength": 68,
        "sleeveLength": 20
      },
      {
        "size": "L",
        "chestWidth": 52,
        "shirtLength": 71,
        "sleeveLength": 21
      },
      {
        "size": "XL",
        "chestWidth": 55,
        "shirtLength": 74,
        "sleeveLength": 22
      }
    ]
  },
  "bib": {
    "name": "RaceDay BIB",
    "description": "Mẫu BIB dành cho vận động viên",
    "imageUrl": "https://storage.example.com/event-apparel/race-bib.png"
  }
}
```

### 7.2. Giải thích từng field

**`shirt` -- thông tin mẫu áo**

  ---------------------------------------------------------------------------------
  Field              Kiểu dữ liệu      Ý nghĩa           Ví dụ
  ------------------ ----------------- ----------------- --------------------------
  `name`             string            Tên mẫu áo        `RaceDay Official Shirt`

  `description`      string hoặc null  Mô tả áo          `Áo chạy chính thức`

  `imageUrl`         string hoặc null  URL ảnh mặt trước URL nhận từ upload

  `backImageUrl`     string hoặc null  URL ảnh mặt sau   URL nhận từ upload

  `availableSizes`   array hoặc null   Danh sách size áo `[S, M, L, XL]`
  ---------------------------------------------------------------------------------

**Mỗi phần tử `availableSizes`:**

  Field            Kiểu      Đơn vị   Ý nghĩa
  ---------------- --------- -------- --------------------------
  `size`           string    --       Tên size, ví dụ S/M/L/XL
  `chestWidth`     decimal   cm       Chiều rộng ngực áo
  `shirtLength`    decimal   cm       Chiều dài áo
  `sleeveLength`   decimal   cm       Chiều dài tay áo

**`bib` -- thông tin mẫu BIB**

  ----------------------------------------------------------------------------
  Field             Kiểu dữ liệu      Ý nghĩa           Ví dụ
  ----------------- ----------------- ----------------- ----------------------
  `name`            string            Tên mẫu BIB       `RaceDay BIB`

  `description`     string hoặc null  Mô tả thiết kế    `Mẫu BIB chính thức`

  `imageUrl`        string hoặc null  URL ảnh BIB       URL nhận từ upload
  ----------------------------------------------------------------------------

### 7.3. Ví dụ cURL

``` bash
curl -X PUT \
  "<BASE_URL>/api/v1/event/organizer/<EVENT_ID>/apparel" \
  -H "Authorization: Bearer <ACCESS_TOKEN>" \
  -H "Content-Type: application/json" \
  -d '{
    "shirt": {
      "name": "RaceDay Official Shirt",
      "description": "Áo chạy chính thức của giải",
      "imageUrl": "https://storage.example.com/event-apparel/shirt-front.png",
      "backImageUrl": "https://storage.example.com/event-apparel/shirt-back.png",
      "availableSizes": [
        {
          "size": "M",
          "chestWidth": 49,
          "shirtLength": 68,
          "sleeveLength": 20
        }
      ]
    },
    "bib": {
      "name": "RaceDay BIB",
      "description": "Mẫu BIB chính thức",
      "imageUrl": "https://storage.example.com/event-apparel/race-bib.png"
    }
  }'
```

### 7.4. Output JSON

Theo route, endpoint trả về `EventApparelDto`:

``` csharp
Results.Ok(await mediator.Send(
    new ReplaceEventApparelCommand(eventId, body.Shirt, body.Bib), ct))
```

Vì vậy response dự kiến chứa cấu hình apparel sau khi xử lý. Ví dụ minh
họa:

``` json
{
  "shirt": {
    "name": "RaceDay Official Shirt",
    "description": "Áo chạy chính thức của giải",
    "imageUrl": "https://storage.example.com/event-apparel/shirt-front.png",
    "backImageUrl": "https://storage.example.com/event-apparel/shirt-back.png",
    "availableSizes": [
      {
        "size": "M",
        "chestWidth": 49,
        "shirtLength": 68,
        "sleeveLength": 20
      }
    ]
  },
  "bib": {
    "name": "RaceDay BIB",
    "description": "Mẫu BIB chính thức",
    "imageUrl": "https://storage.example.com/event-apparel/race-bib.png"
  }
}
```

Response chính xác phải đối chiếu `EventApparelDto` và handler. Không
nên coi ví dụ trên là response schema đã được xác nhận nếu chưa kiểm tra
Swagger.

### 7.5. Lưu ý khi cập nhật

-   Tên command là `ReplaceEventApparelCommand`, do đó hãy coi PUT là
    thao tác thay thế cấu hình, không phải cập nhật từng field độc lập.
-   Khi sửa riêng mô tả áo, nên GET cấu hình hiện tại, giữ lại URL ảnh
    và danh sách size, sau đó PUT lại toàn bộ cấu hình mong muốn.
-   DTO cho phép `shirt` và `bib` nullable. Cần xem command handler để
    biết gửi `null` sẽ xóa cấu hình, giữ nguyên hay lưu null.
-   `SetApparelJson()` gọi `EnsureEditable()`. Giải phải ở trạng thái
    được phép chỉnh sửa theo quy tắc domain.
-   Cần có kiểm tra quyền Organizer sở hữu/quản lý `eventId` trong
    handler hoặc pipeline.

------------------------------------------------------------------------

# PHẦN C -- API PUBLIC CHO RUNNER

## 8. API GET -- Runner xem mẫu áo, size và BIB

**Method:** `GET`

**URL:**

``` http
GET <BASE_URL>/api/v1/event/<EVENT_ID>/apparel
```

**Input:** - Path: `eventId` -- GUID của giải. - Không có request
body. - Không có query parameter. - Nếu endpoint được cấu hình
public/anonymous thì không cần Authorization header.

**Ví dụ cURL:**

``` bash
curl -X GET \
  "<BASE_URL>/api/v1/event/<EVENT_ID>/apparel"
```

**Output JSON minh họa:**

``` json
{
  "shirt": {
    "name": "RaceDay Official Shirt",
    "description": "Áo chạy chính thức của giải",
    "imageUrl": "https://storage.example.com/event-apparel/shirt-front.png",
    "backImageUrl": "https://storage.example.com/event-apparel/shirt-back.png",
    "availableSizes": [
      {
        "size": "S",
        "chestWidth": 46,
        "shirtLength": 65,
        "sleeveLength": 19
      },
      {
        "size": "M",
        "chestWidth": 49,
        "shirtLength": 68,
        "sleeveLength": 20
      }
    ]
  },
  "bib": {
    "name": "RaceDay BIB",
    "description": "Mẫu BIB chính thức",
    "imageUrl": "https://storage.example.com/event-apparel/race-bib.png"
  }
}
```

**Frontend dùng response như sau:**

  JSON field               Frontend hiển thị
  ------------------------ -------------------
  `shirt.name`             Tên mẫu áo
  `shirt.description`      Mô tả áo
  `shirt.imageUrl`         Ảnh mặt trước áo
  `shirt.backImageUrl`     Ảnh mặt sau áo
  `shirt.availableSizes`   Bảng size áo
  `bib.name`               Tên mẫu BIB
  `bib.description`        Mô tả BIB
  `bib.imageUrl`           Ảnh mẫu BIB

Ví dụ hiển thị ảnh trong React/Next.js:

``` tsx
{apparel?.shirt?.imageUrl && (
  <img
    src={apparel.shirt.imageUrl}
    alt="Mẫu áo - mặt trước"
  />
)}

{apparel?.shirt?.backImageUrl && (
  <img
    src={apparel.shirt.backImageUrl}
    alt="Mẫu áo - mặt sau"
  />
)}

{apparel?.bib?.imageUrl && (
  <img
    src={apparel.bib.imageUrl}
    alt="Mẫu BIB"
  />
)}
```

Nếu dự án dùng `next/image`, cần cấu hình domain/remotePatterns cho host
storage tương ứng.

**Điều kiện để ảnh hiển thị:** 1. URL ảnh được lưu chính xác trong
`ApparelJson`. 2. Storage cho phép trình duyệt Runner truy cập ảnh
(public URL hoặc cơ chế cấp quyền phù hợp). 3. Backend trả URL trong
public DTO. 4. Frontend dùng đúng URL và cấu hình domain ảnh nếu dùng
`next/image`.

------------------------------------------------------------------------

# PHẦN D -- KIỂM THỬ TỪ ĐẦU ĐẾN CUỐI

## 9. Test theo thứ tự

### Bước 1: Upload ảnh mặt trước

Gọi:

``` http
POST /api/v1/event/organizer/uploads?purpose=shirt
```

Chọn file `shirt-front.png` trong multipart form-data. Lưu URL trả về
thành `frontUrl`.

### Bước 2: Upload ảnh mặt sau

Gọi lại:

``` http
POST /api/v1/event/organizer/uploads?purpose=shirt
```

Chọn file `shirt-back.png`. Lưu URL trả về thành `backUrl`.

### Bước 3: Upload ảnh BIB

Gọi:

``` http
POST /api/v1/event/organizer/uploads?purpose=bib
```

Chọn file `race-bib.png`. Lưu URL trả về thành `bibUrl`.

### Bước 4: PUT cấu hình

Gọi:

``` http
PUT /api/v1/event/organizer/<EVENT_ID>/apparel
```

Dùng `frontUrl`, `backUrl`, `bibUrl` vừa nhận được trong JSON request.

### Bước 5: GET kiểm tra bằng Organizer

Gọi:

``` http
GET /api/v1/event/organizer/<EVENT_ID>/apparel
```

Đối chiếu tên áo, URL ảnh, danh sách size và thông tin BIB.

### Bước 6: GET kiểm tra bằng Runner

Với giải đã public, gọi:

``` http
GET /api/v1/event/<EVENT_ID>/apparel
```

Mở trực tiếp `imageUrl`, `backImageUrl`, `bib.imageUrl` trên trình duyệt
để xác nhận ảnh truy cập được.

## 10. Checklist nghiệm thu

-   [ ] Upload ảnh áo mặt trước thành công.
-   [ ] Upload ảnh áo mặt sau thành công.
-   [ ] Upload ảnh BIB thành công.
-   [ ] Upload response trả URL ảnh hợp lệ.
-   [ ] PUT lưu đúng các URL vừa upload.
-   [ ] PUT lưu đúng các thông số size.
-   [ ] GET Organizer trả lại đúng dữ liệu đã lưu.
-   [ ] GET Public trả dữ liệu cho giải đã public.
-   [ ] Runner mở được ảnh mặt trước, mặt sau và BIB.
-   [ ] Người không có quyền Organizer không thể PUT cấu hình.
-   [ ] Giải chưa public không làm lộ dữ liệu apparel qua public
    endpoint.
-   [ ] Cập nhật một phần thông tin không vô tình làm mất dữ liệu khác.

## 11. Những phần chưa thuộc 3 API Apparel

Các API trên chỉ phục vụ upload ảnh, cấu hình và xem mẫu áo/BIB. Chúng
**không tự động** thực hiện: - Runner chọn size áo khi đăng ký. - Lưu
size đã chọn vào Registration. - Trừ tồn kho theo size. - Giới hạn số
lượng áo theo size. - Runner chọn nhiều mẫu áo hoặc nhiều mẫu BIB cho
từng cự ly.

Muốn có các nghiệp vụ đó cần bổ sung field/validation và luồng
Registration riêng.

## 12. Phân biệt thiết kế BIB với dải số BIB

  -----------------------------------------------------------------------------------------
  Nội dung                            Endpoint
  ----------------------------------- -----------------------------------------------------
  Ảnh và thông tin thiết kế BIB       `PUT /api/v1/event/organizer/{eventId}/apparel`

  Cấu hình dải số BIB theo cự ly      `PUT /api/v1/event/organizer/{eventId}/bib-configs`
  -----------------------------------------------------------------------------------------

Hai chức năng độc lập, không thay thế cho nhau.
