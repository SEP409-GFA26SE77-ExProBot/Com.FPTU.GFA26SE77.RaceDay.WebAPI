using System;
using System.Collections.Generic;

namespace RaceDay.Modules.Event.Application.Complaints;

public sealed record EventComplaintDto(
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
    string Category = "other",
    IReadOnlyDictionary<string, string>? Details = null);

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
