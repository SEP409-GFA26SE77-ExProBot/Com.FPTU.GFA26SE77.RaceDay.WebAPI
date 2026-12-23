using System.Data.Common;
using RaceDay.Modules.Event.Contracts.Events;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public static class StaffCheckpointGateway
{
    public const string UnavailableCode = "staff-checkpoint-unavailable";

    public static async Task<IReadOnlyList<ActiveRaceStaffCheckpoint>> LoadAsync(
        IActiveRaceStaffCheckpointQuery query,
        Guid userId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await query.ListForUserAsync(userId, cancellationToken);
        }
        catch (Exception ex) when (IsInfrastructure(ex))
        {
            throw new StaffCheckpointUnavailableException(
                "Không kiểm được phân công checkpoint. Hãy thử lại.",
                ex);
        }
    }

    public static bool IsInfrastructure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OperationCanceledException)
            {
                return false;
            }

            if (current is TimeoutException or IOException or DbException)
            {
                return true;
            }

            var name = current.GetType().Name;
            if (name.Contains("Npgsql", StringComparison.Ordinal)
                || name.Contains("DbException", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
