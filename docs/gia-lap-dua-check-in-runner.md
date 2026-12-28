# Giả lập đua cho organizer: mở check-in VĐV và chốt DNS khi tạo lượt

## Hành vi cần giao

Organizer mở tab **Giả lập đua** và thấy **Mở check-in VĐV** ngay tại màn hình chuẩn bị, bên cạnh **Tạo lượt**. Bấm nút mở khung giờ để staff của giải check-in runner bằng luồng quét hiện có. Organizer có thể đợi staff làm xong rồi mới tạo lượt cho cự ly đã chọn. Việc mở tab, mở khung giờ, tạo lượt và xuất phát là bốn thao tác độc lập.

**Mốc chốt là lúc backend tạo thành công lượt mới.** Ví dụ, A và B cùng có BIB và đủ điều kiện giả lập. Staff đã check-in A trước khi tạo lượt. Ngay ở màn hình sẵn sàng, A được chạy, B hiện **“DNS · Chưa check-in khi tạo lượt”**. Nếu B check-in trong khoảng từ Tạo lượt đến Xuất phát, B vẫn DNS ở lượt này. Khi tạo **lượt mới**, hệ thống xét lại dữ liệu hiện tại. DNS ở đây là *Did Not Start* (không xuất phát) của lượt giả lập.

## Những phần đã có trong repo

| Vị trí | Hành vi hiện tại và hệ quả |
| --- | --- |
| UserWeb — `src/components/organizer/race-map/RaceSimulator.tsx`, `src/api/simulation.ts` | Bên ngoài có **Xuất phát = bây giờ**. Bên trong lượt có **Mở check-in** gọi `simulation/open-check-in` cho nhân sự. Khi tạo lượt, web chỉ gửi `runnerCount`, do đó backend chọn `Standard`. |
| WebAPI — `EventModule.cs`, `StartSimulationNowCommand.cs`, `RaceEvent.RescheduleDistanceStart` | Hai thao tác giờ sẵn có đặt lại ngày giải và giờ xuất phát cự ly theo giờ Việt Nam, tính lại giờ xuất phát sớm nhất và đóng đăng ký nếu đang mở. Nút nhân sự dùng giờ hiện tại + 60 phút. Chuyển riêng nút này ra ngoài không bảo đảm staff quét được runner. |
| WebAPI — `CheckInCommands.cs`, `KitPickupPolicy.cs`, `RaceEvent.SetKitPickup` | Khi ghi check-in VĐV lần đầu, backend kiểm tra giờ quét có nằm trong khung nhận kit của **cả giải**. Khung cấu hình riêng được ưu tiên. Nếu dùng mặc định và giải có giờ xuất phát, khung mở trước giờ xuất phát sớm nhất 3 giờ và đóng khi xuất phát. Ngoài khung trả `KIT_OUTSIDE_WINDOW`. |
| WebAPI — `SimulationEligibility.cs`, `SimulationDemoAdapters.cs`, `SimulationFieldSource.cs` | Có sẵn danh sách đủ điều kiện theo giải/cự ly, danh sách hiển thị và trạng thái hiện diện của từng đăng ký. Dùng quy tắc hiện diện hiện có cho vé cá nhân/vé nhóm. Chỉ nhận kit hộ hoặc mới quét offline mà chưa đồng bộ thành công không đủ để tính runner đã có mặt. |
| WebAPI — `SimulationSessionBook.cs`, `SimulationDualModeTests.cs` | `CheckInOnly` hiện đọc lại attendance khi **Start**, rồi đánh dấu người vắng là DNS. Test hiện tại chủ động cho người check-in giữa Ready và Start được chạy. Chỉ truyền `mode: "CheckInOnly"` từ web sẽ sai mốc yêu cầu. |

## Hướng triển khai

### 1. Mở đúng khung giờ cho staff

