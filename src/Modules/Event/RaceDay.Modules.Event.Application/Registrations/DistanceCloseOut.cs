using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <param name="AtUtc">Lúc cự ly kết thúc; null = bây giờ.</param>
/// <param name="DnfReason">Lý do DNF riêng (hết cut-off); null = lý do chung.</param>
/// <param name="RanInSimulation">VĐV đã chạy trong lượt giả lập vừa ghi. DB vẫn để họ «chưa xuất phát», nhưng không có kết quả thì là DNF.</param>
/// <param name="SimulationDecisions">Quyết định đã duyệt trong lượt đó mà chưa ghi được vì VĐV đang Running theo giờ xuất phát.</param>
public sealed record DistanceEnd(
    DateTime? AtUtc = null,
    string? DnfReason = null,
    IReadOnlySet<Guid>? RanInSimulation = null,
    IReadOnlyDictionary<Guid, SimulationStatusDraft>? SimulationDecisions = null);

public sealed record ClosedRunner(EventRegistration Runner, RaceStatusChange Change);

/// <summary>
/// Cự ly kết thúc thì không để VĐV nào treo: đã xuất phát hoặc đã qua checkpoint mà chưa về đích → DNF, chưa xuất phát → DNS.
/// Đơn chưa duyệt giữ nguyên.
/// </summary>
public sealed class DistanceCloseOut(
    IRaceStatusChangeRepository changes,
    IStartScanExistsQuery scans,
    IOpsNotificationSink? notifications = null,
    ILogger<DistanceCloseOut>? logger = null)
{
    public const string DnfReason = "Cự ly đã kết thúc, VĐV chưa có kết quả về đích (tự động).";
    public const string DnsReason = "Cự ly đã kết thúc, VĐV không xuất phát (tự động).";

    /// <summary>Chưa lưu: nơi gọi lưu cùng lúc với việc kết thúc cự ly, rồi gọi <see cref="NotifyAsync"/>.</summary>
    public async Task<IReadOnlyList<ClosedRunner>> ApplyAsync(
        EventDistance distance,
        IEnumerable<EventRegistration> registrations,
        DateTime nowUtc,
        DistanceEnd? end,
        CancellationToken cancellationToken)
    {
        var open = registrations.Where(r => r.DistanceId == distance.Id && r.IsAwaitingResult).ToList();
        if (open.Count == 0)
        {
            return [];
        }

        var scanned = await scans.FindRegistrationsWithScansAsync(
            open.Where(r => r.RaceStatus == RaceStatus.NotStarted).Select(r => r.Id).ToArray(),
            distance.Checkpoints.Select(c => c.Id).ToArray(),
            cancellationToken);
        var closed = new List<ClosedRunner>();
        foreach (var reg in open)
        {
            var started = reg.RaceStatus == RaceStatus.Running
                || scanned.Contains(reg.Id)
                || end?.RanInSimulation?.Contains(reg.Id) == true;
            var change = ApplySimulationDecision(reg, end, nowUtc)
                ?? reg.CloseWithoutResult(started, started ? end?.DnfReason ?? DnfReason : DnsReason, nowUtc);
            if (change is null)
            {
                continue;
            }

            await changes.AddAsync(change, cancellationToken);
            closed.Add(new ClosedRunner(reg, change));
        }

        return closed;
    }

    public Task NotifyAsync(
        RaceEvent race, EventDistance distance, IReadOnlyList<ClosedRunner> closed, CancellationToken cancellationToken)
        => RaceDayNotifier.SendAsync(
            notifications,
            logger,
            closed.Select(x => RaceDayNotifier.RaceStatus(
                x.Runner, race.Name, distance.Name, x.Change.Status, x.Change.Reason, x.Change.ChangedAtUtc)).ToList(),
            cancellationToken);

    private static RaceStatusChange? ApplySimulationDecision(EventRegistration reg, DistanceEnd? end, DateTime nowUtc)
    {
        if (reg.RaceStatus != RaceStatus.Running
            || reg.StartChipAtUtc is not null
            || end?.SimulationDecisions?.GetValueOrDefault(reg.Id) is not { } decision
            || !Enum.TryParse<RaceStatus>(decision.Status, out var target))
        {
            return null;
        }

        var change = reg.ChangeRaceStatus(target, decision.Reason, decision.ActorId, nowUtc, reg.StartedAtUtc);
        change.SetSimulationSource(decision.RunId, decision.CheckpointId);
        return change;
    }
}
