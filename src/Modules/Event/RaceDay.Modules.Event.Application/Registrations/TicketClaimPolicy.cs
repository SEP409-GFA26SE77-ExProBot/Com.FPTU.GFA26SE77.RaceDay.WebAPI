using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

public static class TicketClaimPolicy
{
    public static void EnsureConfigured(IConfiguration config)
    {
        if (string.IsNullOrWhiteSpace(config["Event:TicketClaim:SigningKey"])
            || config["Event:TicketClaim:SigningKey"]!.Length < 32 || GetWebOrigin(config) is null)
            throw new DomainException("Giải chưa cấu hình gửi lời mời nhận vé.");
    }

    public static Uri? GetWebOrigin(IConfiguration config)
        => Uri.TryCreate(config["Event:TicketClaim:WebOrigin"], UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps
                || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback
                    && string.Equals(config["ASPNETCORE_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase)))
            && uri.PathAndQuery == "/" && uri.Fragment.Length == 0
            && uri.UserInfo.Length == 0 ? uri : null;

    public static DateTime InvitationExpiry(RaceEvent race, EventDistance distance, DateTime now)
    {
        var expires = now.AddHours(48);
        var start = distance.StartAt ?? race.StartTime;
        if (start is null) return expires;
        var deadline = RaceLocalTime.ToUtc(race.EventDate, start.Value);
        return deadline < expires ? deadline : expires;
    }

    public static string Normalize(string email) => email.Trim().ToLowerInvariant();

    public static bool EmailConflict(EventRegistration reg, IReadOnlyCollection<string> emails, DateTime now)
        => RunnerSiblings.IsHoldingIdNumber(reg, now)
            && emails.Contains(reg.RecipientEmailNormalized ?? Normalize(reg.Email));

    public static async Task EnsureAvailableAsync(IEventRegistrationRepository registrations, Guid eventId,
        IReadOnlyCollection<string> emails, IReadOnlySet<Guid> except, CancellationToken ct)
    {
        if ((await registrations.ListByEventAsync(eventId, ct)).Any(r => !except.Contains(r.Id)
            && EmailConflict(r, emails, DateTime.UtcNow)))
            throw new DomainException("Email đã có suất đăng ký trên giải.");
    }
}
