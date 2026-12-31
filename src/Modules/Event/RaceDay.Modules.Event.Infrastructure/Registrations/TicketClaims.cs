using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Application.Auth.Register;
using RaceDay.Modules.Iam.Application.Users;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

public sealed record LegacyTicketEmail(Guid RegistrationId, string Email, string Reason);

public sealed class TicketClaims(EventDbContext db, IUserRepository accounts, ICurrentUserAccessor currentUser,
    IEventRegistrationRepository registrations, IConfiguration config, IMediator mediator)
{
    public async Task<object> ContextAsync(string token, CancellationToken ct)
    {
        var reg = await ReadAsync(token, ct);
        var account = await accounts.GetByEmailAsync(reg.RecipientEmailNormalized!, ct);
        return new { email = reg.RecipientEmailNormalized, reg.FullName, reg.Phone, account = account is null ? "new"
            : account.Status == UserStatus.Locked ? "locked" : account.EmailVerified ? "existing" : "pending" };
    }

    public async Task RegisterAsync(string token, string username, string password, CancellationToken ct,
        string? fullName = null, string? phone = null)
    {
        var reg = await ReadAsync(token, ct);
        if (reg.ParticipantUserId.HasValue) throw new DomainException("Vé đã được nhận.");
        await mediator.Send(new RegisterUserCommand(reg.RecipientEmailNormalized!, username, password,
            fullName?.Trim() ?? reg.FullName, phone is null ? reg.Phone : string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(), reg.DateOfBirth,
            Enum.TryParse<GenderDto>(reg.Gender, true, out var gender) && Enum.IsDefined(gender)
                ? gender : GenderDto.Unknown) { InvitationOnly = true }, ct);
    }

    public async Task<Guid> AcceptAsync(string token, CancellationToken ct)
    {
        var actor = RequireUser();
        var account = await accounts.GetByIdAsync(actor, ct);
        var reg = await ReadAsync(token, ct);
        if (account is not { EmailVerified: true, Status: UserStatus.Active }
            || TicketClaimPolicy.Normalize(account.Email) != reg.RecipientEmailNormalized)
            throw new DomainException("Hãy đăng nhập bằng tài khoản có email đã xác thực khớp với lời mời.");
        if (reg.ParticipantUserId != actor)
        {
            reg.ClaimTicket(actor, DateTime.UtcNow);
            try
            {
                await SaveAsync(ct);
            }
            catch (DomainException e) when (e.Code == "ticket_changed")
            {
                db.ChangeTracker.Clear();
                reg = await ReadAsync(token, ct);
                if (reg.ParticipantUserId != actor) throw;
            }
        }
        await accounts.FillMissingProfileAsync(actor, new ClaimedRunnerProfile(
            reg.RecipientEmailNormalized!, reg.FullName, reg.Phone, reg.DateOfBirth, reg.Gender, reg.IdNumber), ct);
        return reg.Id;
    }

    public async Task<IReadOnlyList<RegistrationGroupDto>> MyGroupsAsync(CancellationToken ct)
    {
        var actor = RequireUser();
        var groups = await db.RegistrationGroups.AsNoTracking().Where(g => g.OwnerUserId == actor)
            .OrderByDescending(g => g.CreatedAtUtc).ToListAsync(ct);
        var result = new List<RegistrationGroupDto>();
        foreach (var group in groups)
        {
            var members = await registrations.ListByGroupAsync(group.Id, ct);
            if (!members.Any(r => r.RequiresTicketClaim)) continue;
            var race = await db.RaceEvents.Include(r => r.Distances).FirstOrDefaultAsync(r => r.Id == group.EventId, ct);
            result.Add(RegistrationGroupMapper.ToDto(group, members, race));
        }
        return result;
    }

    public async Task ResendAsync(Guid groupId, Guid registrationId, CancellationToken ct)
    {
        var actor = RequireUser();
        var reg = await LoadAsync(registrationId, ct);
        var group = await db.RegistrationGroups.FindAsync([groupId], ct);
        if (reg.GroupId != groupId || group is null
            || (group.OwnerUserId != actor && !await CanManageAsync(reg.EventId, actor, ct)))
            throw new DomainException("Bạn không có quyền gửi lại vé này.");
        var now = DateTime.UtcNow;
        if (reg.ClaimQueuedAtUtc > now.AddMinutes(-2))
            throw new DomainException("Vui lòng chờ 2 phút trước khi gửi lại.");
        reg.QueueTicketClaim(now, await ExpiryAsync(reg, now, ct));
        await SaveAsync(ct);
    }

    public async Task CorrectAsync(Guid registrationId, string email, string reason, bool reissue, CancellationToken ct)
    {
        var actor = RequireUser();
        var reg = await LoadAsync(registrationId, ct);
        if (!await CanManageAsync(reg.EventId, actor, ct))
            throw new DomainException("Bạn không có quyền sửa vé của giải này.");
        email = ValidateEmail(email);
        reason = ValidateReason(reason);
        var now = DateTime.UtcNow;
        await TicketClaimPolicy.EnsureAvailableAsync(registrations, reg.EventId, [email], new HashSet<Guid> { reg.Id }, ct);
        var expires = await ExpiryAsync(reg, now, ct);
        if (reissue)
            reg.ReissueTicket(actor, email, reason, now, expires);
        else
        {
            reg.SetRecipientEmail(email);
            reg.QueueTicketClaim(now, expires);
            reg.RecordTicketEmailCorrection(actor, reason, now);
        }
        await TicketAutoClaim.TryClaimAsync(reg, accounts, registrations, now, ct);
        await SaveAsync(ct);
    }

    public async Task<object> ReviewCutoverAsync(Guid eventId, Guid distanceId, bool apply, CancellationToken ct,
        IReadOnlyList<LegacyTicketEmail>? corrections = null)
    {
        var actor = RequireUser();
        if (!await CanManageAsync(eventId, actor, ct))
            throw new DomainException("Bạn không có quyền chuyển đổi vé của giải này.");

        if (apply) TicketClaimPolicy.EnsureConfigured(config);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({eventId.ToString("N")}, 0))", ct);
        var race = await db.RaceEvents.Include(r => r.Distances).SingleAsync(r => r.Id == eventId, ct);
        var distance = race.GetDistance(distanceId);
        var now = DateTime.UtcNow;
        var expiry = TicketClaimPolicy.InvitationExpiry(race, distance, now);
        if ((distance.StartAt ?? race.StartTime) is null || expiry <= now
            || race.Status is RaceEventStatus.Cancelled or RaceEventStatus.Completed)
            throw new DomainException("Chỉ chuyển cự ly chưa xuất phát, có giờ xuất phát và giải còn hiệu lực.");

        var active = (await registrations.ListByEventAsync(eventId, ct))
            .Where(r => r.Status is not (RegistrationStatus.Rejected or RegistrationStatus.Cancelled)).ToList();
        if (active.Any(r => r.DistanceId == distanceId
            && (r.StartedAtUtc.HasValue || r.StartChipAtUtc.HasValue || r.FinishedAtUtc.HasValue)))
            throw new DomainException("Cự ly đã có dữ liệu xuất phát hoặc kết quả.");
        var candidates = active.Where(r => r.DistanceId == distanceId && r.GroupId != null && !r.RequiresTicketClaim)
            .Where(r => r.Status is RegistrationStatus.PendingPayment or RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed)
            .ToList();
        var overrides = new Dictionary<Guid, LegacyTicketEmail>();
        foreach (var correction in corrections ?? [])
        {
            if (!candidates.Any(r => r.Id == correction.RegistrationId && r.IsProxy)
                || !overrides.TryAdd(correction.RegistrationId, correction with
                {
                    Email = ValidateEmail(correction.Email),
                    Reason = ValidateReason(correction.Reason)
                }))
                throw new DomainException("Danh sách sửa email có suất không hợp lệ hoặc trùng lặp.");
        }
        var rows = new List<(EventRegistration Reg, string Email, string? Issue)>();
        foreach (var reg in candidates)
        {
            var account = reg.IsProxy ? null : await accounts.GetByIdAsync(reg.UserId, ct);
            var email = overrides.GetValueOrDefault(reg.Id)?.Email ?? TicketClaimPolicy.Normalize(account?.Email ?? reg.Email);
            var issue = !new EmailAddressAttribute().IsValid(email) || email.Length > 100 ? "invalid_email" :
                !reg.IsProxy && account is not { EmailVerified: true } ? "unverified_owner" :
                active.Any(other => other.Id != reg.Id && ((overrides.TryGetValue(other.Id, out var changed)
                        ? changed.Email == email : TicketClaimPolicy.EmailConflict(other, [email], now))
                    || (reg.IdNumberNormalized != null && other.IdNumberNormalized == reg.IdNumberNormalized))) ? "duplicate_participant" : null;
            rows.Add((reg, email, issue));
        }

        if (apply)
        {
            if (rows.Any(r => r.Issue is not null))
                throw new DomainException("Cần xử lý các dòng trùng hoặc thiếu dữ liệu trước khi chuyển cự ly.");
            foreach (var row in rows)
            {
                row.Reg.RequireTicketClaim(row.Email);
                if (overrides.TryGetValue(row.Reg.Id, out var correction))
                    row.Reg.RecordTicketEmailCorrection(actor, correction.Reason, now);
                if (!row.Reg.CanReceiveTicket) continue;
                row.Reg.QueueTicketClaim(now, expiry);
                if (!row.Reg.IsProxy) row.Reg.ClaimTicket(row.Reg.UserId, now);
            }
            await SaveAsync(ct);
            await transaction.CommitAsync(ct);
        }
        return new { applied = apply, count = rows.Count, members = rows.Select(r => new
        {
            registrationId = r.Reg.Id, r.Reg.FullName, r.Email, r.Issue,
            hasLegacyCheckIn = r.Reg.CheckedInAtUtc.HasValue, hasKit = r.Reg.KitCollectedAtUtc.HasValue
        }).ToList() };
    }

    public async Task SuspendAsync(Guid registrationId, string reason, CancellationToken ct)
    {
        var actor = RequireUser();
        var reg = await LoadAsync(registrationId, ct);
        if (!await CanManageAsync(reg.EventId, actor, ct))
            throw new DomainException("Bạn không có quyền khóa vé của giải này.");
        reg.SuspendTicket(actor, ValidateReason(reason), DateTime.UtcNow);
        await SaveAsync(ct);
    }

    private Guid RequireUser() => currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");

    private Task<bool> CanManageAsync(Guid eventId, Guid actor, CancellationToken ct)
        => currentUser.IsAdmin ? Task.FromResult(true)
            : db.RaceEvents.AnyAsync(r => r.Id == eventId && r.OrganizerUserId == actor, ct);

    private async Task<EventRegistration> LoadAsync(Guid id, CancellationToken ct)
    {
        return await db.Registrations.FirstOrDefaultAsync(r => r.Id == id && r.RequiresTicketClaim
            && db.RaceEvents.Any(e => e.Id == r.EventId && e.Status != RaceEventStatus.Cancelled), ct)
            ?? throw new DomainException("Không tìm thấy vé.");
    }

    private async Task<EventRegistration> ReadAsync(string token, CancellationToken ct)
    {
        if (token.Length != 97 || !Guid.TryParseExact(token[..32], "N", out var id))
            throw Invalid();
        var reg = await LoadAsync(id, ct);
        if (reg.TicketRevision is not Guid revision || !reg.CanReceiveTicket || reg.TicketSuspended
            || reg.ClaimExpiresAtUtc is not DateTime expires || expires <= DateTime.UtcNow
            || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token),
                  Encoding.ASCII.GetBytes(TicketClaimLink.Create(id, revision, config))))
            throw Invalid();
        return reg;
    }

    private async Task<DateTime> ExpiryAsync(EventRegistration reg, DateTime now, CancellationToken ct)
    {
        var race = await db.RaceEvents.Include(r => r.Distances).SingleAsync(r => r.Id == reg.EventId, ct);
        return TicketClaimPolicy.InvitationExpiry(race, race.GetDistance(reg.DistanceId), now);
    }

    private static DomainException Invalid() => new("Link nhận vé không hợp lệ hoặc đã hết hạn.", "ticket_link_invalid");

    private static string ValidateEmail(string email)
    {
        email = TicketClaimPolicy.Normalize(email);
        if (email.Length is 0 or > 100 || !new EmailAddressAttribute().IsValid(email))
            throw new DomainException("Email nhận vé không hợp lệ.");
        return email;
    }

    private static string ValidateReason(string reason)
    {
        reason = reason.Trim();
        if (reason.Length is 0 or > 500) throw new DomainException("Nhập lý do (tối đa 500 ký tự).");
        return reason;
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException("Vé vừa được cập nhật. Vui lòng thử lại.", "ticket_changed");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException("Tài khoản, email hoặc giấy tờ đã có suất trên giải.");
        }
    }
}

