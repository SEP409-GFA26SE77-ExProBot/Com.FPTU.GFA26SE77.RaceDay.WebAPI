using RaceDay.Modules.RaceMonitoring.Application.TimingReads;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public interface IStaffTimingIngest
{
    Task<IngestTimingReadResult> IngestAsync(TimingReadRequest body, CancellationToken cancellationToken);
}
