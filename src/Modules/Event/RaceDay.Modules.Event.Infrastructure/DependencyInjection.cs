using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Application.Packages;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Packages;
using RaceDay.Modules.Event.Domain.Supplies;
using RaceDay.Modules.Event.Infrastructure.Events;
using RaceDay.Modules.Event.Infrastructure.Notifications;
using RaceDay.Modules.Event.Infrastructure.Packages;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Persistence.Repositories;
using RaceDay.Modules.Event.Infrastructure.Repositories;

namespace RaceDay.Modules.Event.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddEventInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<RaceDay.Modules.Event.Contracts.Simulation.ISimulationJournalStore,
            RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationJournalStore>();
        services.AddDbContext<EventDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("Postgres"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "event")));

        services.AddScoped<RaceDay.Modules.Event.Application.Dashboard.IOrganizerDashboardReader, OrganizerDashboardReader>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Finance.IOrganizerRegistrationScopeQuery,
            RaceDay.Modules.Event.Infrastructure.Finance.OrganizerRegistrationScopeQuery>();
        services.AddScoped<IRaceEventRepository, RaceEventRepository>();
        services.AddScoped<IEventRegistrationRepository, EventRegistrationRepository>();
        services.AddScoped<IRegistrationGroupRepository, RegistrationGroupRepository>();
        services.AddScoped<IRaceStatusChangeRepository, RaceStatusChangeRepository>();
        services.AddScoped<IRegistrationCheckpointPassageRepository, RegistrationCheckpointPassageRepository>();
        services.AddScoped<IEventPackagePurchaseRepository, EventPackagePurchaseRepository>();
        services.AddScoped<IPromoCodeRepository, PromoCodeRepository>();
        services.AddScoped<IPackageDurationOptionRepository, PackageDurationOptionRepository>();
        services.AddScoped<IPackageCapacityOptionRepository, PackageCapacityOptionRepository>();
        services.AddScoped<IEventStaffMemberRepository, EventStaffMemberRepository>();
        services.AddScoped<IOrganizerStaffRepository, OrganizerStaffRepository>();
        services.AddScoped<IEventSupplyItemRepository, EventSupplyItemRepository>();
        services.AddScoped<IEventSuspensionRepository, EventSuspensionRepository>();
        services.AddScoped<RaceDay.Modules.Event.Application.Prizes.IPrizeDisputeReader, PrizeDisputeReader>();
        services.AddScoped<IEventReportRepository, EventReportRepository>();
        services.AddScoped<IEventPrizeRepository, EventPrizeRepository>();
        services.AddScoped<RaceDay.Modules.Event.Application.Prizes.IPrizeEvidenceStore, PrizeEvidenceStore>();
        services.AddScoped<RaceDay.Modules.Event.Application.Prizes.PrizeEvidenceService>();
        services.AddScoped<IEventPrizeAwardRepository, EventPrizeAwardRepository>();
        services.AddScoped<IRecentJoinedEventQuery, RaceDay.Modules.Event.Infrastructure.Events.RecentJoinedEventQuery>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<PackagePricingService>();
        services.AddScoped<IEventUnitOfWork, EventUnitOfWork>();
        services.AddScoped<Registrations.TicketClaims>();
        services.AddScoped<RaceDay.Modules.Event.Application.Registrations.GroupMemberAccounts>();
        services.AddScoped<RaceDay.Modules.Event.Application.Registrations.IWaitingTicketClaimer, Registrations.WaitingTicketClaimer>();
        services.AddScoped<RaceDay.Modules.Iam.Contracts.Profiles.IClaimedRunnerProfileQuery,
            Registrations.ClaimedRunnerProfileQuery>();
        services.AddHostedService<Registrations.TicketClaimEmailWorker>();
        services.AddHostedService<Registrations.ExpiredKitPhotoWorker>();
        services.AddScoped<INotificationDispatchStore, EfNotificationDispatchStore>();
        services.AddScoped<IUserNotificationRepository, EfUserNotificationRepository>();
        services.AddScoped<RaceNotificationService>();
        services.AddScoped<RaceDay.Modules.Event.Application.Staff.StaffNotifier>();
        services.AddHostedService<PackageExpiryLockHostedService>();
        services.AddHostedService<RegistrationWindowHostedService>();
        services.AddHostedService<RegistrationSlotHoldExpiryHostedService>();
        services.AddHostedService<RaceNotificationHostedService>();
        services.AddScoped<RaceDay.Modules.Event.Application.Registrations.IRegistrationTimelineQuery, RaceDay.Modules.Event.Infrastructure.Registrations.RegistrationTimelineQuery>();
        services.AddSingleton<RaceDay.Modules.Event.Infrastructure.Registrations.RaceStartMonitor>();
        services.AddHostedService(sp => sp.GetRequiredService<RaceDay.Modules.Event.Infrastructure.Registrations.RaceStartMonitor>());
        services.AddHostedService<RaceDay.Modules.Event.Infrastructure.Registrations.DistanceCutoffMonitor>();
        services.AddScoped<IEventComplaintRepository, EventComplaintRepository>();
        services.AddScoped<ICertificatePdfService, QuestPdfCertificateQuery>();
        services.AddScoped<ILeaderboardPdfService, QuestPdfLeaderboardService>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Registrations.IRegistrationGroupCheckoutInfoQuery,
            RaceDay.Modules.Event.Infrastructure.Registrations.RegistrationGroupCheckoutInfoQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Registrations.IRegistrationCheckoutInfoQuery,
            RaceDay.Modules.Event.Infrastructure.Registrations.RegistrationCheckoutInfoQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Packages.IPackageCheckoutInfoQuery,
            PackageCheckoutInfoQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventDistanceAccessQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventDistanceAccessQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventOrganizerAccessQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventOrganizerAccessQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventStaffAccessQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventStaffAccessQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IPhotoComplaintForwarder,
            RaceDay.Modules.Event.Infrastructure.Events.PhotoComplaintForwarder>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventPositioningAccessQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventStaffAccessQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventBibRosterQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventBibRosterQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IRunnerRaceDayQuery,
            RaceDay.Modules.Event.Infrastructure.Events.RunnerRaceDayQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventSosOpsAccessQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventSosOpsAccessQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventRegistrationRaceQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventRegistrationRaceQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IBroomDnfWriter,
            RaceDay.Modules.Event.Infrastructure.Events.BroomDnfWriter>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IRegistrationChipStartRecorder,
            RaceDay.Modules.Event.Infrastructure.Events.RegistrationChipStartRecorder>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IRegistrationChipFinishRecorder,
            RaceDay.Modules.Event.Infrastructure.Events.RegistrationChipFinishRecorder>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventStaffAssignmentQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventStaffAssignmentQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventCheckpointQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventCheckpointQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IActiveRaceStaffCheckpointQuery,
            RaceDay.Modules.Event.Infrastructure.Events.ActiveRaceStaffCheckpointQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventCheckpointSync,
            RaceDay.Modules.Event.Application.Events.Checkpoints.EventCheckpointSync>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IEventCutoffScheduleQuery,
            RaceDay.Modules.Event.Infrastructure.Events.EventCutoffScheduleQuery>();
        services.AddSingleton<RaceDay.Modules.Event.Contracts.Simulation.ISimulationDemoGate,
            RaceDay.Modules.Event.Infrastructure.Simulation.ConfigurationSimulationDemoGate>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Simulation.ISimulationCandidateQuery,
            RaceDay.Modules.Event.Infrastructure.Simulation.SimulationCandidateQuery>();
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.ISimulationResultsPublicationQuery,
            RaceDay.Modules.Event.Infrastructure.Simulation.SimulationResultsPublicationQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Simulation.ISimulationRaceLifecycle,
            RaceDay.Modules.Event.Application.Simulation.SimulationRaceLifecycle>();
        services.AddScoped<RaceDay.Modules.Event.Application.Registrations.DistanceCloseOut>();
        services.AddScoped<RaceDay.Modules.Event.Application.Registrations.IDistanceCompletion,
            RaceDay.Modules.Event.Application.Registrations.DistanceCompletion>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Events.IDistanceFinisher,
            RaceDay.Modules.Event.Application.Registrations.DistanceCompletion>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Simulation.ISimulationOfficialStartSource,
            RaceDay.Modules.Event.Infrastructure.Simulation.SimulationOfficialStartSource>();
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.ISimulationFinishWriter,
            RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationFinishWriter>();
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.ISimulationStatusWriter,
            RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationStatusWriter>();
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.ISimulationPassageWriter,
            RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationPassageWriter>();
        services.AddScoped<RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationHistoryStore>();
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.ISimulationHistoryLookup>(
            sp => sp.GetRequiredService<RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationHistoryStore>());
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.ISimulationHistoryLifecycle>(
            sp => sp.GetRequiredService<RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationHistoryStore>());
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.IOfficialRegistrationSnapshotQuery>(
            sp => sp.GetRequiredService<RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationHistoryStore>());
        services.AddScoped<RaceDay.Modules.Event.Application.Simulation.ISimulationAtomicFinishWriter,
            RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationAtomicFinishWriter>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Simulation.ISimulationHistoryReadQuery,
            RaceDay.Modules.Event.Infrastructure.Simulation.EfSimulationHistoryReadQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Simulation.ISimulationResultCommitPort,
            RaceDay.Modules.Event.Application.Simulation.SimulationResultCommitter>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Simulation.ICheckpointResultExportStore,
            RaceDay.Modules.Event.Infrastructure.Simulation.EfCheckpointResultExportStore>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Finance.IEventFinanceQuery,
            RaceDay.Modules.Event.Infrastructure.Finance.EventFinanceQuery>();
        services.AddScoped<RaceDay.Modules.Event.Contracts.Finance.IRegistrationCapacityPort,
            RaceDay.Modules.Event.Infrastructure.Finance.RegistrationCapacityPort>();
        services.AddHostedService<EventDataSeeder>();
        return services;
    }
}

