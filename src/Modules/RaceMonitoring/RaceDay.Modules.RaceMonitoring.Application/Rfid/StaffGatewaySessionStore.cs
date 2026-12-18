using System.Security.Cryptography;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public enum StaffSessionState
{
    Idle,
    Scanning
}

public enum StaffSessionFailure
{
    None,
    Busy,
    NotFound,
    SecretMismatch,
    WrongOwner,
    Expired,
    JwtExpired
}

public sealed record StaffSessionLease(
    Guid SessionId,
    Guid UserId,
    Guid MemberId,
    string ReaderId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string StationId,
    StaffSessionState State,
    DateTime ExpiresAtUtc,
    DateTime JwtExpiresAtUtc);

public sealed record StaffSessionResult(
    StaffSessionFailure Failure,
    StaffSessionLease? Lease,
    string? Secret = null)
{
    public bool Succeeded => Failure == StaffSessionFailure.None && Lease is not null;
}

/// <summary>
/// Staff control sessions for one API process. The secret is returned once.
/// Only its hash is kept. Nothing here is written to disk.
/// </summary>
public sealed class StaffGatewaySessionStore
{
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(15);
    public const string BusyMessage = "Đầu đọc đang bận.";

    private readonly object _gate = new();
    private readonly Dictionary<Guid, Session> _byId = [];
    private readonly Dictionary<string, Guid> _byReader = new(StringComparer.OrdinalIgnoreCase);

