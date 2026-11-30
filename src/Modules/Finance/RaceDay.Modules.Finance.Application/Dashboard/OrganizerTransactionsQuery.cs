using MediatR;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Dashboard;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.Application.Dashboard;

public sealed record OrganizerTransactionDto(Guid Id, Guid PaymentId, Guid RegistrationId, Guid UserId,
    string Type, decimal Amount, string Currency, DateTime OccurredAtUtc, string? Reference,
    Guid EventId, string EventName, string DistanceName, string RegistrantName, string RegistrantEmail,
    string Description);
public sealed record OrganizerTransactionsDto(IReadOnlyList<OrganizerTransactionDto> Items,
    int TotalCount, int Page, int PageSize);
public sealed record GetOrganizerTransactionsQuery(Guid? EventId, DateOnly? From, DateOnly? To,
    int Page = 1, int PageSize = 10) : IRequest<OrganizerTransactionsDto>;

public sealed class GetOrganizerTransactionsQueryHandler(IEventFinanceQuery events,
    IOrganizerRegistrationScopeQuery registrations, IPaymentHistoryQuery payments, ICurrentUserAccessor user)
    : IRequestHandler<GetOrganizerTransactionsQuery, OrganizerTransactionsDto>
{
    public async Task<OrganizerTransactionsDto> Handle(GetOrganizerTransactionsQuery request, CancellationToken ct)
    {
        var userId = user.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (request.Page < 1 || request.PageSize is < 1 or > 100
            || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
            throw new DomainException("Trang phải từ 1 và số giao dịch mỗi trang từ 1 đến 100.");
        var range = DashboardDateRange.Create(request.From, request.To, DateTime.UtcNow);
        if (request.EventId.HasValue)
        {
            var race = await events.GetEventAsync(request.EventId.Value, ct);
            if (race is null || race.OrganizerUserId != userId)
                throw new DomainException("Không tìm thấy giải thuộc quyền quản lý của bạn.");
        }
        var ids = await registrations.ListIdsAsync(userId, request.EventId, ct);
        var page = await payments.ReadAsync(ids, range.FromUtc, range.ToUtcExclusive, request.Page, request.PageSize, ct);
        var details = (await registrations.ReadDetailsAsync(userId,
            page.Items.Select(x => x.RegistrationId).Distinct().ToArray(), ct)).ToDictionary(x => x.RegistrationId);
        var items = page.Items.Where(x => details.ContainsKey(x.RegistrationId)).Select(x =>
        {
            var registration = details[x.RegistrationId];
            return new OrganizerTransactionDto(x.Id, x.PaymentId, x.RegistrationId, x.UserId, x.Type,
                x.Type == "refund" ? -x.Amount : x.Amount, x.Currency, x.OccurredAtUtc, x.Reference,
                registration.EventId, registration.EventName, registration.DistanceName,
                registration.RegistrantName, registration.RegistrantEmail,
                x.Description ?? (x.Type == "refund" ? "Hoàn tiền vé" : "Thanh toán vé"));
        }).ToArray();
        return new(items, page.TotalCount, request.Page, request.PageSize);
    }
}
