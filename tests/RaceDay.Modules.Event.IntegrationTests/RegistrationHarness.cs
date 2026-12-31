using System.Security.Cryptography;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Registrations;
using RaceDay.Modules.Event.Infrastructure.Repositories;
using RaceDay.Modules.Iam.Application.Users;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Roles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Modules.Iam.Infrastructure.Identity;
using RaceDay.Modules.Iam.Infrastructure.Notifications;
using RaceDay.Modules.Iam.Infrastructure.Persistence;
using RaceDay.Modules.Iam.Infrastructure.Repositories;
using RaceDay.Modules.Payment.Contracts.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;

namespace RaceDay.Modules.Event.IntegrationTests;

/// <summary>Đăng ký, thanh toán và check-in trên database thật (Sqlite) của hai module Event và Iam.</summary>
internal sealed class RegistrationHarness : IAsyncDisposable
{
    public const string OwnerEmail = "owner@test.vn";
    public static readonly byte[] PhotoBytes = [0xFF, 0xD8, 0xFF, 1, 2, 3];

    private readonly SqliteConnection _events = new("Data Source=:memory:");
    private readonly SqliteConnection _accounts = new("Data Source=:memory:");
    private readonly Role _role = Role.Create("User", "Runner");
    private Guid _owner = Guid.NewGuid();

