using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Finance.Application.Dashboard;
using RaceDay.Modules.Payment.Contracts.Payments;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Modules.Payment.Infrastructure.Finance;
using RaceDay.Modules.Payment.Infrastructure.Persistence;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Dashboard;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Dashboard.Tests;

public class TransactionHistoryTests
{
    private static readonly DateOnly Day = new(2026, 11, 30);
    private static readonly DashboardDateRange Range = new(Day, Day);
    private static void Set(object item, string name, object value) => item.GetType().GetProperty(name)!.SetValue(item, value);

    [Fact]
    public async Task History_FiltersScopeAndSuccessfulCashFlow_PaginatesAndMatchesRevenue()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var registrationId = Guid.NewGuid();
        var paid = PaymentOrder.Create(registrationId, Guid.NewGuid(), 100000, "VND", 1);
        paid.MarkPaid("charge-1", """{"code":"00","desc":"success","data":{"description":"PAYOS VE 21KM"}}""");
        Set(paid, "PaidAtUtc", Range.FromUtc);
        var refund = paid.MarkRefunded(50000, "refund-1", """{"data":{"transactions":[{"description":"HOAN VE 21KM"}]}}""");
        Set(refund, "CreatedAtUtc", Range.FromUtc.AddHours(1));
        paid.AddTransaction(PaymentTransaction.Create(paid.Id, "failed-refund", null, "refund", PaymentTransactionStatus.Failed, 999, null));
        paid.AddTransaction(PaymentTransaction.Create(paid.Id, "link", null, "create_link", PaymentTransactionStatus.Created, 100000, null));
        var pending = PaymentOrder.Create(registrationId, Guid.NewGuid(), 900000, "VND", 2);
        var foreign = PaymentOrder.Create(Guid.NewGuid(), Guid.NewGuid(), 900000, "VND", 3);
        foreign.MarkPaid("foreign", null);
        Set(foreign, "PaidAtUtc", Range.FromUtc);
        var package = PaymentOrder.CreateForPackage(Guid.NewGuid(), Guid.NewGuid(), 900000, 0, null, "VND", 4);
        package.MarkPaid("package", null);
        Set(package, "PaidAtUtc", Range.FromUtc);
        var boundary = PaymentOrder.Create(registrationId, Guid.NewGuid(), 900000, "VND", 5);
        boundary.MarkPaid("boundary", null);
        Set(boundary, "PaidAtUtc", Range.ToUtcExclusive);
        db.PaymentOrders.AddRange(paid, pending, foreign, package, boundary);
        await db.SaveChangesAsync();

