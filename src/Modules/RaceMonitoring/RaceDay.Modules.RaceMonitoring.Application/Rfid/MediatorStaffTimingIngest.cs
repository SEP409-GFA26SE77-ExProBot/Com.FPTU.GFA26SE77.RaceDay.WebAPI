using MediatR;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public sealed class MediatorStaffTimingIngest(IMediator mediator) : IStaffTimingIngest
{
    public Task<IngestTimingReadResult> IngestAsync(TimingReadRequest body, CancellationToken cancellationToken)
        => mediator.Send(new IngestTimingReadCommand(body), cancellationToken);
}