- Đề xuất nút thay đổi **giờ check-in VĐV** của giải. Giữ thao tác đổi giờ xuất phát độc lập để organizer vẫn dùng được khi cần. Khung nhận kit dùng chung cho các cự ly và có tác dụng thật với staff, nên trên UI ghi rõ tên giải, phạm vi toàn giải và giờ đóng theo giờ Việt Nam.
- Đề xuất dùng **60 phút** cho một lần mở nếu hiện chưa có khung đang hoạt động. Đây là thời lượng đề xuất cho demo. Nếu đã có khung xác định đang mở, hiển thị giờ đóng hiện tại và tái sử dụng. Khi cần thay khung đã cấu hình, cho organizer thấy khung cũ và khung mới trước khi áp dụng. Giữ nguyên địa điểm nhận kit.
- Tái sử dụng chính sách và dữ liệu của chức năng giờ nhận kit (`KitPickupQueries.cs`, `src/api/kit-pickup.ts`). Phương án cho nút “ngay bây giờ” là một action mô phỏng của chủ giải lấy giờ từ `TimeProvider` phía server, đổi qua `RaceLocalTime`, gọi `SetKitPickup` và trả về khung hiệu lực sau khi lưu. Áp dụng kiểm tra chủ giải, cờ bật simulation và trạng thái giải như các luồng tương ứng. Tránh đặt nối tiếp giờ xuất phát rồi giờ kit bằng hai request. Ca này chỉ cần cập nhật một khung giờ.
- Sau khi thành công, hiển thị “Staff có thể check-in VĐV đến …”. Staff dùng màn check-in runner hiện có. Giữ quy tắc QR/BIB/CCCD, xác nhận hiện diện vé nhóm và đồng bộ offline. Nếu thay đổi giờ thất bại, hiển thị lỗi backend.

### 2. Chốt người được chạy ở backend

- Áp dụng cho lượt mới từ tab organizer. Để tương thích với client đang dùng `Standard` và `CheckInOnly` chốt lúc Start, đề xuất bổ sung mode rõ nghĩa, ví dụ `CheckInAtCreation`. Dùng lại nhánh xử lý roster/DNS của `CheckInOnly`; khác biệt là **thời điểm chốt**. Kiểm tra mọi nhánh so sánh mode trong preview, select, participant, bộ đếm và snapshot.
- Backend đọc trạng thái hiện diện đã lưu cho các BIB của cự ly khi tạo lượt. Preview chỉ để tham khảo. Với người đủ điều kiện cơ bản, đã check-in thì được chạy, vắng thì đánh dấu DNS tự động ngay khi khởi tạo engine, trước khi trả snapshot `Ready` hoặc phát SignalR. Nếu truy vấn thất bại hoặc thiếu trạng thái của BIB cần chốt, báo lỗi để thử lại; không suy diễn cả danh sách vắng. Nếu cự ly đã có lượt thì trả đúng lượt cũ như hiện tại, kể cả khi bấm lại hoặc hai yêu cầu tạo đến cùng lúc.
- Người có kết quả, có quyết định chính thức hoặc bị loại bởi quy tắc hiện tại vẫn có lý do riêng, không đổi họ thành DNS vì thiếu check-in. Giữ những người DNS của lượt trong roster để organizer thấy BIB, tên và lý do. Họ đứng ở 0 km, không có split, không vào xếp hạng, không xuất phát khi bấm Start. Chặn cả API thao tác có thể đưa họ quay lại đường chạy. Giữ các kiểm tra chống ghi đè dữ liệu thi đấu thật.
- Start, Pause/Resume, tải lại trang hoặc kết nối lại đều dùng danh sách đã chốt. Đề xuất **Reset** phát lại cùng danh sách và quyết định DNS đã chốt, còn **Lượt mới** đọc lại attendance. Khi tất cả VĐV hợp lệ đều vắng, vẫn cho tạo lượt để xem lý do của từng người. Giữ luồng hoàn tất ngay khi bấm Start với 0 người chạy. Phân biệt với cự ly hoàn toàn không có đăng ký đủ điều kiện để lập lượt.
- Tạo lượt chỉ đặt DNS trong phiên giả lập. Giữ bước **Ghi kết quả** riêng sau khi lượt kết thúc và giữ kiểm tra check-in muộn trong `EfSimulationStatusWriter.cs`. Ví dụ B check-in sau khi tạo lượt thì vẫn DNS trong lượt, nhưng lúc ghi chính thức, backend bỏ qua DNS tự động của B và trả lý do. Cập nhật thông báo/lý do của mode mới để ghi đúng mốc “khi tạo lượt”.