internal static class TicketClaimLink
{
    public static string Create(Guid id, Guid revision, IConfiguration config)
    {
        var key = config["Event:TicketClaim:SigningKey"];
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
            throw new InvalidOperationException("Configure Event:TicketClaim:SigningKey (32 or more characters).");
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.ASCII.GetBytes($"ticket-claim-v1:{id:N}:{revision:N}"));
        return $"{id:N}.{Convert.ToHexStringLower(hash)}";
    }
}

internal sealed class TicketClaimEmailWorker(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<TicketClaimEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await DispatchAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Ticket claim dispatch failed ({FailureType}).", ex.GetType().Name);
            }
        }
    }

    internal async Task DispatchAsync(CancellationToken ct)
    {
        var origin = TicketClaimPolicy.GetWebOrigin(config);
        if (origin is null) return;

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var now = DateTime.UtcNow;
        var jobs = await db.Registrations.AsNoTracking()
            .Where(r => r.ClaimQueuedAtUtc != null && r.ClaimSentAtUtc == null && r.ClaimExpiresAtUtc > now
                && (r.ClaimRetryAtUtc == null || r.ClaimRetryAtUtc <= now) && !r.TicketSuspended
                && (r.Status == RegistrationStatus.PendingApproval || r.Status == RegistrationStatus.Confirmed)
                && db.RaceEvents.Any(e => e.Id == r.EventId && e.Status != RaceEventStatus.Cancelled))
            .OrderBy(r => r.ClaimQueuedAtUtc).Take(25).ToListAsync(ct);
        foreach (var reg in jobs)
        {
            var leased = await db.Registrations.Where(r => r.Id == reg.Id && r.TicketRevision == reg.TicketRevision
                && r.ParticipantUserId == reg.ParticipantUserId && r.ClaimSentAtUtc == null
                && (r.Status == RegistrationStatus.PendingApproval || r.Status == RegistrationStatus.Confirmed)
                && (r.ClaimRetryAtUtc == null || r.ClaimRetryAtUtc <= now))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.ClaimRetryAtUtc, now.AddMinutes(2)), ct);
            if (leased == 0) continue;
            // Vé đã nằm trong tài khoản thì mở thẳng trang vé; chưa có tài khoản thì gửi link nhận vé.
            var message = reg.ParticipantUserId.HasValue
                ? RegistrationEmailTemplates.TicketInAccount(reg,
                    await db.RaceEvents.Where(e => e.Id == reg.EventId).Select(e => e.Name).FirstAsync(ct),
                    new Uri(origin, $"/my-registrations/{reg.Id}"))
                : RegistrationEmailTemplates.TicketClaim(reg,
                    new Uri(origin, "/claim-ticket#" + TicketClaimLink.Create(reg.Id, reg.TicketRevision!.Value, config)));
            await sender.SendAsync(message, ct);
            await db.Registrations.Where(r => r.Id == reg.Id && r.TicketRevision == reg.TicketRevision)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.ClaimSentAtUtc, DateTime.UtcNow), ct);
        }
    }
}
