using System;
using System.Collections.Generic;

namespace RaceDay.Modules.Event.Application.Complaints;

public record EventComplaintDto(
    Guid Id,
    Guid EventId,
    string EventName,
    Guid DistanceId,
    string DistanceName,
    Guid UserId,
    string Title,
    string Content,
    IReadOnlyList<string> EvidenceLinks,
    string Status,
    string ProcessingStatus,
    string? ResponseContent,
    DateTime CreatedAtUtc,
    DateTime? RepliedAtUtc,
    /// <summary>"runner" (khiếu nại VĐV) hoặc "race-staff" (Race-staff báo lỗi thời gian).</summary>
    string Source = "runner",
    string? BibNumber = null,
    /// <summary>Danh mục khiếu nại, xem <see cref="ComplaintCategories"/>.</summary>
    string Category = ComplaintCategories.Other);

public sealed record ComplaintDetailDto : EventComplaintDto, RaceDay.Modules.Event.Application.Prizes.IPrizeCaseDto
{
    public ComplaintDetailDto(EventComplaintDto source) : base(source) { }

    public string[] PaymentEvidenceLinks { get; set; } = [];
    public string[] DisputeEvidenceLinks { get; set; } = [];
}

public sealed record OrganizerComplaintsPagedDto(
    IReadOnlyList<EventComplaintDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int PendingCount);

public sealed record MyComplaintsPagedDto(
    IReadOnlyList<EventComplaintDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public static class ComplaintSources
{
    public const string Runner = "runner";
    public const string RaceStaff = "race-staff";

    public static string ToApi(Domain.Complaints.ComplaintSource source)
        => source == Domain.Complaints.ComplaintSource.RaceStaff ? RaceStaff : Runner;
}

/// <summary>Giá trị API (kebab-case) của <see cref="Domain.Complaints.ComplaintCategory"/>.</summary>
public static class ComplaintCategories
{
    public const string Other = "other";
    public const string ResultTime = "result-time";
    public const string Ranking = "ranking";
    public const string MissingCheckpoint = "missing-checkpoint";
    public const string Disqualification = "disqualification";
    public const string Certificate = "certificate";
    public const string RegistrationInfo = "registration-info";
    public const string CheckinKit = "checkin-kit";
    public const string Organization = "organization";
    /// <summary>Chỉ hệ thống tạo (bản sao khiếu nại ảnh); VĐV không gửi danh mục này.</summary>
    public const string Photo = "photo";

    private static readonly IReadOnlyDictionary<string, Domain.Complaints.ComplaintCategory> Map =
        new Dictionary<string, Domain.Complaints.ComplaintCategory>(StringComparer.OrdinalIgnoreCase)
        {
            [Other] = Domain.Complaints.ComplaintCategory.Other,
            [ResultTime] = Domain.Complaints.ComplaintCategory.ResultTime,
            [Ranking] = Domain.Complaints.ComplaintCategory.Ranking,
            [MissingCheckpoint] = Domain.Complaints.ComplaintCategory.MissingCheckpoint,
            [Disqualification] = Domain.Complaints.ComplaintCategory.Disqualification,
            [Certificate] = Domain.Complaints.ComplaintCategory.Certificate,
            [RegistrationInfo] = Domain.Complaints.ComplaintCategory.RegistrationInfo,
            [CheckinKit] = Domain.Complaints.ComplaintCategory.CheckinKit,
            [Organization] = Domain.Complaints.ComplaintCategory.Organization,
            [Photo] = Domain.Complaints.ComplaintCategory.Photo,
        };

    public static IReadOnlyCollection<string> All { get; } = Map.Keys.ToArray();

    public static bool TryParse(string? value, out Domain.Complaints.ComplaintCategory category)
    {
        category = Domain.Complaints.ComplaintCategory.Other;
        return value is not null && Map.TryGetValue(value.Trim(), out category);
    }

    public static string ToApi(Domain.Complaints.ComplaintCategory category)
        => Map.FirstOrDefault(x => x.Value == category).Key ?? Other;
}
