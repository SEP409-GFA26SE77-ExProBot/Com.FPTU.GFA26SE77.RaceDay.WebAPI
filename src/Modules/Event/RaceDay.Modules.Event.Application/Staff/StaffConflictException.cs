namespace RaceDay.Modules.Event.Application.Staff;

/// <summary>
/// Xung đột dữ liệu nhân sự (thường do hai thao tác cùng lúc vướng unique index). API trả 409 kèm <see cref="Code"/>.
/// </summary>
public sealed class StaffConflictException(string message, string code) : Exception(message)
{
    public string Code { get; } = code;
}

public static class StaffErrorCodes
{
    public const string EmailTaken = "STAFF_EMAIL_TAKEN";
    public const string AlreadyInEvent = "STAFF_ALREADY_IN_EVENT";
    public const string ScheduleConflict = "STAFF_SCHEDULE_CONFLICT";
    public const string AlreadyExists = "STAFF_ALREADY_EXISTS";
    public const string Removed = "STAFF_REMOVED";
    public const string NoAccount = "STAFF_NO_ACCOUNT";
}

internal static class StaffDbErrors
{
    /// <summary>PostgreSQL 23505 (unique_violation) ở bất kỳ tầng InnerException nào.</summary>
    public static bool IsUniqueViolation(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current.GetType().GetProperty("SqlState")?.GetValue(current) is "23505")
            {
                return true;
            }
        }

        return false;
    }
}
