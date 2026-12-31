namespace RaceDay.Modules.Iam.Contracts.Profiles;

/// <summary>Các mục hồ sơ phải có trước khi đăng ký giải. Tên trùng với trường trong GET /iam/me.</summary>
public static class ProfileFields
{
    public const string FullName = "fullName";
    public const string Phone = "phone";
    public const string DateOfBirth = "dateOfBirth";
    public const string Gender = "gender";
    public const string IdNumber = "idNumber";

    /// <summary>Gồm cả loại giấy tờ, vì loại và ảnh được lưu trong cùng một lượt tải.</summary>
    public const string IdentityPhoto = "identityPhoto";

    public static string Label(string field) => field switch
    {
        FullName => "họ tên",
        Phone => "số điện thoại",
        DateOfBirth => "ngày sinh",
        Gender => "giới tính",
        IdNumber => "số CCCD hoặc hộ chiếu",
        IdentityPhoto => "ảnh CCCD hoặc hộ chiếu",
        _ => field
    };

    public static string Labels(IEnumerable<string> fields) => string.Join(", ", fields.Select(Label));
}

public interface IProfileCompletenessQuery
{
    /// <summary>Các mục còn thiếu để đăng ký giải, theo <see cref="ProfileFields"/>. Rỗng khi hồ sơ đã đủ.</summary>
    Task<IReadOnlyList<string>> ListMissingAsync(Guid userId, CancellationToken cancellationToken = default);
}
