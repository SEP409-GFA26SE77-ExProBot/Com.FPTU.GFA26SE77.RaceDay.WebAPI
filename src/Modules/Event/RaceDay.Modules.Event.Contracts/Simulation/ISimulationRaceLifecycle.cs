namespace RaceDay.Modules.Event.Contracts.Simulation;

/// <summary>Đồng bộ trạng thái giải khi BTC điều khiển lượt giả lập.</summary>
public interface ISimulationRaceLifecycle
{
    /// <summary>
    /// Lượt giả lập vừa xuất phát: đóng đăng ký nếu còn mở; đã tới giờ xuất phát chính thức thì chuyển sang đang chạy.
    /// </summary>
    Task OnRunStartedAsync(Guid eventId, CancellationToken cancellationToken = default);
}