### 3. Hiển thị trên UserWeb

- `RaceSimulator.tsx` và `src/api/simulation.ts`: truyền cùng mode cho preview, create và new run. Với lượt đã tồn tại, dùng mode thực tế trong snapshot. Màn chuẩn bị nên hiển thị số được chạy, số dự kiến DNS và số bị loại vì lý do khác. Roster sau khi tạo lấy từ phản hồi server. Trong mode xét toàn bộ BIB hợp lệ của cự ly, ẩn bộ chọn số lượng VĐV để tránh chọn 6 nhưng backend xét tất cả.
- Ngay sau **Tạo lượt**, hiển thị BIB, tên, trạng thái và lý do bằng chữ. Dùng `automaticDns` để phân biệt DNS do chưa check-in với DNS thủ công. Với dòng chỉ đọc dùng `exclusionReason`. Backend đã có `GET /api/v1/simulation/runs/{runId}/participants` phân trang. Người DNS vẫn tra được trong danh sách, còn bản đồ và bảng xếp hạng chỉ thể hiện người tham gia phù hợp.
- Với người được chạy, giữ luồng đang dùng gồm xuất phát, cập nhật vị trí, checkpoint, điều khiển tốc độ, xếp hạng và ghi kết quả. Phạm vi triển khai chính là WebAPI và UserWeb. StaffMobile là nơi kiểm thử thao tác quét hiện có.

## Kiểm thử nghiệm thu

| Thao tác | Kết quả mong đợi |
| --- | --- |
| Organizer vào tab khi chưa có lượt. Mở khung cho giải có giờ kit tùy chỉnh đang đóng, rồi staff thực hiện check-in lần đầu cho A. | Thấy nút trước Tạo lượt. Giờ hiển thị khớp giờ hiệu lực backend và staff ghi check-in thành công. Kiểm tra thêm giải dùng khung mặc định, giải nhiều cự ly và khung đi qua nửa đêm giờ Việt Nam. |
| Người ngoài giải gọi action mở khung, hoặc simulation bị tắt. | Backend từ chối, lịch giải và khung kit không thay đổi. |
| A đã check-in, B chưa check-in, C đã có kết quả chính thức. Bấm Tạo lượt rồi tải lại. | Ngay ở Ready thấy A được chạy, B DNS kèm lý do, C giữ nguyên kết quả/lý do riêng. Chưa ghi DNS vào đăng ký chính thức. |
| B check-in thành công sau Create nhưng trước Start. Bấm Start, sau đó ghi kết quả. | Chỉ A chạy và có split/xếp hạng. B vẫn DNS trong lượt, backend bỏ qua ghi DNS chính thức cho B vì đã check-in muộn. |
| Reset cùng lượt, tạo lượt mới, hoặc hai lần bấm tạo sát nhau. | Reset giữ lần chốt, lượt mới xét lại B nếu còn đủ điều kiện. Hai lần bấm tạo khi đã có lượt trả cùng roster. |
| Tất cả vắng, lỗi tải attendance, hoặc vé nhóm chỉ mới nhận kit hộ. | Tất cả vắng vẫn xem được từng DNS và lý do. Lỗi tải không tạo lượt sai. Với vé nhóm chỉ người được xác nhận có mặt mới chạy. |

Mở rộng các test hành vi trong `tests/RaceDay.Modules.Simulation.UnitTests/SimulationDualModeTests.cs`, các test check-in và commit hiện có của Event. Giữ test của hai mode cũ. Chạy các test bị tác động, kiểm tra TypeScript/build của UserWeb và thử trọn luồng bằng tài khoản organizer + staff trên giải demo. Tiêu chí cuối là nhìn thấy lý do DNS ngay ở **Tạo lượt** và người đã check-in chạy đến đích theo luồng cũ.
