namespace RaceDay.Modules.Event.Domain.Simulation;

/// <summary>
/// Hiệu lực của một kết quả Simulation đã Commit. Completeness không nằm ở đây.
/// Persist dạng string: Active, Invalidated, Superseded.
/// </summary>
public enum SimulationRunResultStatus
{
    Active = 0,
    Invalidated = 1,
    Superseded = 2
}
