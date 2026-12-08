using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

public enum OfflineOperatorGate
{
    ReadyForPin,
    NeedsOnlineSetup
}

public sealed record OfflineOperatorResult(bool Succeeded, string Message);

public sealed record OfflineOperatorInspection(OfflineOperatorGate Gate, string Message);

/// <summary>
/// PIN chỉ mở xuất CSV trên máy. Không lưu PIN, mật khẩu RaceDay, JWT hay ServiceKey.
/// </summary>
public sealed class OfflineOperatorLock
{
    public const int Version = 1;
    public const int Iterations = 100_000;
    public const string SetupMessage = "Hãy đăng nhập online và chọn Thiết lập PIN offline.";
    public const string RevokedMessage = "Quyền mở lại offline đã được thu hồi. Hãy đăng nhập online để thiết lập lại PIN.";
    public const string WrongPinMessage = "PIN không đúng.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly Action<string, string> _write;

    public OfflineOperatorLock(string? root = null, Action<string, string>? write = null)
    {
        Root = Path.GetFullPath(root ?? OfflineBibPaths.Root());
        _write = write ?? GatewayConfigStore.SaveAtomic;
    }

    public string Root { get; }

    public OfflineOperatorResult SetPin(string? baseUrl, Guid organizerId, string? pin, string? confirm)
    {
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out _) || organizerId == Guid.Empty)
        {
            return new OfflineOperatorResult(false, "Không lưu được PIN. Thiếu môi trường hoặc người tổ chức đã xác thực.");
        }

        if (string.IsNullOrWhiteSpace(pin) || pin.Trim().Length < 4 || pin.Length > 64)
        {
            return new OfflineOperatorResult(false, "PIN cần từ 4 đến 64 ký tự.");
        }

        if (!string.Equals(pin, confirm, StringComparison.Ordinal))
        {
            return new OfflineOperatorResult(false, "PIN và xác nhận không khớp.");
        }

        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Hash(pin, salt, Iterations);
        var document = new LockFile
        {
            Version = Version,
            Algorithm = "PBKDF2-SHA256",
            Iterations = Iterations,
            Salt = Convert.ToBase64String(salt),
            Hash = Convert.ToBase64String(hash),
            RestoreAllowed = true
        };
        var lockPath = LockPath(baseUrl, organizerId);
        if (!TrySave(lockPath, document, out var error))
        {
            return new OfflineOperatorResult(false, error ?? "Không lưu được PIN.");
        }

        if (!TrySave(RestorePath(baseUrl), new RestoreFile { Version = Version, OrganizerId = organizerId }, out error))
        {
            TryDisable(baseUrl, organizerId);
            return new OfflineOperatorResult(false, error ?? "Không lưu được quyền mở lại offline.");
        }

        return new OfflineOperatorResult(true, "Đã thiết lập PIN offline.");
    }

    public OfflineOperatorInspection Inspect(string? baseUrl)
    {
        if (!TryReadRestorable(baseUrl, out _, out var gate))
        {
            return new OfflineOperatorInspection(
                OfflineOperatorGate.NeedsOnlineSetup,
                gate == OfflineOperatorGate.NeedsOnlineSetup && RestoreRevoked(baseUrl)
                    ? RevokedMessage
                    : SetupMessage);
        }

        return new OfflineOperatorInspection(OfflineOperatorGate.ReadyForPin, "");
    }

    public bool TryUnlock(string? baseUrl, string? pin, out Guid organizerId, out string message)
    {
        organizerId = Guid.Empty;
        if (!TryReadRestorable(baseUrl, out var locked, out _))
        {
            message = RestoreRevoked(baseUrl) ? RevokedMessage : SetupMessage;
            return false;
        }

        if (string.IsNullOrEmpty(pin) || !Verify(pin, locked!))
        {
            message = WrongPinMessage;
            return false;
        }

        organizerId = locked!.OrganizerId;
        message = "";
        return organizerId != Guid.Empty;
    }

    public OfflineOperatorResult Revoke(string? baseUrl)
    {
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key))
        {
            return new OfflineOperatorResult(false, "Không thu hồi được quyền mở lại offline.");
        }

        var restorePath = Path.Combine(Root, key, "operator-restore.json");
        Guid organizerId = Guid.Empty;
        var hadPointer = false;
        if (File.Exists(restorePath))
        {
            hadPointer = true;
            if (TryReadRestore(restorePath, out var restore) && restore.OrganizerId != Guid.Empty)
            {
                organizerId = restore.OrganizerId;
            }
        }

        var disabled = organizerId == Guid.Empty || TryDisable(baseUrl, organizerId);
        var removed = !hadPointer || TryDelete(restorePath);
        if (!disabled || !removed)
        {
            return new OfflineOperatorResult(false, "Không thu hồi được quyền mở lại offline.");
        }

        return new OfflineOperatorResult(true, "Đã thu hồi quyền mở lại offline.");
    }

    public bool TryPreparedOrganizer(string? baseUrl, out Guid organizerId)
    {
        organizerId = Guid.Empty;
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key))
        {
            return false;
        }

        return TryReadRestore(Path.Combine(Root, key, "operator-restore.json"), out var restore)
            && restore.OrganizerId != Guid.Empty
            && (organizerId = restore.OrganizerId) != Guid.Empty;
    }

    public bool PointerIs(string? baseUrl, Guid organizerId)
    {
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key) || organizerId == Guid.Empty)
        {
            return false;
        }

        var path = Path.Combine(Root, key, "operator-restore.json");
        return TryReadRestore(path, out var restore) && restore.OrganizerId == organizerId;
    }

    private bool TryReadRestorable(string? baseUrl, out LockedOrganizer? locked, out OfflineOperatorGate gate)
    {
        locked = null;
        gate = OfflineOperatorGate.NeedsOnlineSetup;
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key))
        {
            return false;
        }

        var restorePath = Path.Combine(Root, key, "operator-restore.json");
        if (!TryReadRestore(restorePath, out var restore) || restore.OrganizerId == Guid.Empty)
        {
            return false;
        }

        var path = Path.Combine(Root, key, restore.OrganizerId.ToString("D"), "operator-lock.json");
        if (!TryReadLock(path, out var file) || file.RestoreAllowed != true || !CanVerify(file))
        {
            gate = file.Version == Version && file.RestoreAllowed == false
                ? OfflineOperatorGate.NeedsOnlineSetup
                : OfflineOperatorGate.NeedsOnlineSetup;
            return false;
        }

        locked = new LockedOrganizer(restore.OrganizerId, file);
        gate = OfflineOperatorGate.ReadyForPin;
        return true;
    }

    private bool RestoreRevoked(string? baseUrl)
    {
        if (!OfflineEnvironmentKey.TryCreate(baseUrl, out var key))
        {
            return false;
        }

        var restorePath = Path.Combine(Root, key, "operator-restore.json");
        if (TryReadRestore(restorePath, out var restore) && restore.OrganizerId != Guid.Empty)
        {
            var path = Path.Combine(Root, key, restore.OrganizerId.ToString("D"), "operator-lock.json");
            return TryReadLock(path, out var file) && file.Version == Version && file.RestoreAllowed == false;
        }

        return false;
    }

    private bool TryDisable(string? baseUrl, Guid organizerId)
    {
        var path = LockPath(baseUrl, organizerId);
        if (!File.Exists(path))
        {
            return true;
        }

        if (!TryReadLock(path, out var file) || file.Version != Version || !CanVerify(file))
        {
            return TryDelete(path);
        }

        file.RestoreAllowed = false;
        return TrySave(path, file, out _);
    }

    private string LockPath(string? baseUrl, Guid organizerId)
    {
        OfflineEnvironmentKey.TryCreate(baseUrl, out var key);
        return Path.Combine(Root, key, organizerId.ToString("D"), "operator-lock.json");
    }

    private string RestorePath(string? baseUrl)
    {
        OfflineEnvironmentKey.TryCreate(baseUrl, out var key);
        return Path.Combine(Root, key, "operator-restore.json");
    }

    private bool TrySave<T>(string path, T document, out string? error)
    {
        error = null;
        try
        {
            _write(path, JsonSerializer.Serialize(document, Json) + Environment.NewLine);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Không ghi được '{path}'. {ex.Message}";
            return false;
        }
    }

    private static bool TryReadRestore(string path, out RestoreFile restore)
    {
        restore = new RestoreFile();
        if (!TryRead(path, out RestoreFile? parsed) || parsed is null || parsed.Version != Version)
        {
            return false;
        }

        restore = parsed;
        return true;
    }

    private static bool TryReadLock(string path, out LockFile file)
    {
        file = new LockFile();
        if (!TryRead(path, out LockFile? parsed) || parsed is null)
        {
            return false;
        }

        file = parsed;
        return true;
    }

    private static bool TryRead<T>(string path, out T? value)
    {
        value = default;
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            value = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json);
            return value is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    private static bool CanVerify(LockFile file) =>
        file.Version == Version
        && file.Iterations >= 10_000
        && TryBytes(file.Salt, out _)
        && TryBytes(file.Hash, out var hash)
        && hash.Length == 32;

    private static bool Verify(string pin, LockedOrganizer locked)
    {
        if (!TryBytes(locked.File.Salt, out var salt) || !TryBytes(locked.File.Hash, out var expected))
        {
            return false;
        }

        var actual = Hash(pin, salt, locked.File.Iterations);
        return actual.Length == expected.Length && CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static byte[] Hash(string pin, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, iterations, HashAlgorithmName.SHA256, 32);

    private static bool TryBytes(string? text, out byte[] bytes)
    {
        bytes = [];
        try
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            bytes = Convert.FromBase64String(text);
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed class LockFile
    {
        public int Version { get; set; }
        public string Algorithm { get; set; } = "";
        public int Iterations { get; set; }
        public string Salt { get; set; } = "";
        public string Hash { get; set; } = "";
        public bool RestoreAllowed { get; set; }
    }

    private sealed class RestoreFile
    {
        public int Version { get; set; }
        public Guid OrganizerId { get; set; }
    }

    private sealed record LockedOrganizer(Guid OrganizerId, LockFile File);
}
