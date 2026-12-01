namespace RaceDay.RfidGateway.Organizer;

/// <summary>Tăng mỗi khi đổi giải, cự ly hoặc checkpoint để bỏ response cũ.</summary>
public sealed class SelectionGeneration
{
    private int _value;

    public int Current => Volatile.Read(ref _value);

    public int Invalidate() => Interlocked.Increment(ref _value);

    public bool IsCurrent(int captured) => captured == Current;
}
