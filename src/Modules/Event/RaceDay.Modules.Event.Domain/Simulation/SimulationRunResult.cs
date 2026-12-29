using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Simulation;

/// <summary>
/// Persistence model của một kết quả Simulation đã Commit.
/// EventId, DistanceId, RegistrationId và CommittedByUserId là logical reference.
/// </summary>
public sealed class SimulationRunResult : Entity
{
    public const int BibNumberMaxLength = 30;
    public const int RunnerNameMaxLength = 100;
    public const int StatusMaxLength = 20;
    public const int InvalidationReasonMaxLength = 500;
    public const string LeaderboardDeletedReason = "leaderboard-deleted";

    public Guid RunId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid DistanceId { get; private set; }
    public Guid RegistrationId { get; private set; }
    public string BibNumber { get; private set; } = string.Empty;
    public string RunnerName { get; private set; } = string.Empty;
    public double DistanceKm { get; private set; }
    public decimal ResultSeconds { get; private set; }
    public long FinishSimMicroseconds { get; private set; }
    public DateTime OfficialStartAtUtc { get; private set; }
    public DateTime FinishedAtUtc { get; private set; }
    public DateTime CommittedAtUtc { get; private set; }
    public Guid CommittedByUserId { get; private set; }
    public int Seed { get; private set; }
    public int ExpectedCheckpointCount { get; private set; }
    public int RecordedCheckpointCount { get; private set; }
    public SimulationRunResultStatus Status { get; private set; } = SimulationRunResultStatus.Active;
    public DateTime? InvalidatedAtUtc { get; private set; }
    public Guid? InvalidatedByUserId { get; private set; }
    public string? InvalidationReason { get; private set; }
    public DateTime? SupersededAtUtc { get; private set; }
    public Guid? SupersededByResultId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private SimulationRunResult()
    {
    }

    public static SimulationRunResult CreateActive(
        Guid runId,
        Guid eventId,
        Guid distanceId,
        Guid registrationId,
        string bibNumber,
        string runnerName,
        double distanceKm,
        decimal resultSeconds,
        long finishSimMicroseconds,
        DateTime officialStartAtUtc,
        DateTime committedAtUtc,
        Guid committedByUserId,
        int seed,
        int expectedCheckpointCount,
        IReadOnlyList<SimulationRunCheckpointHistory> details)
    {
        RequireId(runId, "RunId");
        RequireId(eventId, "EventId");
        RequireId(distanceId, "DistanceId");
        RequireId(registrationId, "RegistrationId");
        RequireId(committedByUserId, "CommittedByUserId");

        var bib = (bibNumber ?? string.Empty).Trim();
        if (bib.Length == 0 || bib.Length > BibNumberMaxLength)
        {
            throw new DomainException("BIB snapshot không hợp lệ.");
        }

        var name = (runnerName ?? string.Empty).Trim();
        if (name.Length == 0 || name.Length > RunnerNameMaxLength)
        {
            throw new DomainException("Tên VĐV snapshot không hợp lệ.");
        }

        SimulationHistoryClock.EnsureFinite(distanceKm, "DistanceKm");
        if (distanceKm <= 0)
        {
            throw new DomainException("Cự ly phải lớn hơn 0.");
        }

        if (resultSeconds < 0 || finishSimMicroseconds < 0)
        {
            throw new DomainException("Kết quả finish không hợp lệ.");
        }

        if (expectedCheckpointCount < 2)
        {
            throw new DomainException("Course phải có ít nhất Start và Finish.");
        }

        ArgumentNullException.ThrowIfNull(details);
        if (details.Count > expectedCheckpointCount)
        {
            throw new DomainException("Số checkpoint đã ghi vượt quá course.");
        }

        ValidateDetails(details, officialStartAtUtc);

        var finishedAt = SimulationHistoryClock.AddSeconds(officialStartAtUtc, resultSeconds);
        if (finishedAt < officialStartAtUtc)
        {
            throw new DomainException("Mốc finish phải sau giờ xuất phát.");
        }

        var committed = committedAtUtc.Kind == DateTimeKind.Utc
            ? committedAtUtc
            : DateTime.SpecifyKind(committedAtUtc, DateTimeKind.Utc);

        var result = new SimulationRunResult
        {
            Id = Guid.NewGuid(),
            RunId = runId,
            EventId = eventId,
            DistanceId = distanceId,
            RegistrationId = registrationId,
            BibNumber = bib,
            RunnerName = name,
            DistanceKm = distanceKm,
            ResultSeconds = resultSeconds,
            FinishSimMicroseconds = finishSimMicroseconds,
            OfficialStartAtUtc = DateTime.SpecifyKind(officialStartAtUtc, DateTimeKind.Utc),
            FinishedAtUtc = finishedAt,
            CommittedAtUtc = committed,
            CommittedByUserId = committedByUserId,
            Seed = seed,
            ExpectedCheckpointCount = expectedCheckpointCount,
            RecordedCheckpointCount = details.Count,
            Status = SimulationRunResultStatus.Active,
            CreatedAtUtc = committed,
            UpdatedAtUtc = committed
        };

        foreach (var detail in details)
        {
            detail.AttachTo(result.Id);
        }

        return result;
    }

