using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Packages;
using RaceDay.Modules.Event.Domain.Packages;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class PackageOptionWindowAndConstraintsTests
{
    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }

    private static readonly DateTime Now = new(2027, 2, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Option_Rejects_EffectiveTo_Before_Or_Equal_EffectiveFrom()
    {
        Assert.Throws<DomainException>(() =>
            PackageDurationOption.Create("3 tháng", 3, 2_000_000m, 3, Now, Now));
        Assert.Throws<DomainException>(() =>
            PackageDurationOption.Create("3 tháng", 3, 2_000_000m, 3, Now, Now.AddMinutes(-1)));
        Assert.Throws<DomainException>(() =>
            PackageCapacityOption.Create("100 VĐV", 100, 500_000m, 100, Now, Now));
    }

    [Fact]
    public void Option_IsAvailableAt_Respects_Status_And_Time_Window()
    {
        var option = PackageDurationOption.Create(
            "Khuyến mãi 3 tháng", 3, 2_000_000m, 3,
            effectiveFromUtc: Now.AddDays(-1),
            effectiveToUtc: Now.AddDays(5));

        Assert.False(option.IsAvailableAt(Now.AddDays(-2)));
        Assert.True(option.IsAvailableAt(Now));
        Assert.False(option.IsAvailableAt(Now.AddDays(5)));
        Assert.False(option.IsAvailableAt(Now.AddDays(6)));

        option.Deactivate();
        Assert.False(option.IsAvailableAt(Now));
    }

    [Fact]
    public async Task Purchase_Preserves_Snapshot_Price_After_Option_Price_Changed_Or_Expired_Or_Hidden()
    {
        var clock = new FixedTimeProvider(Now);
        var duration = PackageDurationOption.Create("3 tháng", 3, 2_000_000m, 3, Now.AddDays(-2), Now.AddDays(2));
        var capacity = PackageCapacityOption.Create("100 VĐV", 100, 500_000m, 100, Now.AddDays(-2), Now.AddDays(2));

        var durRepo = Substitute.For<IPackageDurationOptionRepository>();
        var capRepo = Substitute.For<IPackageCapacityOptionRepository>();
        var promoRepo = Substitute.For<IPromoCodeRepository>();
        var purchaseRepo = Substitute.For<IEventPackagePurchaseRepository>();
        var uow = Substitute.For<IEventUnitOfWork>();
        var currentUser = Substitute.For<ICurrentUserAccessor>();

        var userId = Guid.NewGuid();
        currentUser.UserId.Returns(userId);
        durRepo.GetActiveByMonthsAsync(3, Now, Arg.Any<CancellationToken>()).Returns(duration);
        capRepo.GetActiveByCapAsync(100, Now, Arg.Any<CancellationToken>()).Returns(capacity);

        EventPackagePurchase? saved = null;
        purchaseRepo.AddAsync(Arg.Do<EventPackagePurchase>(p => saved = p), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var pricing = new PackagePricingService(durRepo, capRepo, promoRepo, clock);
        var handler = new CreatePackagePurchaseCommandHandler(purchaseRepo, pricing, currentUser, uow);

        var dto = await handler.Handle(
            new CreatePackagePurchaseCommand("RaceDay Club", "Giới thiệu", "Hà Nội", null, 3, 100, null),
            CancellationToken.None);

        Assert.NotNull(saved);
        Assert.Equal(2_000_000m, dto.BasePrice);
        Assert.Equal(500_000m, dto.CapacityFee);
        Assert.Equal(2_500_000m, dto.TotalAmount);

        // Manager changes price, expires window, and hides options afterwards
        duration.Update(null, 3_500_000m, null, effectiveToUtc: Now.AddMinutes(-1));
        duration.Deactivate();
        capacity.Update(null, 900_000m, null, effectiveToUtc: Now.AddMinutes(-1));
        capacity.Deactivate();

        // Snapshot on purchase remains intact!
        Assert.Equal(2_000_000m, saved!.BasePrice);
        Assert.Equal(500_000m, saved.CapacityFee);
        Assert.Equal(2_500_000m, saved.TotalAmount);
        Assert.Equal(3, saved.DurationMonths);
        Assert.Equal(100, saved.ParticipantCap);
    }

    [Fact]
    public async Task QuoteAsync_Rejects_Expired_Or_Future_Option()
    {
        var clock = new FixedTimeProvider(Now);
        var durRepo = Substitute.For<IPackageDurationOptionRepository>();
        var capRepo = Substitute.For<IPackageCapacityOptionRepository>();
        var promoRepo = Substitute.For<IPromoCodeRepository>();

        durRepo.GetActiveByMonthsAsync(3, Now, Arg.Any<CancellationToken>()).Returns((PackageDurationOption?)null);

        var pricing = new PackagePricingService(durRepo, capRepo, promoRepo, clock);

        await Assert.ThrowsAsync<DomainException>(() => pricing.QuoteAsync(3, 100));
    }

    [Fact]
    public async Task DeleteDuration_Blocks_When_Used_By_Purchases()
    {
        var clock = new FixedTimeProvider(Now);
        var opt1 = PackageDurationOption.Create("1 tháng", 1, 1_000_000m, 1);
        var opt2 = PackageDurationOption.Create("3 tháng", 3, 2_500_000m, 3);

        var repo = Substitute.For<IPackageDurationOptionRepository>();
        var purchases = Substitute.For<IEventPackagePurchaseRepository>();
        var uow = Substitute.For<IEventUnitOfWork>();

        repo.GetByIdAsync(opt1.Id, Arg.Any<CancellationToken>()).Returns(opt1);
        repo.ListAllAsync(Arg.Any<CancellationToken>()).Returns([opt1, opt2]);
        purchases.CountByDurationMonthsAsync(1, Arg.Any<CancellationToken>()).Returns(2);

        var handler = new DeletePackageDurationCommandHandler(repo, purchases, uow, clock);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new DeletePackageDurationCommand(opt1.Id), CancellationToken.None));
        Assert.Contains("2 đơn đăng ký", ex.Message);
        repo.DidNotReceive().Remove(Arg.Any<PackageDurationOption>());
    }

    [Fact]
    public async Task DeleteDuration_Allows_When_Unused_And_Another_Available_Exists()
    {
        var clock = new FixedTimeProvider(Now);
        var opt1 = PackageDurationOption.Create("1 tháng", 1, 1_000_000m, 1);
        var opt2 = PackageDurationOption.Create("3 tháng", 3, 2_500_000m, 3);

        var repo = Substitute.For<IPackageDurationOptionRepository>();
        var purchases = Substitute.For<IEventPackagePurchaseRepository>();
        var uow = Substitute.For<IEventUnitOfWork>();

        repo.GetByIdAsync(opt1.Id, Arg.Any<CancellationToken>()).Returns(opt1);
        repo.ListAllAsync(Arg.Any<CancellationToken>()).Returns([opt1, opt2]);
        purchases.CountByDurationMonthsAsync(1, Arg.Any<CancellationToken>()).Returns(0);

        var handler = new DeletePackageDurationCommandHandler(repo, purchases, uow, clock);
        await handler.Handle(new DeletePackageDurationCommand(opt1.Id), CancellationToken.None);

        repo.Received(1).Remove(opt1);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hide_Or_Expire_Or_Delete_Last_Available_Option_Is_Blocked()
    {
        var clock = new FixedTimeProvider(Now);
        var onlyActive = PackageCapacityOption.Create("50 VĐV", 50, 200_000m, 50);
        var alreadyHidden = PackageCapacityOption.Create("100 VĐV", 100, 500_000m, 100);
        alreadyHidden.Deactivate();

        var repo = Substitute.For<IPackageCapacityOptionRepository>();
        var purchases = Substitute.For<IEventPackagePurchaseRepository>();
        var uow = Substitute.For<IEventUnitOfWork>();

        repo.GetByIdAsync(onlyActive.Id, Arg.Any<CancellationToken>()).Returns(onlyActive);
        repo.ListAllAsync(Arg.Any<CancellationToken>()).Returns([onlyActive, alreadyHidden]);
        purchases.CountByParticipantCapAsync(50, Arg.Any<CancellationToken>()).Returns(0);

        // Cannot hide last available
        var updateHandler = new UpdatePackageCapacityCommandHandler(repo, purchases, uow, clock);
        await Assert.ThrowsAsync<DomainException>(() =>
            updateHandler.Handle(new UpdatePackageCapacityCommand(onlyActive.Id, null, null, null, Active: false), CancellationToken.None));

        // Reset entity to active and test expiring it via EffectiveToUtc
        var onlyActive2 = PackageCapacityOption.Create("50 VĐV", 50, 200_000m, 50);
        repo.GetByIdAsync(onlyActive2.Id, Arg.Any<CancellationToken>()).Returns(onlyActive2);
        repo.ListAllAsync(Arg.Any<CancellationToken>()).Returns([onlyActive2, alreadyHidden]);

        await Assert.ThrowsAsync<DomainException>(() =>
            updateHandler.Handle(
                new UpdatePackageCapacityCommand(onlyActive2.Id, null, null, null, null, EffectiveToUtc: Now.AddMinutes(-5)),
                CancellationToken.None));

        // Cannot delete last available even with 0 purchases
        var onlyActive3 = PackageCapacityOption.Create("50 VĐV", 50, 200_000m, 50);
        repo.GetByIdAsync(onlyActive3.Id, Arg.Any<CancellationToken>()).Returns(onlyActive3);
        repo.ListAllAsync(Arg.Any<CancellationToken>()).Returns([onlyActive3, alreadyHidden]);
        var deleteHandler = new DeletePackageCapacityCommandHandler(repo, purchases, uow, clock);

        await Assert.ThrowsAsync<DomainException>(() =>
            deleteHandler.Handle(new DeletePackageCapacityCommand(onlyActive3.Id), CancellationToken.None));
    }
}
