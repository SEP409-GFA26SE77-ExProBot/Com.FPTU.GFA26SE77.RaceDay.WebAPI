
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Notifications;
using RaceDay.Modules.Event.Domain.Packages;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Reports;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Event.Domain.Complaints;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Domain.Supplies;
using RaceDay.Modules.Event.Infrastructure.Persistence.Configurations;

namespace RaceDay.Modules.Event.Infrastructure.Persistence;

public sealed class EventDbContext(DbContextOptions<EventDbContext> options)
    : DbContext(options)
{
    public DbSet<RaceStatusChange> RaceStatusChanges => Set<RaceStatusChange>();
    public DbSet<RaceEvent> RaceEvents => Set<RaceEvent>();
    public DbSet<EventDistance> Distances => Set<EventDistance>();
    public DbSet<EventCheckpoint> Checkpoints => Set<EventCheckpoint>();
    public DbSet<EventDocument> Documents => Set<EventDocument>();
    public DbSet<EventRegistration> Registrations => Set<EventRegistration>();
    public DbSet<RegistrationGroup> RegistrationGroups => Set<RegistrationGroup>();
    public DbSet<RegistrationCheckpointPassage> RegistrationCheckpointPassages
        => Set<RegistrationCheckpointPassage>();
    public DbSet<EventPackagePurchase> PackagePurchases => Set<EventPackagePurchase>();
    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<PackageDurationOption> PackageDurationOptions
        => Set<PackageDurationOption>();
    public DbSet<PackageCapacityOption> PackageCapacityOptions
        => Set<PackageCapacityOption>();
    public DbSet<EventStaffMember> StaffMembers => Set<EventStaffMember>();
    public DbSet<OrganizerStaff> OrganizerStaffProfiles => Set<OrganizerStaff>();
    public DbSet<EventComplaint> Complaints => Set<EventComplaint>();
    public DbSet<EventSupplyItem> SupplyItems => Set<EventSupplyItem>();
    public DbSet<EventSuspension> Suspensions => Set<EventSuspension>();
    public DbSet<EventSuspensionAppeal> SuspensionAppeals => Set<EventSuspensionAppeal>();
    public DbSet<EventReport> Reports => Set<EventReport>();
    public DbSet<EventPrize> Prizes => Set<EventPrize>();
    public DbSet<EventPrizeAward> PrizeAwards => Set<EventPrizeAward>();
    public DbSet<RegistrationTimelineEntry> RegistrationTimeline => Set<RegistrationTimelineEntry>();
    public DbSet<NotificationDispatch> NotificationDispatches => Set<NotificationDispatch>();
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
    public DbSet<SimulationRunResult> SimulationRunResults => Set<SimulationRunResult>();
    public DbSet<SimulationRunCheckpointHistory> SimulationRunCheckpointHistories
        => Set<SimulationRunCheckpointHistory>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AddPendingTimeline();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AddPendingTimeline();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Timeline steps raised by tracked registrations are inserted in the same save.</summary>
    private void AddPendingTimeline()
    {
        foreach (var entry in ChangeTracker.Entries<EventRegistration>().ToList())
        {
            if (entry.State == EntityState.Deleted) continue;
            var steps = entry.Entity.TakePendingTimeline();
            if (steps.Count > 0) RegistrationTimeline.AddRange(steps);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("event");

        // RaceEvent
        modelBuilder.Entity<RaceEvent>(entity =>
        {
            entity.ToTable("race_events");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(x => x.Tagline).HasMaxLength(500);
            entity.Property(x => x.BannerImage).HasMaxLength(1000);

            entity.Property(x => x.Location)
                .HasMaxLength(300)
                .IsRequired();

            entity.Property(x => x.Description).HasMaxLength(4000);
            entity.Ignore(x => x.EarliestStart);
            entity.Property(x => x.KitPickupOpensAt).HasColumnType("timestamp without time zone");
            entity.Property(x => x.KitPickupClosesAt).HasColumnType("timestamp without time zone");
            entity.Property(x => x.KitPickupLocation).HasMaxLength(RaceEvent.KitPickupLocationMaxLength);
            entity.Property(x => x.RejectionReason).HasMaxLength(1000);
            entity.Property(x => x.CancellationReason).HasMaxLength(RaceEvent.CancellationReasonMaxLength);

            entity.Property(x => x.PackagePurchaseId);
            entity.Property(x => x.PackageExpiresAtUtc);
            entity.Property(x => x.RegistrationOpensAtUtc);
            entity.Property(x => x.RegistrationClosesAtUtc);
            entity.Property(x => x.EndDate);

            entity.Property(x => x.BibPrefix).HasMaxLength(12);
            entity.Property(x => x.BibRangeStart);
            entity.Property(x => x.BibRangeEnd);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(40);

            entity.Property(x => x.TicketPricingJson)
                .HasColumnType("jsonb");

            entity.Property(x => x.MerchandiseJson)
                .HasColumnType("jsonb");

            entity.Property(x => x.ApparelJson)
                .HasColumnType("jsonb")
                .HasDefaultValueSql("'{}'::jsonb");

            entity.Property(x => x.RulesJson)
                .HasColumnType("jsonb");

            entity.HasIndex(x => x.Status);
            entity.HasIndex(x => x.OrganizerUserId);
            entity.HasIndex(x => x.EventDate);

            entity.OwnsOne(x => x.Coordinates, coordinates =>
            {
                coordinates.Property(x => x.Lat)
                    .HasColumnName("coord_lat")
                    .IsRequired();

                coordinates.Property(x => x.Lng)
                    .HasColumnName("coord_lng")
                    .IsRequired();
            });

            entity.OwnsOne(x => x.Organizer, organizer =>
            {
                organizer.Property(x => x.Name)
                    .HasColumnName("org_name")
                    .HasMaxLength(200)
                    .IsRequired();

                organizer.Property(x => x.LegalEntity)
                    .HasColumnName("org_legal_entity")
                    .HasMaxLength(200);

                organizer.Property(x => x.Email)
                    .HasColumnName("org_email")
                    .HasMaxLength(100);

                organizer.Property(x => x.Phone)
                    .HasColumnName("org_phone")
                    .HasMaxLength(30);

                organizer.Property(x => x.Website)
                    .HasColumnName("org_website")
                    .HasMaxLength(300);

                organizer.Property(x => x.Verified)
                    .HasColumnName("org_verified");

                organizer.Property(x => x.AccountHolder)
                    .HasColumnName("org_account_holder")
                    .HasMaxLength(200);

                organizer.Property(x => x.AccountNumber)
                    .HasColumnName("org_account_number")
                    .HasMaxLength(50);

                organizer.Property(x => x.BankName)
                    .HasColumnName("org_bank_name")
                    .HasMaxLength(100);

                organizer.Property(x => x.BankBranch)
                    .HasColumnName("org_bank_branch")
                    .HasMaxLength(100);

                organizer.Property(x => x.SwiftCode)
                    .HasColumnName("org_swift")
                    .HasMaxLength(20);

                organizer.Property(x => x.TransferNote)
                    .HasColumnName("org_transfer_note")
                    .HasMaxLength(300);
            });

            entity.OwnsOne(x => x.Weather, weather =>
            {
                weather.Property(x => x.Temp)
                    .HasColumnName("weather_temp")
                    .HasMaxLength(40)
                    .IsRequired();

                weather.Property(x => x.Condition)
                    .HasColumnName("weather_condition")
                    .HasMaxLength(100);

                weather.Property(x => x.Humidity)
                    .HasColumnName("weather_humidity")
                    .HasMaxLength(40);
            });

            entity.OwnsOne(x => x.Permit, permit =>
            {
                permit.Property(x => x.FileUrl)
                    .HasColumnName("permit_file_url")
                    .HasMaxLength(500)
                    .IsRequired();

                permit.Property(x => x.FileName)
                    .HasColumnName("permit_file_name")
                    .HasMaxLength(255);

                permit.Property(x => x.PermitNumber)
                    .HasColumnName("permit_number")
                    .HasMaxLength(100);

                permit.Property(x => x.IssuingAuthority)
                    .HasColumnName("permit_authority")
                    .HasMaxLength(200);

                permit.Property(x => x.IssueDate)
                    .HasColumnName("permit_issue_date");

                permit.Property(x => x.ValidUntil)
                    .HasColumnName("permit_valid_until");
            });

            entity.HasMany(x => x.Distances)
                .WithOne()
                .HasForeignKey(x => x.EventId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(x => x.Documents)
                .WithOne()
                .HasForeignKey(x => x.EventId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Navigation(x => x.Distances)
                .HasField("_distances")
                .UsePropertyAccessMode(PropertyAccessMode.Field);

            entity.Navigation(x => x.Documents)
                .HasField("_documents")
                .UsePropertyAccessMode(PropertyAccessMode.Field);

            entity.Ignore(x => x.ActiveRunners);
            entity.Ignore(x => x.DomainEvents);
        });

        // EventDistance
        modelBuilder.Entity<EventDistance>(entity =>
        {
            entity.ToTable("event_distances");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Type)
                .HasMaxLength(40)
                .IsRequired();

            entity.Property(x => x.Name)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(x => x.Currency).HasMaxLength(10);
            entity.Property(x => x.Color).HasMaxLength(20);
            entity.Property(x => x.BibPrefix).HasMaxLength(12);
            entity.Property(x => x.BibRangeStart);
            entity.Property(x => x.BibRangeEnd);
            entity.Property(x => x.ResultsPublished);
            entity.Property(x => x.ResultsPublishedAtUtc);
            entity.Property(x => x.FinishedAtUtc);
            entity.Property(x => x.StartedAtUtc);

            entity.Property(x => x.Price)
                .HasPrecision(18, 2);

            entity.Property(x => x.StartAt);
            entity.Property(x => x.EndAt);
            entity.Property(x => x.StartDate);
            entity.Property(x => x.EndDate);
            entity.Property(x => x.CheckInOpensAt).HasColumnType("timestamp without time zone");
            entity.Property(x => x.CheckInClosesAt).HasColumnType("timestamp without time zone");

            entity.Property(x => x.RouteGeometryJson)
                .HasColumnType("jsonb");

            entity.HasMany(x => x.Checkpoints)
                .WithOne()
                .HasForeignKey(x => x.DistanceId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Navigation(x => x.Checkpoints)
                .HasField("_checkpoints")
                .UsePropertyAccessMode(PropertyAccessMode.Field);

            entity.Ignore(x => x.DomainEvents);
            entity.Ignore(x => x.HasAvailableSlot);
            entity.Ignore(x => x.HasBibRange);
            entity.Ignore(x => x.BibRangeSize);
        });

        // EventCheckpoint
        modelBuilder.Entity<EventCheckpoint>(entity =>
        {
            entity.ToTable("event_checkpoints");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ExternalId).HasMaxLength(64);
            entity.Property(x => x.Name).HasMaxLength(200);

            entity.Property(x => x.Type)
                .HasConversion<string>()
                .HasMaxLength(20);

            entity.Property(x => x.Cutoff).HasMaxLength(20);

            entity.Ignore(x => x.DomainEvents);
        });

        // EventDocument
        modelBuilder.Entity<EventDocument>(entity =>
        {
            entity.ToTable("event_documents");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.DocumentKey)
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.FileName).HasMaxLength(255);
            entity.Property(x => x.FileUrl).HasMaxLength(500);

            entity.Ignore(x => x.DomainEvents);
        });

        // EventRegistration
        modelBuilder.Entity<EventRegistration>(entity =>
        {
            entity.ToTable("event_registrations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(40).IsConcurrencyToken();
            entity.Property(x => x.RaceStatus).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
            entity.Property(x => x.FullName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Gender).HasMaxLength(20);
            entity.Property(x => x.IdNumber).HasMaxLength(30);
            entity.Property(x => x.IdNumberNormalized).HasMaxLength(30);
            entity.Property(x => x.IsProxy).HasDefaultValue(false);
            entity.Property(x => x.BloodType).HasMaxLength(10);
            entity.Property(x => x.EmergencyName).HasMaxLength(100);
            entity.Property(x => x.EmergencyPhone).HasMaxLength(20);
            entity.Property(x => x.ShirtType).HasMaxLength(80);
            entity.Property(x => x.ShirtSize).HasMaxLength(20);
            entity.Property(x => x.ShirtColor).HasMaxLength(80);
            entity.Property(x => x.BibName).HasMaxLength(EventRegistration.BibNameMaxLength);

            entity.Property(x => x.MedicalCodesJson)
                .HasColumnType("jsonb");

            entity.Property(x => x.Medication).HasMaxLength(EventRegistration.MedicationMaxLength);
            entity.Property(x => x.HealthCertFileName).HasMaxLength(255);
            entity.Property(x => x.HealthCertUrl).HasMaxLength(2000);
            entity.Property(x => x.RejectionReason).HasMaxLength(1000);
            entity.Property(x => x.BibNumber).HasMaxLength(30);

            entity.Property(x => x.QuotedAmount)
                .HasPrecision(18, 2);

            entity.Property(x => x.QuotedPhaseKey).HasMaxLength(64);
            entity.Property(x => x.QuotedPhaseName).HasMaxLength(120);

            entity.Property(x => x.CheckedInAtUtc).IsConcurrencyToken();
            entity.Property(x => x.CheckedInByUserId);
            entity.Property(x => x.KitProxyName).HasMaxLength(EventRegistration.KitProxyNameMaxLength);
            entity.Property(x => x.KitProxyIdNumber).HasMaxLength(30);
            entity.Property(x => x.KitOutsideWindowReason).HasMaxLength(EventRegistration.KitReasonMaxLength);
            entity.Property(x => x.StartedAtUtc);
            entity.Property(x => x.StartChipAtUtc);
            entity.Property(x => x.KitCollectedAtUtc);
            entity.HasIndex(x => x.KitPhotoExpiresAtUtc);
            entity.Property(x => x.KitCollectedByUserId);
            entity.Property(x => x.KitNotReceivedReportedAtUtc);
            entity.Property(x => x.KitNotReceivedNote).HasMaxLength(EventRegistration.KitReasonMaxLength);
            entity.Property(x => x.KitSupportResolvedAtUtc).IsConcurrencyToken();
            entity.Property(x => x.KitSupportOutcome).HasMaxLength(30);
            entity.Property(x => x.KitSupportResolvedByName).HasMaxLength(200);
            entity.Property(x => x.KitSupportResolutionNote).HasMaxLength(EventRegistration.KitReasonMaxLength);
            entity.HasIndex(x => x.KitSupportPhotoExpiresAtUtc);
            entity.Property(x => x.FinishedAtUtc).IsConcurrencyToken();
            entity.Property(x => x.ResultSeconds).HasColumnType("numeric(12,2)").IsConcurrencyToken();
            entity.Property(x => x.UpdatedAtUtc).IsConcurrencyToken();
            entity.Property(x => x.SlotHeldUntilUtc);

            entity.HasIndex(x => new { x.Status, x.SlotHeldUntilUtc });

            // Chủ tài khoản tự đăng ký: 1 đơn hiệu lực / cự ly. Đơn đăng ký hộ (nhóm) không tính vào ràng buộc này —
            // trùng người được chặn theo CCCD ở tầng ứng dụng (index thường bên dưới).
            entity.HasIndex(x => new { x.EventId, x.DistanceId, x.UserId })
                .IsUnique()
                .HasFilter("\"Status\" NOT IN ('Rejected', 'Cancelled') AND \"IsProxy\" = false");

            entity.HasIndex(x => new { x.EventId, x.IdNumberNormalized });
            entity.Property(x => x.RecipientEmailNormalized).HasMaxLength(100);
            entity.Property(x => x.TicketRevision).IsConcurrencyToken();
            entity.Property(x => x.ParticipantUserId).IsConcurrencyToken();
            entity.Property(x => x.KitCollectedAtUtc).IsConcurrencyToken();
            const string active = "\"Status\" NOT IN ('Rejected', 'Cancelled')";
            entity.HasIndex(x => new { x.EventId, x.RecipientEmailNormalized }).IsUnique()
                .HasFilter(active + " AND \"RecipientEmailNormalized\" IS NOT NULL");
            entity.HasIndex(x => new { x.EventId, x.ParticipantUserId }).IsUnique()
                .HasFilter(active + " AND \"ParticipantUserId\" IS NOT NULL");
            entity.HasIndex(x => new { x.EventId, x.IdNumberNormalized }, "UX_event_registrations_claim_id").IsUnique()
                .HasFilter(active + " AND \"RecipientEmailNormalized\" IS NOT NULL AND \"IdNumberNormalized\" IS NOT NULL");
            entity.HasIndex(x => x.ClaimQueuedAtUtc)
                .HasFilter("\"ClaimQueuedAtUtc\" IS NOT NULL AND \"ClaimSentAtUtc\" IS NULL");
            entity.HasIndex(x => x.GroupId);
            entity.HasOne<RegistrationGroup>().WithMany().HasForeignKey(x => x.GroupId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.EventId);

            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<RegistrationGroup>(entity =>
        {
            entity.ToTable("registration_groups");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            entity.Property(x => x.TotalAmount).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(10);
            entity.HasIndex(x => new { x.OwnerUserId, x.EventId });
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<RegistrationTimelineEntry>(entity =>
        {
            entity.ToTable("event_registration_timeline");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Step).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Note).HasMaxLength(RegistrationTimelineEntry.NoteMaxLength);
            entity.HasIndex(x => new { x.RegistrationId, x.OccurredAtUtc });
            entity.HasIndex(x => new { x.EventId, x.Step });
            entity.HasOne<EventRegistration>().WithMany().HasForeignKey(x => x.RegistrationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<RaceStatusChange>(entity =>
        {
            entity.ToTable("event_registration_race_status_changes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PreviousStatus).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.CheckpointExternalId).HasMaxLength(120);
            entity.HasIndex(x => new { x.RegistrationId, x.ChangedAtUtc });
            entity.HasOne<EventRegistration>().WithMany().HasForeignKey(x => x.RegistrationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Ignore(x => x.DomainEvents);
        });

        // RegistrationCheckpointPassage
        modelBuilder.Entity<RegistrationCheckpointPassage>(entity =>
        {
            entity.ToTable("event_registration_checkpoint_passages");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.PassedAtUtc);
            entity.Property(x => x.CreatedAtUtc);

            entity.HasIndex(x => new
            {
                x.RegistrationId,
                x.CheckpointId
            })
                .IsUnique();

            entity.HasIndex(x => x.EventId);
            entity.HasIndex(x => x.DistanceId);

            entity.Ignore(x => x.DomainEvents);
        });

        // EventPackagePurchase
        modelBuilder.Entity<EventPackagePurchase>(entity =>
        {
            entity.ToTable("package_purchases");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.OrganizerUserId);

            entity.Property(x => x.OrgName)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(x => x.OrgIntro).HasMaxLength(2000);
            entity.Property(x => x.OrgAddress).HasMaxLength(500);
            entity.Property(x => x.InvoiceInfo).HasMaxLength(1000);
            entity.Property(x => x.DurationMonths);
            entity.Property(x => x.ParticipantCap);
            entity.Property(x => x.PromoCode).HasMaxLength(50);

            entity.Property(x => x.BasePrice)
                .HasPrecision(15, 2);

            entity.Property(x => x.CapacityFee)
                .HasPrecision(15, 2);

            entity.Property(x => x.Discount)
                .HasPrecision(15, 2);

            entity.Property(x => x.TotalAmount)
                .HasPrecision(15, 2);

            entity.Property(x => x.Currency)
                .HasMaxLength(10)
                .IsRequired();

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(40);

            entity.Property(x => x.PaymentId);
            entity.Property(x => x.CreatedEventId);
            entity.Property(x => x.PackageExpiresAtUtc);

            entity.HasIndex(x => x.OrganizerUserId);

            entity.Ignore(x => x.DomainEvents);
        });

        // PromoCode
        modelBuilder.Entity<PromoCode>(entity =>
        {
            entity.ToTable("promo_codes");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Code)
                .HasMaxLength(50)
                .IsRequired();

            entity.HasIndex(x => x.Code)
                .IsUnique();

            entity.Property(x => x.PercentOff)
                .HasPrecision(5, 4);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            entity.Property(x => x.ExpiresAtUtc);
            entity.Property(x => x.MaxRedemptions);
            entity.Property(x => x.UsedCount);
            entity.Property(x => x.CreatedAtUtc);
            entity.Property(x => x.UpdatedAtUtc);

            entity.Ignore(x => x.DomainEvents);
        });

        // PackageDurationOption
        modelBuilder.Entity<PackageDurationOption>(entity =>
        {
            entity.ToTable("package_duration_options");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name)
                .HasMaxLength(120)
                .IsRequired();

            entity.Property(x => x.Months);

            entity.HasIndex(x => x.Months)
                .IsUnique();

            entity.Property(x => x.Price)
                .HasPrecision(15, 2);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            entity.Property(x => x.SortOrder);
            entity.Property(x => x.EffectiveFromUtc);
            entity.Property(x => x.EffectiveToUtc);
            entity.Property(x => x.CreatedAtUtc);
            entity.Property(x => x.UpdatedAtUtc);

            entity.Ignore(x => x.DomainEvents);
        });

        // PackageCapacityOption
        modelBuilder.Entity<PackageCapacityOption>(entity =>
        {
            entity.ToTable("package_capacity_options");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name)
                .HasMaxLength(120)
                .IsRequired();

            entity.Property(x => x.MaxParticipants);

            entity.HasIndex(x => x.MaxParticipants)
                .IsUnique();

            entity.Property(x => x.AddOnFee)
                .HasPrecision(15, 2);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20);

            entity.Property(x => x.SortOrder);
            entity.Property(x => x.EffectiveFromUtc);
            entity.Property(x => x.EffectiveToUtc);
            entity.Property(x => x.CreatedAtUtc);
            entity.Property(x => x.UpdatedAtUtc);

            entity.Ignore(x => x.DomainEvents);
        });

        // Hồ sơ nhân sự thuộc Organizer (1 email = 1 nhân sự, role cố định)
        modelBuilder.Entity<OrganizerStaff>(entity =>
        {
            entity.ToTable("organizer_staff");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Email)
                .HasMaxLength(OrganizerStaff.MaxEmailLength)
                .IsRequired();

            entity.Property(x => x.Role)
                .HasConversion<string>()
                .HasMaxLength(40);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(40);

            entity.Property(x => x.FullName)
                .HasMaxLength(OrganizerStaff.MaxFullNameLength)
                .IsRequired();

            entity.Property(x => x.Phone).HasMaxLength(OrganizerStaff.MaxPhoneLength);

            // Email được giải phóng khi hồ sơ Removed (Organizer khác thêm lại được).
            entity.HasIndex(x => x.Email)
                .IsUnique()
                .HasFilter("\"Status\" <> 'Removed'");

            entity.HasIndex(x => x.UserId)
                .IsUnique()
                .HasFilter("\"UserId\" IS NOT NULL AND \"Status\" <> 'Removed'");

            entity.HasIndex(x => new { x.OrganizerUserId, x.Status });

            entity.Ignore(x => x.DomainEvents);
        });

        // Phân công một hồ sơ nhân sự vào một giải
        modelBuilder.Entity<EventStaffMember>(entity =>
        {
            entity.ToTable("event_staff_members");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Role)
                .HasConversion<string>()
                .HasMaxLength(40);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(40);

            entity.Property(x => x.StationId).HasMaxLength(120);
            entity.Property(x => x.StationLabel).HasMaxLength(300);
            entity.Property(x => x.StationsJson)
                .HasColumnType("jsonb")
                .HasDefaultValueSql("'[]'::jsonb")
                .IsRequired();

            entity.HasIndex(x => x.EventId);
            entity.HasIndex(x => x.OrganizerStaffId);
            entity.HasIndex(x => x.UserId);
            entity.HasIndex(x => new { x.EventId, x.DistanceId });

            entity.HasIndex(x => new
            {
                x.EventId,
                x.OrganizerStaffId
            })
                .IsUnique()
                .HasFilter("\"Status\" <> 'Revoked'");

            entity.HasOne<OrganizerStaff>()
                .WithMany()
                .HasForeignKey(x => x.OrganizerStaffId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Ignore(x => x.DomainEvents);
        });

        // Manager đình chỉ giải + kháng cáo của BTC
        modelBuilder.Entity<EventSuspension>(entity =>
        {
            entity.ToTable("event_suspensions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.PreviousStatus).HasConversion<string>().HasMaxLength(30);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Reason).HasMaxLength(EventSuspension.MaxReasonLength).IsRequired();
            entity.HasIndex(x => new { x.EventId, x.Status });
            entity.HasOne<RaceEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Appeals).WithOne().HasForeignKey(x => x.SuspensionId).OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(x => x.Appeals).UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.Ignore(x => x.PendingAppeal);
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<EventSuspensionAppeal>(entity =>
        {
            entity.ToTable("event_suspension_appeals");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Message).HasMaxLength(EventSuspensionAppeal.MaxMessageLength).IsRequired();
            entity.Property(x => x.EvidenceLinksJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.DecisionNote).HasMaxLength(EventSuspension.MaxNoteLength);
            entity.HasIndex(x => new { x.EventId, x.SubmittedAtUtc });
            // Mỗi lần đình chỉ chỉ có một đơn đang chờ.
            entity.HasIndex(x => x.SuspensionId).IsUnique().HasFilter("\"Status\" = 'Pending'")
                .HasDatabaseName("IX_event_suspension_appeals_pending");
            entity.Ignore(x => x.DomainEvents);
        });

        // Báo cáo vi phạm gửi Manager (BTC không thấy)
        modelBuilder.Entity<EventReport>(entity =>
        {
            entity.ToTable("event_reports");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Category).HasConversion<string>().HasMaxLength(30);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.ReporterName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ReporterEmail).HasMaxLength(256).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(EventReport.MaxTitleLength).IsRequired();
            entity.Property(x => x.Content).HasMaxLength(EventReport.MaxContentLength).IsRequired();
            entity.Property(x => x.EvidenceLinksJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.ManagerNote).HasMaxLength(EventReport.MaxNoteLength);
            entity.HasIndex(x => new { x.Status, x.CreatedAtUtc });
            entity.HasIndex(x => new { x.EventId, x.ReporterUserId });
            entity.HasOne<RaceEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
            entity.Ignore(x => x.DomainEvents);
        });

        // EventComplaint
        modelBuilder.Entity<EventComplaint>(entity =>
        {
            entity.ToTable("event_complaints");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Title)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(x => x.Content)
                .IsRequired()
                .HasMaxLength(2000);

            entity.Property(x => x.EvidenceLinksJson)
                .IsRequired()
                .HasColumnType("jsonb");

            entity.Property(x => x.ResponseContent)
                .HasMaxLength(2000);

            entity.Property(x => x.Source)
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasDefaultValue(ComplaintSource.Runner)
                .HasSentinel(ComplaintSource.Runner);

            entity.Property(x => x.BibNumber)
                .HasMaxLength(EventComplaint.MaxBibLength);

            entity.Property(x => x.Category)
                .HasConversion<string>()
                .HasMaxLength(30)
                .HasDefaultValue(ComplaintCategory.Other)
                .HasSentinel(ComplaintCategory.Other);

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(30);

            entity.HasIndex(x => x.EventId);
            entity.HasIndex(x => x.UserId);
            entity.HasIndex(x => x.Category);

            entity.Ignore(x => x.DomainEvents);
        });

        // EventSupplyItem
        modelBuilder.Entity<EventSupplyItem>(entity =>
        {
            entity.ToTable("event_supplies");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Name)
                .HasMaxLength(EventSupplyItem.MaxNameLength)
                .IsRequired();

            entity.Property(x => x.Quantity)
                .IsRequired();

            entity.Property(x => x.Unit)
                .HasMaxLength(EventSupplyItem.MaxUnitLength)
                .IsRequired();

            entity.Property(x => x.Notes)
                .HasMaxLength(EventSupplyItem.MaxNotesLength);

            entity.Property(x => x.SortOrder);
            entity.Property(x => x.CreatedAtUtc);
            entity.Property(x => x.UpdatedAtUtc);

            entity.HasIndex(x => x.EventId);

            entity.Ignore(x => x.DomainEvents);
        });

        // Giải thưởng: một dòng mỗi (cự ly, giới tính, hạng)
        modelBuilder.Entity<EventPrize>(entity =>
        {
            entity.ToTable("event_prizes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Gender).HasConversion<string>().HasMaxLength(10);
            entity.Property(x => x.Title).HasMaxLength(EventPrize.MaxTitleLength).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Reward).HasMaxLength(EventPrize.MaxRewardLength);
            entity.HasIndex(x => x.EventId);
            entity.HasIndex(x => new { x.DistanceId, x.Gender, x.Rank }).IsUnique();
            entity.HasOne<RaceEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<EventDistance>().WithMany().HasForeignKey(x => x.DistanceId).OnDelete(DeleteBehavior.Cascade);
            entity.Ignore(x => x.DomainEvents);
        });

        // VĐV trúng giải + trạng thái trao thưởng (tạo khi công bố kết quả cự ly)
        modelBuilder.Entity<PrizeEvidence>(entity =>
        {
            entity.ToTable("prize_evidence");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.AttachedAtUtc).IsConcurrencyToken();
            entity.HasOne<EventPrizeAward>().WithMany(x => x.Evidence).HasForeignKey(x => x.AwardId);
            entity.HasIndex(x => new { x.AwardId, x.Attempt });
            entity.HasIndex(x => x.FileUrl).IsUnique();
            entity.HasOne<PrizeEvidenceContent>().WithOne().HasForeignKey<PrizeEvidenceContent>(x => x.Id);
        });
        modelBuilder.Entity<PrizeEvidenceContent>().ToTable("prize_evidence_content");

        modelBuilder.Entity<EventPrizeAward>(entity =>
        {
            entity.ToTable("event_prize_awards");
            entity.Ignore(x => x.CurrentAttempt);
            entity.Property(x => x.Status).IsConcurrencyToken();
            entity.Property(x => x.NotReceivedCount).IsConcurrencyToken();
            entity.Property(x => x.UpdatedAtUtc).IsConcurrencyToken();
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Gender).HasConversion<string>().HasMaxLength(10);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Title).HasMaxLength(EventPrize.MaxTitleLength).IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Reward).HasMaxLength(EventPrize.MaxRewardLength);
            entity.Property(x => x.BankName).HasMaxLength(EventPrizeAward.MaxBankNameLength);
            entity.Property(x => x.BankAccountNumber).HasMaxLength(EventPrizeAward.MaxAccountNumberLength);
            entity.Property(x => x.BankAccountHolder).HasMaxLength(EventPrizeAward.MaxAccountHolderLength);
            entity.HasIndex(x => x.RegistrationId).IsUnique();
            entity.HasIndex(x => new { x.EventId, x.Status });
            entity.HasIndex(x => x.DistanceId);
            entity.HasIndex(x => x.PrizeId);
            entity.HasOne<RaceEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventPrize>().WithMany().HasForeignKey(x => x.PrizeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventRegistration>().WithMany().HasForeignKey(x => x.RegistrationId).OnDelete(DeleteBehavior.Restrict);
            entity.Ignore(x => x.HasMoney);
            entity.Ignore(x => x.HasBankAccount);
            entity.Ignore(x => x.HasBeenPaid);
            entity.Ignore(x => x.CanSubmitBankAccount);
            entity.Ignore(x => x.CanConfirmPaid);
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<NotificationDispatch>(entity =>
        {
            entity.ToTable("notification_dispatches");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.DispatchKey).HasColumnName("dispatch_key").HasMaxLength(240).IsRequired();
            entity.Property(x => x.EventId).HasColumnName("event_id");
            entity.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(x => x.NotificationType).HasColumnName("notification_type").HasMaxLength(60).IsRequired();
            entity.Property(x => x.Channel).HasColumnName("channel").HasMaxLength(30).IsRequired();
            entity.Property(x => x.SentAtUtc).HasColumnName("sent_at_utc").IsRequired();
            entity.HasIndex(x => x.DispatchKey).IsUnique();
            entity.HasIndex(x => x.EventId);
            entity.HasIndex(x => x.UserId);
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<UserNotification>(entity =>
        {
            entity.ToTable("user_notifications");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(x => x.EventId).HasColumnName("event_id");
            entity.Property(x => x.Category).HasColumnName("category").HasMaxLength(60).IsRequired();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Body).HasColumnName("body").HasMaxLength(500).IsRequired();
            entity.Property(x => x.ClickUrl).HasColumnName("click_url").HasMaxLength(300);
            entity.Property(x => x.IsRead).HasColumnName("is_read").IsRequired();
            entity.Property(x => x.ReadAtUtc).HasColumnName("read_at_utc");
            entity.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            entity.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
            entity.HasIndex(x => new { x.UserId, x.IsRead });
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.ApplyConfiguration(new SimulationRunResultConfiguration());
        modelBuilder.ApplyConfiguration(new SimulationRunCheckpointHistoryConfiguration());

        // SQLite tests call EnsureCreated / GenerateCreateScript. Postgres defaults such as
        // '{}'::jsonb are not valid SQLite DDL ("unrecognized token ':'").
        if (Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        {
            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
            {
                if (property.GetDefaultValueSql()?.Contains("::", StringComparison.Ordinal) == true)
                {
                    property.SetDefaultValueSql(null);
                }
            }
        }
    }
}
