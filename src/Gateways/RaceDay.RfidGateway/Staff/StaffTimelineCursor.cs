namespace RaceDay.RfidGateway.Staff;

/// <summary>
/// Cursor theo phiên và trạm. Trang sau nối tiếp, không lấy lại sequence đã có.
/// </summary>
public sealed class StaffTimelineCursor
{
    private readonly HashSet<long> _sequences = [];

    public Guid SessionId { get; private set; }
    public Guid CheckpointId { get; private set; }
    public long? AfterSequence { get; private set; }
    public List<StaffTimelineRow> Rows { get; } = [];

    public void Reset(Guid sessionId, Guid checkpointId)
    {
        SessionId = sessionId;
        CheckpointId = checkpointId;
        AfterSequence = null;
        Rows.Clear();
        _sequences.Clear();
    }

    public bool ResetIfMoved(Guid sessionId, Guid checkpointId)
    {
        if (SessionId == sessionId && CheckpointId == checkpointId && SessionId != Guid.Empty)
        {
            return false;
        }

        Reset(sessionId, checkpointId);
        return true;
    }

    public int Accept(IEnumerable<StaffTimelineRow> page)
    {
        var added = 0;
        var max = AfterSequence ?? 0L;
        foreach (var row in page)
        {
            if (row.CheckpointId is Guid checkpoint && CheckpointId != Guid.Empty && checkpoint != CheckpointId)
            {
                continue;
            }

            if (!_sequences.Add(row.Sequence))
            {
                continue;
            }

            Rows.Add(row);
            if (row.Sequence > max)
            {
                max = row.Sequence;
            }

            added++;
        }

        if (_sequences.Count > 0)
        {
            AfterSequence = max;
        }

        return added;
    }
}