    public void Invalidate(DateTime atUtc, Guid? actorUserId, string? reason)
    {
        if (Status != SimulationRunResultStatus.Active)
        {
            throw new DomainException("Chỉ kết quả Simulation đang Active mới bị vô hiệu.");
        }

        var at = NormalizeUtc(atUtc);
        Status = SimulationRunResultStatus.Invalidated;
        InvalidatedAtUtc = at;
        InvalidatedByUserId = actorUserId is Guid id && id != Guid.Empty ? id : null;
        InvalidationReason = NormalizeReason(reason);
        SupersededAtUtc = null;
        SupersededByResultId = null;
        UpdatedAtUtc = at;
    }

    public void Supersede(DateTime atUtc, Guid? supersededByResultId)
    {
        if (Status != SimulationRunResultStatus.Active)
        {
            throw new DomainException("Chỉ kết quả Simulation đang Active mới bị thay thế.");
        }

        if (supersededByResultId == Id)
        {
            throw new DomainException("Kết quả thay thế không được trùng chính nó.");
        }

        var at = NormalizeUtc(atUtc);
        Status = SimulationRunResultStatus.Superseded;
        SupersededAtUtc = at;
        SupersededByResultId = supersededByResultId is Guid id && id != Guid.Empty ? id : null;
        InvalidatedAtUtc = null;
        InvalidatedByUserId = null;
        InvalidationReason = null;
        UpdatedAtUtc = at;
    }

    public bool MatchesOfficial(decimal? resultSeconds, DateTime? finishedAtUtc)
        => resultSeconds == ResultSeconds
           && finishedAtUtc is DateTime finished
           && DateTime.SpecifyKind(finished, DateTimeKind.Utc) == FinishedAtUtc;

    private static void ValidateDetails(
        IReadOnlyList<SimulationRunCheckpointHistory> details,
        DateTime officialStartAtUtc)
    {
        var externalIds = new HashSet<string>(StringComparer.Ordinal);
        var sequences = new HashSet<int>();
        long previousMicros = -1;
        for (var i = 0; i < details.Count; i++)
        {
            var detail = details[i];
            if (!externalIds.Add(detail.CheckpointExternalId))
            {
                throw new DomainException("Checkpoint history bị trùng ExternalId.");
            }

            if (!sequences.Add(detail.Sequence))
            {
                throw new DomainException("Checkpoint history bị trùng Sequence.");
            }

            if (detail.Sequence != i)
            {
                throw new DomainException("Sequence checkpoint phải là 0-based liên tục theo thứ tự split.");
            }

            if (detail.SimMicroseconds < previousMicros)
            {
                throw new DomainException("Thời gian checkpoint không được đi lùi.");
            }

            previousMicros = detail.SimMicroseconds;
            var expectedPassed = SimulationHistoryClock.AddMicroseconds(officialStartAtUtc, detail.SimMicroseconds);
            if (detail.PassedAtUtc != expectedPassed)
            {
                throw new DomainException("PassedAtUtc phải bằng OfficialStartAtUtc + SimMicroseconds.");
            }
        }
    }

    private static void RequireId(Guid id, string name)
    {
        if (id == Guid.Empty)
        {
            throw new DomainException($"{name} không hợp lệ.");
        }
    }

    private static DateTime NormalizeUtc(DateTime value)
        => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static string? NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return LeaderboardDeletedReason;
        }

        var trimmed = reason.Trim();
        return trimmed.Length <= InvalidationReasonMaxLength
            ? trimmed
            : trimmed[..InvalidationReasonMaxLength];
    }
}
