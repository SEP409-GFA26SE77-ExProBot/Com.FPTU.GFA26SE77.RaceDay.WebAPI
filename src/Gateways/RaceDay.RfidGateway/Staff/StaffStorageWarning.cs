namespace RaceDay.RfidGateway.Staff;

/// <summary>
/// Lượt chỉ nằm trong RAM mất khi mất điện hoặc process bị kill. Cảnh báo đóng ứng dụng chỉ chạy khi process còn sống.
/// </summary>
public static class StaffStorageWarning
{
    public const string Pending =
        "Có lượt chưa ghi được xuống đĩa. Ứng dụng sẽ tự ghi lại, kể cả khi không đọc thêm thẻ. Chưa được coi là đã lưu. Kiểm tra dung lượng và quyền ghi thư mục RaceDay.";

    public const string RamOnly =
        Pending + " Nếu không ghi được, dữ liệu và trạng thái chặn chỉ còn trong bộ nhớ. Mất điện hoặc process bị kill sẽ mất chúng. Không gửi các lượt này.";

    public const string UnsavedBlock =
        "Trạng thái chặn chưa ghi xuống đĩa và chỉ còn trong bộ nhớ. Đóng ứng dụng, mất điện hoặc process bị kill có thể làm các lượt này bị gửi lại. Chưa được lưu. Bạn vẫn muốn đóng ứng dụng?";

    public const string Close =
        "Còn lượt chỉ nằm trong bộ nhớ. Nếu đóng ứng dụng, các lượt này sẽ mất. Mất điện hoặc process bị kill cũng mất các lượt chưa ghi xuống đĩa. Bạn vẫn muốn đóng ứng dụng?";

    public const string CloseBoth =
        "Còn lượt chỉ nằm trong bộ nhớ và trạng thái chặn chưa ghi xuống đĩa. Đóng ứng dụng, mất điện hoặc process bị kill sẽ mất lượt chưa ghi và có thể làm các lượt đã chặn bị gửi lại. Bạn vẫn muốn đóng ứng dụng?";

    public const string UnreadableHolds =
        "Không đọc được danh sách chặn của trạm. Hàng đợi đó tạm chưa được gửi. File chặn được giữ nguyên.";
}
