namespace RaceDay.RfidGateway.Organizer;

/// <summary>
/// Quyền quét checkpoint của phiên Gateway trong ứng dụng Organizer.
/// Mỗi phiên mở ra ở trạng thái tắt. Chỉ thao tác Bật quét checkpoint thành công
/// cho đúng đầu đọc của phiên mới bật được. Lệnh checkpoint từ RaceDay không bật được.
/// Vòng đọc gọi <see cref="AllowsTiming"/> từ luồng nền, nên mọi truy cập đi qua khóa.
/// </summary>
public sealed class CheckpointScanSwitch
{
    private readonly object _sync = new();
    private string? _readerId;
    private bool _enabled;

    public bool Enabled
    {
        get
        {
            lock (_sync)
            {
                return _enabled;
            }
        }
    }

    public string? ReaderId
    {
        get
        {
            lock (_sync)
            {
                return _readerId;
            }
        }
    }

    public void Open(string readerId)
    {
        lock (_sync)
        {
            _readerId = readerId.Trim();
            _enabled = false;
        }
    }

    public void Close()
    {
        lock (_sync)
        {
            _readerId = null;
            _enabled = false;
        }
    }

    public bool TryEnable(string? readerId)
    {
        lock (_sync)
        {
            if (_readerId is null
                || string.IsNullOrWhiteSpace(readerId)
                || !string.Equals(_readerId, readerId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _enabled = true;
            return true;
        }
    }

    public bool AllowsTiming() => Enabled;
}