    public StaffSessionResult TryOpen(
        Guid userId,
        Guid memberId,
        string readerId,
        Guid eventId,
        Guid distanceId,
        Guid checkpointId,
        string stationId,
        DateTime utcNow,
        DateTime jwtExpiresAtUtc)
    {
        var now = AsUtc(utcNow);
        var jwtExpires = AsUtc(jwtExpiresAtUtc);
        var lifetime = Lifetime(now, jwtExpires);
        if (lifetime <= TimeSpan.Zero)
        {
            return new StaffSessionResult(StaffSessionFailure.JwtExpired, null);
        }

        lock (_gate)
        {
            Purge(now);
            var readerKey = readerId.Trim();
            if (_byReader.ContainsKey(readerKey))
            {
                return new StaffSessionResult(StaffSessionFailure.Busy, null);
            }

            var secret = RfidReaderSecrets.NewToken();
            var session = new Session
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                MemberId = memberId,
                ReaderId = readerKey,
                EventId = eventId,
                DistanceId = distanceId,
                CheckpointId = checkpointId,
                StationId = stationId,
                State = StaffSessionState.Idle,
                SecretHash = RfidReaderSecrets.HashToken(secret),
                ExpiresAtUtc = now.Add(lifetime),
                JwtExpiresAtUtc = jwtExpires
            };
            _byId[session.Id] = session;
            _byReader[readerKey] = session.Id;
            return new StaffSessionResult(StaffSessionFailure.None, Snapshot(session), secret);
        }
    }

    public StaffSessionResult Authenticate(Guid sessionId, Guid userId, string? secret, DateTime utcNow)
        => Touch(sessionId, userId, secret, AsUtc(utcNow), update: null);

    public StaffSessionResult Renew(
        Guid sessionId,
        Guid userId,
        string? secret,
        DateTime utcNow,
        DateTime jwtExpiresAtUtc)
    {
        var now = AsUtc(utcNow);
        var jwtExpires = AsUtc(jwtExpiresAtUtc);
        return Touch(sessionId, userId, secret, now, session =>
        {
            var lifetime = Lifetime(now, jwtExpires);
            if (lifetime <= TimeSpan.Zero)
            {
                return StaffSessionFailure.JwtExpired;
            }

            session.ExpiresAtUtc = now.Add(lifetime);
            session.JwtExpiresAtUtc = jwtExpires;
            return StaffSessionFailure.None;
        });
    }

    public StaffSessionResult SetScanning(
        Guid sessionId,
        Guid userId,
        string? secret,
        bool scanning,
        DateTime utcNow)
        => Touch(sessionId, userId, secret, AsUtc(utcNow), session =>
        {
            session.State = scanning ? StaffSessionState.Scanning : StaffSessionState.Idle;
            return StaffSessionFailure.None;
        });

    public StaffSessionResult Close(Guid sessionId, Guid userId, string? secret, DateTime utcNow)
        => Touch(sessionId, userId, secret, AsUtc(utcNow), session =>
        {
            Remove(session);
            return StaffSessionFailure.None;
        });

    public bool Release(Guid sessionId)
    {
        lock (_gate)
        {
            if (!_byId.TryGetValue(sessionId, out var session))
            {
                return false;
            }

            Remove(session);
            return true;
        }
    }

    private StaffSessionResult Touch(
        Guid sessionId,
        Guid userId,
        string? secret,
        DateTime utcNow,
        Func<Session, StaffSessionFailure>? update)
    {
        lock (_gate)
        {
            Purge(utcNow);
            if (!_byId.TryGetValue(sessionId, out var session))
            {
                return new StaffSessionResult(StaffSessionFailure.NotFound, null);
            }

            if (session.UserId != userId)
            {
                return new StaffSessionResult(StaffSessionFailure.WrongOwner, null);
            }

            if (!SecretMatches(session, secret))
            {
                return new StaffSessionResult(StaffSessionFailure.SecretMismatch, null);
            }

            if (session.ExpiresAtUtc <= utcNow)
            {
                Remove(session);
                return new StaffSessionResult(StaffSessionFailure.Expired, null);
            }

            if (update is not null)
            {
                var failure = update(session);
                if (failure != StaffSessionFailure.None)
                {
                    return new StaffSessionResult(failure, Snapshot(session));
                }
            }

            return _byId.ContainsKey(session.Id)
                ? new StaffSessionResult(StaffSessionFailure.None, Snapshot(session))
                : new StaffSessionResult(StaffSessionFailure.None, null);
        }
    }

    private void Purge(DateTime utcNow)
    {
        var expired = _byId.Values.Where(session => session.ExpiresAtUtc <= utcNow).ToList();
        foreach (var session in expired)
        {
            Remove(session);
        }
    }

    private void Remove(Session session)
    {
        _byId.Remove(session.Id);
        if (_byReader.TryGetValue(session.ReaderId, out var owner) && owner == session.Id)
        {
            _byReader.Remove(session.ReaderId);
        }
    }

    private static bool SecretMatches(Session session, string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return false;
        }

        try
        {
            var hash = RfidReaderSecrets.HashToken(secret);
            return CryptographicOperations.FixedTimeEquals(session.SecretHash, hash);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static TimeSpan Lifetime(DateTime utcNow, DateTime jwtExpiresAtUtc)
    {
        var untilJwt = jwtExpiresAtUtc - utcNow;
        if (untilJwt <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return untilJwt < MaxLifetime ? untilJwt : MaxLifetime;
    }

    private static StaffSessionLease Snapshot(Session session)
        => new(
            session.Id,
            session.UserId,
            session.MemberId,
            session.ReaderId,
            session.EventId,
            session.DistanceId,
            session.CheckpointId,
            session.StationId,
            session.State,
            session.ExpiresAtUtc,
            session.JwtExpiresAtUtc);

    private static DateTime AsUtc(DateTime value)
        => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private sealed class Session
    {
        public Guid Id { get; init; }
        public Guid UserId { get; init; }
        public Guid MemberId { get; init; }
        public string ReaderId { get; init; } = "";
        public Guid EventId { get; init; }
        public Guid DistanceId { get; init; }
        public Guid CheckpointId { get; init; }
        public string StationId { get; init; } = "";
        public StaffSessionState State { get; set; }
        public byte[] SecretHash { get; init; } = [];
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime JwtExpiresAtUtc { get; set; }
    }
}
