using System.Security.Cryptography;
using System.Text;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Runner ticket QR: <c>{user_id, bib, event_id, distance, sig}</c>. <c>sig</c> is an HMAC-SHA256 of
/// (event, BIB, user) so a QR cannot be forged from a known BIB. The key comes from
/// <c>Event:TicketQrSecret</c>, else from <c>Jwt:SigningKey</c> (set once at startup by the Event module).
/// Changing the key invalidates every QR already issued (staff can still check in by BIB or ID number).
/// </summary>
public static class TicketQr
{
    private static byte[] _key = RandomNumberGenerator.GetBytes(32);

    public static void Configure(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) return;
        _key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), "raceday-ticket-qr"u8);
    }

    public static object Payload(EventRegistration reg, EventDistance? distance) => reg.RequiresTicketClaim
        ? new
        {
            registration_id = reg.Id, event_id = reg.EventId, bib = reg.BibNumber,
            revision = reg.TicketRevision, sig = ClaimSignature(reg)
        }
        : new
    {
        user_id = reg.UserId,
        bib = reg.BibNumber,
        event_id = reg.EventId,
        distance = distance?.DistanceKm ?? 0,
        sig = Sign(reg.EventId, reg.BibNumber ?? string.Empty, reg.UserId)
    };

    private static string ClaimSignature(EventRegistration reg)
    {
        var data = Encoding.UTF8.GetBytes($"v2|{reg.EventId:N}|{reg.Id:N}|{reg.BibNumber}|{reg.TicketRevision:N}|{reg.ParticipantUserId:N}");
        return Convert.ToHexStringLower(HMACSHA256.HashData(_key, data).AsSpan(0, 16));
    }

    public static bool IsClaimValid(EventRegistration reg, string? signature)
        => signature is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(ClaimSignature(reg)), Encoding.ASCII.GetBytes(signature));

    public static string Sign(Guid eventId, string bib, Guid userId)
    {
        var data = Encoding.UTF8.GetBytes($"v1|{eventId:N}|{bib.Trim()}|{userId:N}");
        return Convert.ToHexStringLower(HMACSHA256.HashData(_key, data).AsSpan(0, 16));
    }

    public static bool IsValid(Guid eventId, string bib, Guid userId, string? sig)
    {
        if (string.IsNullOrWhiteSpace(sig)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(eventId, bib, userId));
        var actual = Encoding.ASCII.GetBytes(sig.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