        var reader = new PaymentHistoryQuery(db);
        var first = await reader.ReadAsync([registrationId], Range.FromUtc, Range.ToUtcExclusive, 1, 1, default);
        var second = await reader.ReadAsync([registrationId], Range.FromUtc, Range.ToUtcExclusive, 2, 1, default);
        Assert.Equal(2, first.TotalCount);
        Assert.Equal("refund", Assert.Single(first.Items).Type);
        Assert.Equal("refund-1", first.Items[0].Reference);
        Assert.Equal("HOAN VE 21KM", first.Items[0].Description);
        Assert.Equal("charge", Assert.Single(second.Items).Type);
        Assert.Equal(Range.FromUtc, second.Items[0].OccurredAtUtc);
        Assert.Equal(paid.UserId, second.Items[0].UserId);
        Assert.Equal("PAYOS VE 21KM", second.Items[0].Description);
        Assert.Empty((await reader.ReadAsync([registrationId], Range.FromUtc, Range.ToUtcExclusive, 3, 1, default)).Items);
        Assert.Equal(0, (await reader.ReadAsync([], Range.FromUtc, Range.ToUtcExclusive, 1, 10, default)).TotalCount);
        var revenue = await new PaymentRevenueQuery(db).ReadAsync([registrationId], Range.FromUtc, Range.ToUtcExclusive, default);
        Assert.Equal(revenue.Sum(x => x.Collected), second.Items[0].Amount);
        Assert.Equal(revenue.Sum(x => x.Refunded), first.Items[0].Amount);
    }

    [Fact]
    public async Task Handler_EnrichesRegistrantAndEvent_AndSignsRefunds()
    {
        var owner = Guid.NewGuid();
        var user = Substitute.For<ICurrentUserAccessor>();
        user.UserId.Returns(owner);
        var registrationId = Guid.NewGuid();
        var scope = Substitute.For<IOrganizerRegistrationScopeQuery>();
        scope.ListIdsAsync(owner, null, default).Returns(new[] { registrationId });
        scope.ReadDetailsAsync(owner, Arg.Any<IReadOnlyList<Guid>>(), default).Returns(new[] {
            new OrganizerRegistrationInfo(registrationId, Guid.NewGuid(), "Giải A", "21 km", "Nguyễn Văn An", "an@example.test") });
        var payments = Substitute.For<IPaymentHistoryQuery>();
        payments.ReadAsync(Arg.Is<IReadOnlyList<Guid>>(x => x.SequenceEqual(new[] { registrationId })),
            Range.FromUtc, Range.ToUtcExclusive, 1, 10, default).Returns(new PaymentHistoryPage([
                new(Guid.NewGuid(), Guid.NewGuid(), registrationId, Guid.NewGuid(), "refund", 50000, "VND", Range.FromUtc, "refund-1"),
                new(Guid.NewGuid(), Guid.NewGuid(), registrationId, Guid.NewGuid(), "charge", 100000, "VND", Range.FromUtc, "charge-1", "PAYOS VE 21KM")], 2));
        var handler = new GetOrganizerTransactionsQueryHandler(Substitute.For<IEventFinanceQuery>(), scope, payments, user);
        var result = await handler.Handle(new(null, Day, Day), default);
        Assert.Equal(new decimal[] { -50000, 100000 }, result.Items.Select(x => x.Amount));
        Assert.Equal("Hoàn tiền vé", result.Items[0].Description);
        Assert.Equal("PAYOS VE 21KM", result.Items[1].Description);
        Assert.All(result.Items, x => {
            Assert.Equal("Nguyễn Văn An", x.RegistrantName);
            Assert.Equal("Giải A", x.EventName);
            Assert.Equal("21 km", x.DistanceName);
        });
    }

    [Theory]
    [InlineData("{\"data\":{\"description\":\"VQR ABC123\"}}", "VQR ABC123")]
    [InlineData("{\"description\":\"Nội dung chuyển khoản\"}", "Nội dung chuyển khoản")]
    [InlineData("{\"data\":{\"transactions\":[{\"description\":\"LAN 1\"},{\"description\":\"LAN 2\"},{\"description\":\"LAN 1\"}]}}", "LAN 1; LAN 2")]
    [InlineData("{\"data\":{\"description\":\" \",\"transactions\":[null,{}, {\"description\":\"SYNC PAYMENT\"}]}}", "SYNC PAYMENT")]
    [InlineData("{\"desc\":\"success\",\"data\":{\"description\":123}}", null)]
    [InlineData("{\"data\":{\"transactions\":[]}}", null)]
    [InlineData("{\"data\":null}", null)]
    [InlineData("null", null)]
    [InlineData("[]", null)]
    [InlineData("invalid-json", null)]
    [InlineData(null, null)]
    public async Task History_ReadsSavedPayOsDescription_WithoutUsingLinkOrStatusMessage(string? raw, string? expected)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var registrationId = Guid.NewGuid();
        var paid = PaymentOrder.Create(registrationId, Guid.NewGuid(), 100000, "VND", 1);
        paid.AddTransaction(PaymentTransaction.Create(paid.Id, "create-1", null, "create_link",
            PaymentTransactionStatus.Created, 100000, """{"data":{"description":"LINK REQUEST DESCRIPTION"}}"""));
        paid.MarkPaid("charge-1", raw);
        Set(paid, "PaidAtUtc", Range.FromUtc);
        db.PaymentOrders.Add(paid);
        await db.SaveChangesAsync();
        var result = await new PaymentHistoryQuery(db).ReadAsync([registrationId], Range.FromUtc, Range.ToUtcExclusive, 1, 10, default);
        Assert.Equal(expected, Assert.Single(result.Items).Description);
    }

    [Fact]
    public async Task Handler_DeniesForeignEventAndAnonymousUserBeforeReadingTransactions()
    {
        var owner = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var user = Substitute.For<ICurrentUserAccessor>();
        user.UserId.Returns(owner);
        var events = Substitute.For<IEventFinanceQuery>();
        events.GetEventAsync(eventId, default).Returns(new EventFinanceInfo(eventId, "Foreign", Guid.NewGuid(), "approved", Day, null, null, null, null, null, null));
        var scope = Substitute.For<IOrganizerRegistrationScopeQuery>();
        var payments = Substitute.For<IPaymentHistoryQuery>();
        var handler = new GetOrganizerTransactionsQueryHandler(events, scope, payments, user);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(eventId, Day, Day), default));
        user.UserId.Returns((Guid?)null);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(null, Day, Day), default));
        Assert.Empty(scope.ReceivedCalls());
        Assert.Empty(payments.ReceivedCalls());
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(int.MaxValue, 100)]
    public async Task Handler_RejectsInvalidPagination(int page, int pageSize)
    {
        var user = Substitute.For<ICurrentUserAccessor>();
        user.UserId.Returns(Guid.NewGuid());
        var payments = Substitute.For<IPaymentHistoryQuery>();
        var handler = new GetOrganizerTransactionsQueryHandler(Substitute.For<IEventFinanceQuery>(),
            Substitute.For<IOrganizerRegistrationScopeQuery>(), payments, user);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(null, Day, Day, page, pageSize), default));
        Assert.Empty(payments.ReceivedCalls());
    }
}