    public EventDbContext Db { get; private set; } = null!;
    public IamDbContext Iam { get; private set; } = null!;
    public RaceEvent Race { get; private set; } = null!;
    public UserRepository Accounts { get; private set; } = null!;
    public EventRegistrationRepository Registrations { get; private set; } = null!;
    public ICurrentUserAccessor CurrentUser { get; } = Substitute.For<ICurrentUserAccessor>();
    public IEventBus Bus { get; } = Substitute.For<IEventBus>();
    public MemoryPrivateStorage Files { get; } = new();
    public List<EmailMessage> Sent { get; } = [];
    public IConfiguration Config { get; } = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Event:TicketClaim:SigningKey"] = "integration-test-claim-key-32-characters",
        ["Event:TicketClaim:WebOrigin"] = "https://raceday.test",
        [IdentityPhotoStore.KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
    }).Build();

    public Guid DistanceId => Race.Distances.First().Id;

    public static async Task<RegistrationHarness> CreateAsync()
    {
        var h = new RegistrationHarness();
        await h._events.OpenAsync();
        await h._accounts.OpenAsync();
        var db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(h._events).Options);
        await using (var create = h._events.CreateCommand())
        {
            create.CommandText = db.Database.GenerateCreateScript().Replace("::jsonb", "", StringComparison.Ordinal);
            await create.ExecuteNonQueryAsync();
        }
        var iam = new IamDbContext(new DbContextOptionsBuilder<IamDbContext>().UseSqlite(h._accounts).Options);
        await iam.Database.EnsureCreatedAsync();
        iam.Add(h._role);
        await iam.SaveChangesAsync();

        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Giải thử vé nhóm", "Đà Nẵng",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)), new GeoPoint(16, 108),
            OrganizerInfo.Create("BTC", "org@test.vn", "0900000000"), 50);
        var distance = EventDistance.Create(race.Id, "10K", 10, 50, 0);
        distance.SetBibConfig("10", 1, 50);
        race.ReplaceDistances([distance]);
        db.Add(race);
        await db.SaveChangesAsync();
        h.Db = db;
        h.Iam = iam;
        h.Race = race;
        h.Accounts = new UserRepository(iam);
        h.Registrations = new EventRegistrationRepository(db);
        return h;
    }

    /// <summary>Trưởng nhóm có hồ sơ đủ và ảnh giấy tờ, đang đăng nhập.</summary>
    public async Task<User> SignInOwnerAsync()
    {
        var owner = await AddCompleteAccountAsync(OwnerEmail, "Trưởng Nhóm", "079000000999", "0912345678");
        _owner = owner.Id;
        CurrentUser.UserId.Returns(owner.Id);
        return owner;
    }

    public async Task<User> AddAccountAsync(string email, bool verified = true, bool locked = false, string? roleName = null)
    {
        var role = _role;
        if (roleName is not null) Iam.Add(role = Role.Create(roleName));
        var user = User.Create(email, "u" + Guid.NewGuid().ToString("N")[..12], "hash", "Thành viên", role.Id);
        if (verified) user.ConfirmEmailVerification();
        if (locked) user.Lock();
        Iam.Add(user);
        await Iam.SaveChangesAsync();
        return user;
    }

    public async Task<User> AddCompleteAccountAsync(string email, string fullName, string idNumber, string phone,
        Gender gender = Gender.Female, string documentType = IdentityDocuments.CitizenId, IdentityCardFields? card = null,
        bool guardian = false)
    {
        var user = await AddAccountAsync(email);
        user.UpdateProfile(fullName, phone, new DateOnly(1998, 2, 5), gender, null, null, null, idNumber);
        await Iam.SaveChangesAsync();
        await AddPhotoAsync(user.Id, documentType, card, guardian);
        return user;
    }

    public async Task AddPhotoAsync(Guid userId, string documentType = IdentityDocuments.CitizenId,
        IdentityCardFields? card = null, bool guardian = false)
    {
        var key = await PhotoStore.SaveAsync(PhotoBytes);
        Iam.Add(IdentityPhoto.Create(userId, documentType, guardian, key, card, DateTime.UtcNow));
        await Iam.SaveChangesAsync();
    }

    public async Task<EventRegistration> AddUnpaidMemberAsync(string email, string idNumber = "079000000001")
    {
        var group = RegistrationGroup.Create(Race.Id, _owner, 2);
        var reg = EventRegistration.Create(Race.Id, DistanceId, _owner, "Thành viên", email,
            "0900000000", new DateOnly(2000, 2, 3), "Female", idNumber, null, null, null, null, null, null, null,
            null, "[]", null, null, true, group.Id, isProxy: true);
        reg.RequireTicketClaim(email);
        reg.ReserveSlotHold(DateTime.UtcNow.AddMinutes(15));
        Db.AddRange(group, reg);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return reg;
    }

    public Task PayAsync(Guid registrationId)
        => new PaymentCompletedEventHandler(new RaceEventRepository(Db), Registrations, new EventUnitOfWork(Db),
                Substitute.For<IEventBus>(), Substitute.For<IEmailSender>(),
                NullLogger<PaymentCompletedEventHandler>.Instance, accounts: Accounts)
            .Handle(new IntegrationEventOccurred(new PaymentCompletedIntegrationEvent(Guid.NewGuid(), registrationId,
                _owner, 0, "VND", "PayOS", null)), default);

    public Task<IReadOnlyList<RegistrationDto>> ListMineAsync()
    {
        var awards = Substitute.For<IEventPrizeAwardRepository>();
        awards.ListByRegistrationIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);
        return new ListMyRegistrationsQueryHandler(new RaceEventRepository(Db), Registrations, CurrentUser, awards,
                waitingTickets: new WaitingTicketClaimer(Db, Accounts, Registrations, NullLogger<WaitingTicketClaimer>.Instance))
            .Handle(new ListMyRegistrationsQuery(), default);
    }

    public async Task SendMailsAsync()
    {
        var sender = Substitute.For<IEmailSender>();
        sender.SendAsync(Arg.Do<EmailMessage>(Sent.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        var services = new ServiceCollection().AddSingleton(sender)
            .AddDbContext<EventDbContext>(o => o.UseSqlite(_events)).BuildServiceProvider();
        var worker = new TicketClaimEmailWorker(services.GetRequiredService<IServiceScopeFactory>(), Config,
            NullLogger<TicketClaimEmailWorker>.Instance);
        await worker.DispatchAsync(default);
    }

    public async Task OpenRegistrationAsync()
    {
        await Db.RaceEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, RaceEventStatus.RegistrationOpen));
        Db.ChangeTracker.Clear();
    }

    public async Task<GroupMemberLookupDto> LookupAsync(string? email)
    {
        var query = new LookupGroupMemberQuery(Race.Id, email);
        var validation = new LookupGroupMemberQueryValidator().Validate(query);
        if (!validation.IsValid) throw new FluentValidation.ValidationException(validation.Errors);
        return await new LookupGroupMemberQueryHandler(new RaceEventRepository(Db), Registrations, CurrentUser,
            MemberAccounts, Accounts, Profiles).Handle(query, default);
    }

    /// <summary>Chạy cả bộ kiểm dữ liệu như pipeline của API rồi mới tới handler.</summary>
    public async Task<RegistrationGroupDto> CreateGroupAsync(params GroupMemberInput[] members)
    {
        var command = new CreateRegistrationGroupCommand(Race.Id, members, true);
        var validation = new CreateRegistrationGroupCommandValidator().Validate(command);
        if (!validation.IsValid) throw new FluentValidation.ValidationException(validation.Errors);
        return await new CreateRegistrationGroupCommandHandler(Races, Registrations, new RegistrationGroupRepository(Db),
            CurrentUser, new EventUnitOfWork(Db), Bus, Config, new UserContactQuery(Iam), Accounts, MemberAccounts,
            Profiles).Handle(command, default);
    }

    public async Task<RegistrationDto> RegisterAsync(CreateRegistrationCommand command)
    {
        var validation = new CreateRegistrationCommandValidator().Validate(command);
        if (!validation.IsValid) throw new FluentValidation.ValidationException(validation.Errors);
        return await new CreateRegistrationCommandHandler(Races, Registrations, CurrentUser, new EventUnitOfWork(Db), Bus,
            Config, new UserContactQuery(Iam), Accounts, Profiles).Handle(command, default);
    }

    public Task ActivateAsync(Guid registrationId)
        => new ActivateTicketCommandHandler(new RaceEventRepository(Db), Registrations, CurrentUser, new EventUnitOfWork(Db),
            Substitute.For<ISender>(), Profiles).Handle(new ActivateTicketCommand(registrationId), default);

    public Task<CheckInPreviewDto> PreviewAsync(string bib)
        => new PreviewCheckInQueryHandler(new RaceEventRepository(Db), Registrations, new EventStaffMemberRepository(Db),
            CurrentUser, Photos).Handle(new PreviewCheckInQuery(Race.Id, bib, null), default);

    public Task<byte[]?> OpenPhotoAsync(Guid registrationId)
        => new GetRegistrationIdentityPhotoQueryHandler(Registrations, new RaceEventRepository(Db),
            new EventStaffMemberRepository(Db), CurrentUser, Photos, Bus)
            .Handle(new GetRegistrationIdentityPhotoQuery(registrationId), default);

    public GroupMemberAccounts MemberAccounts => new(Accounts, new RoleRepository(Iam), Photos, Registrations);
    public IProfileCompletenessQuery Profiles => new ProfileCompletenessQuery(Accounts, new IdentityPhotoRepository(Iam), Config);
    public IIdentityPhotoQuery Photos => new IdentityPhotoQuery(new IdentityPhotoRepository(Iam), PhotoStore);
    private IdentityPhotoStore PhotoStore => new(Config, Files, NullLogger<IdentityPhotoStore>.Instance);

    /// <summary>Giữ và nhả chỗ dùng SQL riêng của Postgres nên được thay thế; phần còn lại đọc database thật.</summary>
    private IRaceEventRepository Races
    {
        get
        {
            var races = Substitute.For<IRaceEventRepository>();
            races.GetByIdWithDetailsAsync(Race.Id, Arg.Any<CancellationToken>())
                .Returns(_ => new RaceEventRepository(Db).GetByIdWithDetailsAsync(Race.Id));
            races.TryReserveDistanceSlotAsync(default, default).ReturnsForAnyArgs(true);
            return races;
        }
    }

    public async Task<EventRegistration> LoadAsync(Guid id)
    {
        Db.ChangeTracker.Clear();
        return await Db.Registrations.SingleAsync(r => r.Id == id);
    }

    public async ValueTask DisposeAsync()
    {
        await Db.DisposeAsync();
        await Iam.DisposeAsync();
        await _events.DisposeAsync();
        await _accounts.DisposeAsync();
    }

    internal sealed class MemoryPrivateStorage : IPrivateByteStorage
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public Task PutAsync(string key, byte[] data, string mime, CancellationToken ct)
        {
            Files[key] = data;
            return Task.CompletedTask;
        }

        public Task<byte[]?> ReadAsync(string key, CancellationToken ct) => Task.FromResult(Files.GetValueOrDefault(key));

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            Files.Remove(key);
            return Task.CompletedTask;
        }
    }
}