public sealed class EventDataSeeder(
    IServiceScopeFactory scopeFactory,
    ILogger<EventDataSeeder> logger) : IHostedService
{
    // Stable demo ids — FE / smoke can deep-link. aaa1 = flagship Viet run (Quy Nhơn).
    private static readonly Guid DemoOrganizerId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"); // cuong.le@raceday.vn
    private static readonly Guid DemoEventQuyNhonId = Guid.Parse("11111111-aaaa-4aaa-8aaa-aaaaaaaaaaa1");
    private static readonly Guid DemoEventSapaId = Guid.Parse("11111111-aaaa-4aaa-8aaa-aaaaaaaaaaa2");
    private static readonly Guid DemoDist5k = Guid.Parse("22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb1");
    private static readonly Guid DemoDist10k = Guid.Parse("22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb2");
    private static readonly Guid DemoDist21k = Guid.Parse("22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb4");
    private static readonly Guid DemoDist42k = Guid.Parse("22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb5");
    private static readonly Guid DemoDistSapa21k = Guid.Parse("22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb3");

    private const string BannerQuyNhon =
        "https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-banners/20261010153523-b062278b2115439abd42da13aa689368.JPG";
    private const string DocQuyNhon =
        "https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/event-docs/20261006082053-8e6f2c0a95404763801228bfaf40ec93.docx";
    private const string HealthCert =
        "https://pub-36bb0ea536ef493b9c291b1bf1ec2e20.r2.dev/health-certs/20261009085141-ef89453832cd486a8e2d275de30c8a6c.png";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
            await EnsureNotificationDispatchesTableAsync(db, cancellationToken);
            try
            {
                await SeedPromoCodesAsync(db, cancellationToken);
                await SeedPackageOptionsAsync(db, cancellationToken);

                // Demo Quy Nhon/Sa Pa + leaderboard: tắt mặc định — dùng deploy/scripts/clear-and-seed
                // (RaceDay Grand Marathon). Bật lại: Event__SeedDemoEvents=true
                // Default false — clear-and-seed owns demo data. Opt-in: Event__SeedDemoEvents=true
                var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
                var seedDemo = bool.TryParse(cfg["Event:SeedDemoEvents"], out var demoFlag) && demoFlag;
                if (seedDemo)
                {
                    try
                    {
                        await SeedDemoEventsAsync(db, cancellationToken);
                        await SeedLeaderboardDataAsync(db, cancellationToken);
                    }
                    catch (Exception demoEx)
                    {
                        logger.LogError(demoEx, "Event demo/leaderboard seed failed (tiếp tục supplies seed).");
                    }
                }

                await NormalizeDistanceLeaderboardTypesAsync(db, cancellationToken);
                await SeedDemoSuppliesAsync(db, cancellationToken);
                logger.LogInformation(
                    "Event schema migrated + promo/package/supplies seed checked (SeedDemoEvents={SeedDemo}).",
                    seedDemo);
            }
            catch (Exception seedEx)
            {
                // Không kill host vì seed — API vẫn chạy (tránh "waiting for API" treo).
                logger.LogError(seedEx, "Event demo seed failed (API vẫn start).");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Event database migrate failed.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Backfill Type chip BXH từ km (road/5K/21K… → 5KM/HM). Không đụng DistanceKm / map.
    /// </summary>
    private static async Task NormalizeDistanceLeaderboardTypesAsync(EventDbContext db, CancellationToken ct)
    {
        var rows = await db.Distances.ToListAsync(ct);
        var changed = 0;
        foreach (var d in rows)
        {
            var next = DistanceLeaderboardTypes.Normalize(d.Type, d.DistanceKm);
            if (string.Equals(d.Type, next, StringComparison.Ordinal))
                continue;
            d.UpdateDetails(d.Name, d.DistanceKm, d.Capacity, d.Price, d.StartAt, d.EndAt, d.StartDate, d.EndDate, next, d.Color);
            changed++;
        }

        if (changed > 0)
            await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Seed vật phẩm tiếp tế mặc định (khớp FE DEFAULT_SUPPLIES / screenshot) cho mọi giải
    /// chưa có dòng nào — idempotent.
    /// </summary>
    private static async Task SeedDemoSuppliesAsync(EventDbContext db, CancellationToken ct)
    {
        var eventIds = await db.RaceEvents.AsNoTracking().Select(x => x.Id).ToListAsync(ct);
        if (eventIds.Count == 0)
        {
            return;
        }

        (string Name, int Qty, string Notes)[] defaults =
        [
            ("Nước khoáng thiên nhiên 500ml", 80,
                "Thùng 24 chai. Phân bổ đồng đều cho các trạm tiếp nước."),
            ("Nước điện giải thể thao Pocari Sweat 500ml", 50,
                "Thùng 24 chai. Cần chuẩn bị thùng xốp ướp đá lạnh."),
            ("Chuối tiêu chín tiếp sức VĐV", 30,
                "Thùng 15kg quả chín vừa, chia đều cho trạm giữa và vạch đích."),
            ("Gel năng lượng chạy bộ thể thao", 12,
                "Thùng 24 gói. Kiểm tra hạn sử dụng trước khi giao nhận."),
            ("Bình xịt lạnh giảm đau & Dụng cụ y tế", 6,
                "Thùng 12 bình xịt lạnh + bông băng thun co giãn sơ cứu."),
        ];

        var added = 0;
        foreach (var eventId in eventIds)
        {
            if (await db.SupplyItems.AnyAsync(x => x.EventId == eventId, ct))
            {
                continue;
            }

            for (var i = 0; i < defaults.Length; i++)
            {
                var row = defaults[i];
                await db.SupplyItems.AddAsync(
                    EventSupplyItem.Create(eventId, row.Name, row.Qty, EventSupplyItem.DefaultUnit, row.Notes, i),
                    ct);
                added++;
            }
        }

        if (added > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task SeedPromoCodesAsync(EventDbContext db, CancellationToken ct)
    {
        var expiresAt = DateTime.UtcNow.AddYears(2);
        (string Code, decimal Percent)[] seeds =
        [
            ("RACEDAY10", 0.10m),
            ("RACEDAY20", 0.20m),
            ("RACEDAY50", 0.50m),
            ("RACEDAY99", 0.99m), // tránh total = 0 (BE/PayOS yêu cầu > 0)
        ];

        var added = 0;
        foreach (var (code, percent) in seeds)
        {
            if (await db.PromoCodes.AnyAsync(x => x.Code == code, ct))
            {
                continue;
            }

            db.PromoCodes.Add(PromoCode.Create(code, percent, expiresAt));
            added++;
        }

        if (added > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task SeedPackageOptionsAsync(EventDbContext db, CancellationToken ct)
    {
        if (!await db.PackageDurationOptions.AnyAsync(ct))
        {
            (string Name, int Months, decimal Price)[] durations =
            [
                ("1 tháng", 1, 1_000_000m),
                ("2 tháng", 2, 1_800_000m),
                ("3 tháng", 3, 2_500_000m),
                ("5 tháng", 5, 3_800_000m),
                ("6 tháng", 6, 4_500_000m),
                ("8 tháng", 8, 5_500_000m),
                ("10 tháng", 10, 6_500_000m),
                ("12 tháng", 12, 7_500_000m),
            ];
            foreach (var (name, months, price) in durations)
            {
                db.PackageDurationOptions.Add(PackageDurationOption.Create(name, months, price, months));
            }
        }

        if (!await db.PackageCapacityOptions.AnyAsync(ct))
        {
            (string Name, int Cap, decimal Fee)[] caps =
            [
                ("20 VĐV", 20, 0m),
                ("50 VĐV", 50, 200_000m),
                ("100 VĐV", 100, 500_000m),
                ("200 VĐV", 200, 1_200_000m),
                ("300 VĐV", 300, 2_000_000m),
                ("500 VĐV", 500, 3_500_000m),
                ("800 VĐV", 800, 5_500_000m),
                ("1.000 VĐV", 1000, 7_000_000m),
                ("2.000 VĐV", 2000, 12_000_000m),
            ];
            foreach (var (name, cap, fee) in caps)
            {
                db.PackageCapacityOptions.Add(PackageCapacityOption.Create(name, cap, fee, cap));
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedDemoEventsAsync(EventDbContext db, CancellationToken ct)
    {
        if (!await db.RaceEvents.AnyAsync(x => x.Id == DemoEventQuyNhonId, ct))
        {
            await CreateQuyNhonAsync(db, ct);
        }

        if (!await db.RaceEvents.AnyAsync(x => x.Id == DemoEventSapaId, ct))
        {
            await CreateSapaAsync(db, ct);
        }

        await EnsureQuyNhonDistancesAsync(db, ct);
    }

    /// <summary>
    /// Idempotent refresh for existing DBs (Docker volume giữ data cũ Đà Nẵng).
    /// Không đi qua UpdateDraftProfile (chỉ Draft/Rejected) — dùng ExecuteUpdate.
    /// </summary>
    private static async Task RefreshQuyNhonMediaAsync(EventDbContext db, CancellationToken ct)
    {
        await db.RaceEvents
            .Where(x => x.Id == DemoEventQuyNhonId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(e => e.Name, "VnExpress Marathon Quy Nhon 2026")
                    .SetProperty(e => e.Tagline, "Chạy đêm thành phố biển — VnExpress Marathon")
                    .SetProperty(e => e.BannerImage, BannerQuyNhon)
                    .SetProperty(e => e.Location, "Quy Nhơn, Bình Định")
                    .SetProperty(e => e.Description,
                        "Giải chạy Việt: VnExpress Marathon Quy Nhơn 2026. Cung đường ven biển, check-in QR, BIB điện tử. Seed FE/Admin với banner & hồ sơ trên R2.")
                    .SetProperty(e => e.TotalRunnersCap, 12000)
                    .SetProperty(e => e.EventDate, new DateOnly(2026, 6, 21))
                    .SetProperty(e => e.StartTime, new TimeOnly(4, 0))
                    .SetProperty(e => e.UpdatedAtUtc, DateTime.UtcNow),
                ct);

        // Owned GeoPoint / Weather — raw SQL (EF ExecuteUpdate limited on owned types)
        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE event.race_events
            SET coord_lat = 13.782967, coord_lng = 109.219663,
                weather_temp = '27°C', weather_condition = 'Đêm mát', weather_humidity = '78%',
                org_name = 'Ban tổ chức VnExpress Marathon Quy Nhơn',
                org_account_holder = COALESCE(org_account_holder, 'CONG TY RACE DAY'),
                org_account_number = COALESCE(org_account_number, '0123456789'),
                org_bank_name = COALESCE(org_bank_name, 'Vietcombank'),
                org_bank_branch = COALESCE(org_bank_branch, 'Quy Nhơn'),
                org_transfer_note = COALESCE(org_transfer_note, 'Giai ngan VnExpress Marathon Quy Nhon'),
                org_verified = true
            WHERE "Id" = {0}
            """,
            DemoEventQuyNhonId);

        await db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM event.event_documents WHERE "EventId" = {0};
            INSERT INTO event.event_documents
              ("Id","EventId","DocumentKey","Title","FileName","FileUrl","Required","UploadedAtUtc")
            VALUES
              ('33333333-cccc-4ccc-8ccc-ccccccccccc1', {0}, 'plan',
               'Hồ sơ / kế hoạch tổ chức',
               '20261006082053-8e6f2c0a95404763801228bfaf40ec93.docx',
               {1}, true, TIMESTAMPTZ '2026-01-16 00:00:00+00'),
              ('33333333-cccc-4ccc-8ccc-cccccccccc10', {0}, 'permit',
               'Giấy phép / hồ sơ đính kèm',
               '20261006082053-8e6f2c0a95404763801228bfaf40ec93.docx',
               {1}, true, TIMESTAMPTZ '2026-01-16 00:00:00+00')
            ON CONFLICT ("Id") DO UPDATE SET
              "FileUrl" = EXCLUDED."FileUrl",
              "FileName" = EXCLUDED."FileName",
              "Title" = EXCLUDED."Title";
            """,
            DemoEventQuyNhonId,
            DocQuyNhon);

        await db.Registrations
            .Where(x => x.Id == Guid.Parse("44444444-dddd-4ddd-8ddd-ddddddddddd2")
                        || x.Id == Guid.Parse("44444444-dddd-4ddd-8ddd-ddddddddddd1"))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.HealthCertFileName, "20261009085141-ef89453832cd486a8e2d275de30c8a6c.png")
                    .SetProperty(r => r.HealthCertUrl, HealthCert),
                ct);
    }

    private static async Task CreateQuyNhonAsync(EventDbContext db, CancellationToken ct)
    {
        var organizer = OrganizerInfo.Create(
            "Ban tổ chức VnExpress Marathon Quy Nhơn",
            "cuong.le@raceday.vn",
            "0904000004",
            "RaceDay Event Company",
            "https://raceday.vn",
            verified: true,
            accountHolder: "CONG TY RACE DAY",
            accountNumber: "0123456789",
            bankName: "Vietcombank",
            bankBranch: "Quy Nhơn",
            transferNote: "Giai ngan VnExpress Marathon Quy Nhon");

        var race = RaceEvent.CreateDraft(
            DemoOrganizerId,
            "VnExpress Marathon Quy Nhon 2026",
            "Quy Nhơn, Bình Định",
            new DateOnly(2026, 6, 21),
            new GeoPoint(13.782967, 109.219663),
            organizer,
            totalRunnersCap: 12000,
            tagline: "Chạy đêm thành phố biển — VnExpress Marathon",
            startTime: new TimeOnly(4, 0),
            description:
            "Giải chạy Việt: VnExpress Marathon Quy Nhơn 2026. Cung đường ven biển, check-in QR, BIB điện tử. Seed FE/Admin với banner & hồ sơ trên R2.",
            weather: null,
            bannerImage: BannerQuyNhon);

        SetId(race, DemoEventQuyNhonId);

        var distances = BuildQuyNhonDistances(race.Id);
        race.ReplaceDistances(distances);
        race.ReplaceDocuments([
            EventDocument.Create(
                race.Id, "plan", "Hồ sơ / kế hoạch tổ chức",
                "20261006082053-8e6f2c0a95404763801228bfaf40ec93.docx", DocQuyNhon, true),
            EventDocument.Create(
                race.Id, "permit", "Giấy phép / hồ sơ đính kèm",
                "20261006082053-8e6f2c0a95404763801228bfaf40ec93.docx", DocQuyNhon, true)
        ]);
        race.SubmitForApproval();
        race.Approve();
        race.OpenRegistration();

        db.RaceEvents.Add(race);
        await db.SaveChangesAsync(ct);
    }

    private static List<EventDistance> BuildQuyNhonDistances(Guid eventId)
    {
        var d5 = EventDistance.Create(eventId, "Fun Run 5K", 5, 4000, 450_000m, "#22c55e", type: "5KM", routeGeometryJson: "{}");
        SetId(d5, DemoDist5k);
        var d10 = EventDistance.Create(eventId, "City 10K", 10, 3500, 650_000m, "#0ea5e9", type: "10KM", routeGeometryJson: "{}");
        SetId(d10, DemoDist10k);
        var d21 = EventDistance.Create(eventId, "Half Marathon", 21.1, 2500, 990_000m, "#F59E0B", type: "HM", routeGeometryJson: "{}");
        SetId(d21, DemoDist21k);
        var d42 = EventDistance.Create(eventId, "Full Marathon", 42.195, 2000, 1_450_000m, "#EF4444", type: "M", routeGeometryJson: "{}");
        SetId(d42, DemoDist42k);
        return [d5, d10, d21, d42];
    }

    private static async Task EnsureQuyNhonDistancesAsync(EventDbContext db, CancellationToken ct)
    {
        if (!await db.RaceEvents.AnyAsync(x => x.Id == DemoEventQuyNhonId, ct))
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO event.event_distances (
                "Id", "EventId", "Type", "Name", "DistanceKm",
                "Capacity", "RegisteredCount", "Price", "Currency", "Color",
                "RouteGeometryJson"
            ) VALUES
            ('22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb1', {0}, '5K', 'Fun Run 5K', 5,
             4000, 0, 450000, 'VND', '#22c55e', '{{}}'::jsonb),
            ('22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb2', {0}, '10K', 'City 10K', 10,
             3500, 0, 650000, 'VND', '#0ea5e9', '{{}}'::jsonb),
            ('22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb4', {0}, '21K', 'Half Marathon', 21.1,
             2500, 0, 990000, 'VND', '#F59E0B', '{{}}'::jsonb),
            ('22222222-bbbb-4bbb-8bbb-bbbbbbbbbbb5', {0}, '42K', 'Full Marathon', 42.195,
             2000, 0, 1450000, 'VND', '#EF4444', '{{}}'::jsonb)
            ON CONFLICT ("Id") DO UPDATE SET
                "Name" = EXCLUDED."Name",
                "Price" = EXCLUDED."Price",
                "Type" = EXCLUDED."Type",
                "DistanceKm" = EXCLUDED."DistanceKm",
                "Capacity" = EXCLUDED."Capacity",
                "Color" = EXCLUDED."Color"
            """,
            DemoEventQuyNhonId);
    }

    private static async Task CreateSapaAsync(EventDbContext db, CancellationToken ct)
    {
        const string bannerSapa =
            "https://images.unsplash.com/photo-1476480862126-209bfaa8edc8?auto=format&fit=crop&w=1600&q=80";

        var organizerSapa = OrganizerInfo.Create(
            "Ban tổ chức RaceDay Sa Pa",
            "cuong.le@raceday.vn",
            "0904000004",
            "RaceDay Event Company",
            "https://raceday.vn",
            verified: true);

        var sapa = RaceEvent.CreateDraft(
            DemoOrganizerId,
            "Vietnam Mountain Marathon — Sa Pa (Demo)",
            "Sa Pa, Lào Cai",
            new DateOnly(2026, 12, 14),
            new GeoPoint(22.3364, 103.8438),
            organizerSapa,
            totalRunnersCap: 1900,
            tagline: "Trail núi Hoàng Liên Sơn",
            startTime: new TimeOnly(6, 0),
            description: "Demo trail Sa Pa — có bannerImage để FE card/carousel hiển thị ảnh thật.",
            weather: null,
            bannerImage: bannerSapa);

        SetId(sapa, DemoEventSapaId);
        var s21 = EventDistance.Create(
            sapa.Id, "Cloud Valley", 21, 800, 900_000m, "#F59E0B", type: "HM", routeGeometryJson: "{}");
        SetId(s21, DemoDistSapa21k);
        sapa.ReplaceDistances([s21]);
        sapa.ReplaceDocuments([
            EventDocument.Create(
                sapa.Id, "plan", "Hồ sơ / kế hoạch tổ chức",
                "20261006082053-8e6f2c0a95404763801228bfaf40ec93.docx", DocQuyNhon, true)
        ]);
        sapa.SubmitForApproval();
        sapa.Approve();
        sapa.OpenRegistration();
        db.RaceEvents.Add(sapa);
        await db.SaveChangesAsync(ct);
    }

    private static void SetId(object entity, Guid id)
    {
        var prop = entity.GetType().GetProperty("Id")
                   ?? throw new InvalidOperationException("Entity missing Id");
        prop.SetValue(entity, id);
    }

    private static async Task EnsureNotificationDispatchesTableAsync(EventDbContext db, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS event.notification_dispatches (
                id uuid PRIMARY KEY,
                dispatch_key varchar(240) NOT NULL,
                event_id uuid NULL,
                user_id uuid NOT NULL,
                notification_type varchar(60) NOT NULL,
                channel varchar(30) NOT NULL,
                sent_at_utc timestamptz NOT NULL
            );
            """,
            ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_notification_dispatches_dispatch_key"
                ON event.notification_dispatches (dispatch_key);
            """,
            ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_notification_dispatches_event_id"
                ON event.notification_dispatches (event_id);
            """,
            ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_notification_dispatches_user_id"
                ON event.notification_dispatches (user_id);
            """,
            ct);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS event.user_notifications (
                id uuid PRIMARY KEY,
                user_id uuid NOT NULL,
                event_id uuid NULL,
                category varchar(60) NOT NULL,
                title varchar(200) NOT NULL,
                body varchar(500) NOT NULL,
                click_url varchar(300) NULL,
                is_read boolean NOT NULL DEFAULT false,
                read_at_utc timestamptz NULL,
                created_at_utc timestamptz NOT NULL
            );
            """,
            ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_user_notifications_user_created"
                ON event.user_notifications (user_id, created_at_utc DESC);
            """,
            ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_user_notifications_user_unread"
                ON event.user_notifications (user_id, is_read);
            """,
            ct);
    }
    private static async Task SeedLeaderboardDataAsync(EventDbContext db, CancellationToken ct)
    {
        if (await db.Registrations.AnyAsync(r => r.EventId == DemoEventQuyNhonId
            && r.DistanceId == DemoDist5k
            && r.FullName.StartsWith("Runner Test Leaderboard"), ct))
        {
            return;
        }

        var runners = new List<RaceDay.Modules.Event.Domain.Registrations.EventRegistration>();
        var startTime = DateTime.UtcNow.AddHours(-1);

        for (int i = 1; i <= 5; i++)
        {
            var reg = RaceDay.Modules.Event.Domain.Registrations.EventRegistration.Create(
                DemoEventQuyNhonId, DemoDist5k, Guid.NewGuid(),
                $"Runner Test Leaderboard {i}", $"runner{i}@leaderboard.test", "0901234567",
                null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);

            reg.Confirm($"BIB500{i}");
            reg.Start(startTime);

            long resultSeconds = 1500 + (i * 120);
            reg.Finish(startTime.AddSeconds(resultSeconds), resultSeconds);

            runners.Add(reg);
        }

        db.Registrations.AddRange(runners);
        await db.SaveChangesAsync(ct);
    }
}
