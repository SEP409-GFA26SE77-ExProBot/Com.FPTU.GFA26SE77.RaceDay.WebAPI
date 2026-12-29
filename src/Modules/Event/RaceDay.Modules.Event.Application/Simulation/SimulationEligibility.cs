using System.Linq.Expressions;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.Application.Simulation;

/// <summary>
/// Who may enter a simulation and who may receive a simulated finish.
/// Race decisions (DNS/DNF/DQ) stay on <see cref="CanCommitRaceDecision"/> and are not widened for gun-only runners.
/// The expressions are the SQL-translatable half. A real start scan lives in another module and is applied by the caller.
/// </summary>
public static class SimulationEligibility
{
    public const string RealStartScanBlockedMessage = "Đăng ký đã có lượt quét xuất phát thật.";

    public static bool CanEnter(EventRegistration registration, Guid eventId, Guid distanceId, bool hasRealStartScan)
        => Matches(
            registration.EventId == eventId && registration.DistanceId == distanceId,
            registration.Status.ToString(),
            registration.RaceStatus.ToString(),
            registration.BibNumber,
            registration.StartedAtUtc,
            registration.StartChipAtUtc,
            registration.FinishedAtUtc,
            registration.ResultSeconds,
            hasRealStartScan);

    public static bool CanEnter(SimulationRegistrationState row, Guid eventId, Guid distanceId)
        => Matches(
            row.EventId == eventId && row.DistanceId == distanceId,
            row.Status,
            row.RaceStatus,
            row.Bib,
            row.GunStartedAtUtc,
            row.StartChipAtUtc,
            row.FinishedAtUtc,
            row.ResultSeconds,
            row.HasRealStartScan);

    /// <summary>Same door as <see cref="CanEnter"/>. A simulated finish does not invent a chip start.</summary>
    public static bool CanCommitFinish(SimulationRegistrationState row, Guid eventId, Guid distanceId)
        => CanEnter(row, eventId, distanceId);

    /// <summary>
    /// Simulated DNS/DNF/DQ. Gun-only runners (Running, gun marker, no chip) are refused.
    /// A persisted start scan is refused as well. This does not widen <see cref="EventRegistration.ApplySimulationDecision"/>.
    /// </summary>
    public static bool CanCommitRaceDecision(EventRegistration registration, bool hasRealStartScan)
        => RaceDecisionBlockReason(registration, hasRealStartScan) is null;

    public static string? RaceDecisionBlockReason(EventRegistration registration, bool hasRealStartScan)
    {
        if (hasRealStartScan)
        {
            return RealStartScanBlockedMessage;
        }

        if (registration.Status != RegistrationStatus.Confirmed
            || registration.RaceStatus != RaceStatus.NotStarted
            || registration.StartedAtUtc is not null
            || registration.StartChipAtUtc is not null
            || registration.FinishedAtUtc is not null
            || registration.ResultSeconds is not null
            || string.IsNullOrWhiteSpace(registration.BibNumber))
        {
            return EventRegistration.SimulationDecisionBlockedMessage;
        }

        return null;
    }

    /// <summary>Preview, create and new-run filter. Does not see checkpoint scans.</summary>
    public static Expression<Func<EventRegistration, bool>> EligibleOnDistance(Guid eventId, Guid distanceId)
        => registration => registration.EventId == eventId
                           && registration.DistanceId == distanceId
                           && registration.Status == RegistrationStatus.Confirmed
                           && registration.BibNumber != null
                           && registration.BibNumber != ""
                           && registration.StartChipAtUtc == null
                           && registration.FinishedAtUtc == null
                           && registration.ResultSeconds == null
                           && (registration.RaceStatus == RaceStatus.NotStarted
                               || (registration.RaceStatus == RaceStatus.Running
                                   && registration.StartedAtUtc != null));

    /// <summary>Conditional finish update. Does not set gun time or chip time. Does not see scans or publication.</summary>
    public static Expression<Func<EventRegistration, bool>> CanUpdateFinish(
        Guid registrationId,
        Guid eventId,
        Guid distanceId,
        string bib)
        => registration => registration.Id == registrationId
                           && registration.EventId == eventId
                           && registration.DistanceId == distanceId
                           && registration.BibNumber == bib
                           && registration.Status == RegistrationStatus.Confirmed
                           && registration.StartChipAtUtc == null
                           && registration.FinishedAtUtc == null
                           && registration.ResultSeconds == null
                           && (registration.RaceStatus == RaceStatus.NotStarted
                               || (registration.RaceStatus == RaceStatus.Running
                                   && registration.StartedAtUtc != null));

    /// <summary>Conditional DNS/DNF/DQ update. Running / gun-only rows do not match.</summary>
    public static Expression<Func<EventRegistration, bool>> CanUpdateRaceDecision(
        Guid registrationId,
        Guid eventId,
        Guid distanceId,
        string bib)
        => registration => registration.Id == registrationId
                           && registration.EventId == eventId
                           && registration.DistanceId == distanceId
                           && registration.BibNumber == bib
                           && registration.Status == RegistrationStatus.Confirmed
                           && registration.RaceStatus == RaceStatus.NotStarted
                           && registration.StartedAtUtc == null
                           && registration.StartChipAtUtc == null
                           && registration.FinishedAtUtc == null
                           && registration.ResultSeconds == null;

    private static bool Matches(
        bool sameEventAndDistance,
        string status,
        string raceStatus,
        string? bib,
        DateTime? gunStartedAtUtc,
        DateTime? startChipAtUtc,
        DateTime? finishedAtUtc,
        decimal? resultSeconds,
        bool hasRealStartScan)
    {
        if (!sameEventAndDistance)
        {
            return false;
        }

        if (!string.Equals(status, nameof(RegistrationStatus.Confirmed), StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(bib)
            || startChipAtUtc is not null
            || finishedAtUtc is not null
            || resultSeconds is not null
            || hasRealStartScan)
        {
            return false;
        }

        if (string.Equals(raceStatus, nameof(RaceStatus.NotStarted), StringComparison.Ordinal))
        {
            return true;
        }

        // Gun-only. Running with no gun marker is not treated as gun start.
        return string.Equals(raceStatus, nameof(RaceStatus.Running), StringComparison.Ordinal)
               && gunStartedAtUtc is not null;
    }
}
