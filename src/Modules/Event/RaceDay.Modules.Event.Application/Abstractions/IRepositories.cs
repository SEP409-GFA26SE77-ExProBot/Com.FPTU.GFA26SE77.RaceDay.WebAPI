using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Packages;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Event.Domain.Supplies;

namespace RaceDay.Modules.Event.Application.Abstractions;

public interface IRaceEventRepository
{
    Task<RaceEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<RaceEvent?> GetByIdWithDetailsAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RaceEvent>> ListByStatusAsync(RaceEventStatus status, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RaceEvent>> ListPublicAsync(CancellationToken cancellationToken = default);
    /// <summary>Giải public trừ giải do <paramref name="excludeOrganizerUserId"/> tổ chức (null = không loại giải nào).</summary>
    Task<IReadOnlyList<RaceEvent>> ListDiscoverableAsync(Guid? excludeOrganizerUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RaceEvent>> ListByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default);
    /// <summary>Manager list: every status except Draft (or one status), newest event date first. Search = name, location, organizer name/email.</summary>
    Task<(IReadOnlyList<RaceEvent> Items, int Total)> ListForManagerAsync(
        RaceEventStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task AddAsync(RaceEvent raceEvent, CancellationToken cancellationToken = default);
    void Update(RaceEvent raceEvent);
    /// <summary>
    /// Upsert cự ly theo Id (có Id thuộc event → update; không Id → insert;
    /// Id cũ không còn trong list → xóa nếu chưa có registration).
    /// Giữ Id ổn định để map/staff/reg không gãy. Cập nhật ticketPricing tùy chọn.
    /// </summary>
    Task PersistDistanceReplaceAsync(
        Guid eventId,
        IReadOnlyList<EventDistance> distances,
        string? ticketPricingJson,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Thay documents bằng ExecuteDelete + AddRange (tránh concurrency khi Clear navigation).
    /// </summary>
    Task PersistDocumentsReplaceAsync(
        Guid eventId,
        IReadOnlyList<EventDocument> documents,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomic +1 RegisteredCount khi còn chỗ. Caller reload aggregate sau khi true.
    /// </summary>
    Task<bool> TryReserveDistanceSlotAsync(Guid distanceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomic -1 RegisteredCount (floor 0). Dùng khi nhả hold / refund đồng bộ count.
    /// </summary>
    Task ReleaseDistanceSlotAsync(Guid distanceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks checkpoints just added to a tracked distance as new rows. Needed because their Guid key is set
    /// client-side, so change detection alone would treat them as existing rows.
    /// </summary>
    void AddCheckpoints(IEnumerable<EventCheckpoint> checkpoints);
}

public interface IEventRegistrationRepository
{
    Task<EventRegistration?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventRegistration>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventRegistration>> ListByUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<bool> ExistsForUserDistanceAsync(Guid eventId, Guid distanceId, Guid userId, CancellationToken cancellationToken = default);
    /// <summary>Đơn còn hiệu lực (không Rejected/Cancelled) của CHÍNH chủ tài khoản trên giải — bỏ qua đơn đăng ký hộ.</summary>
    Task<IReadOnlyList<EventRegistration>> ListActiveByUserEventAsync(Guid eventId, Guid userId, CancellationToken cancellationToken = default);
    /// <summary>Đơn còn hiệu lực trên giải có CCCD (đã chuẩn hoá) thuộc danh sách — gồm cả đơn đăng ký hộ.</summary>
    Task<IReadOnlyList<EventRegistration>> ListActiveByEventAndIdNumbersAsync(
        Guid eventId,
        IReadOnlyCollection<string> normalizedIdNumbers,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventRegistration>> ListByGroupAsync(Guid groupId, CancellationToken cancellationToken = default);
    /// <summary>Cấp BIB tiếp theo theo dải của cự ly đăng ký (số 4 chữ số).</summary>
    Task<string> NextBibNumberAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RunnerEmergencyContactDto>> LookupEmergencyContactsAsync(
        Guid eventId, string bibNumber, Guid? distanceId, CancellationToken cancellationToken);

    Task<EventRegistration?> GetByEventAndBibAsync(
        Guid eventId,
        string bibNumber,
        CancellationToken cancellationToken = default);
    Task<EventRegistration?> GetByEventDistanceAndUserAsync(
        Guid eventId,
        Guid distanceId,
        Guid userId,
        CancellationToken cancellationToken = default);
    /// <summary>Đăng ký trên giải có IdNumber (CCCD/giấy tờ) khớp, đã bỏ khoảng trắng/dấu, không phân biệt hoa thường.</summary>
    Task<IReadOnlyList<EventRegistration>> ListByEventAndIdNumberAsync(
        Guid eventId,
        string normalizedIdNumber,
        CancellationToken cancellationToken = default);
    Task<EventRegistration?> GetConfirmedByEventAndUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default);
    Task<EventRegistration?> GetFinishedByEventAndUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default);
    Task AddAsync(EventRegistration registration, CancellationToken cancellationToken = default);
    void Update(EventRegistration registration);

    /// <summary>
    /// Giành quyền nhả chỗ đang giữ của đơn chờ TT (UPDATE có điều kiện, nguyên tử).
    /// true = lần gọi này là lần duy nhất được nhả slot → caller gọi <c>ReleaseDistanceSlotAsync</c>.
    /// Hai luồng hủy cùng lúc (hủy nhóm + job hết hạn) không trừ RegisteredCount hai lần.
    /// </summary>
    Task<bool> TryClaimSlotHoldAsync(Guid registrationId, CancellationToken cancellationToken = default)
        => Task.FromResult(true);
}

public interface IRegistrationGroupRepository
{
    Task<RegistrationGroup?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(RegistrationGroup group, CancellationToken cancellationToken = default);
    void Update(RegistrationGroup group);
}

public interface IRegistrationCheckpointPassageRepository
{
    Task<RegistrationCheckpointPassage?> GetByRegistrationCheckpointAsync(
        Guid registrationId,
        Guid checkpointId,
        CancellationToken cancellationToken = default);
    Task AddAsync(RegistrationCheckpointPassage passage, CancellationToken cancellationToken = default);

    /// <summary>Checkpoints among <paramref name="checkpointIds"/> that have at least one stored passage.</summary>
    Task<IReadOnlyCollection<Guid>> ListCheckpointIdsWithPassagesAsync(
        IReadOnlyCollection<Guid> checkpointIds,
        CancellationToken cancellationToken = default);
}

public interface IEventPackagePurchaseRepository
{
    Task<EventPackagePurchase?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventPackagePurchase>> ListByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default);
    Task<int> CountByDurationMonthsAsync(int durationMonths, CancellationToken cancellationToken = default);
    Task<int> CountByParticipantCapAsync(int participantCap, CancellationToken cancellationToken = default);
    Task<Dictionary<int, int>> CountGroupByDurationMonthsAsync(CancellationToken cancellationToken = default);
    Task<Dictionary<int, int>> CountGroupByParticipantCapAsync(CancellationToken cancellationToken = default);
    Task AddAsync(EventPackagePurchase purchase, CancellationToken cancellationToken = default);
    void Update(EventPackagePurchase purchase);
}

public interface IPromoCodeRepository
{
    Task<PromoCode?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<PromoCode?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PromoCode>> ListAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PromoCode>> ListActiveAsync(DateTime now, CancellationToken cancellationToken = default);
    Task<bool> ExistsByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task AddAsync(PromoCode promo, CancellationToken cancellationToken = default);
    void Update(PromoCode promo);
}

public interface IPackageDurationOptionRepository
{
    Task<PackageDurationOption?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PackageDurationOption?> GetActiveByMonthsAsync(int months, DateTime utcNow, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PackageDurationOption>> ListAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PackageDurationOption>> ListActiveAsync(DateTime utcNow, CancellationToken cancellationToken = default);
    Task<bool> ExistsByMonthsAsync(int months, CancellationToken cancellationToken = default);
    Task AddAsync(PackageDurationOption option, CancellationToken cancellationToken = default);
    void Update(PackageDurationOption option);
    void Remove(PackageDurationOption option);
}

public interface IPackageCapacityOptionRepository
{
    Task<PackageCapacityOption?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PackageCapacityOption?> GetActiveByCapAsync(int maxParticipants, DateTime utcNow, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PackageCapacityOption>> ListAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PackageCapacityOption>> ListActiveAsync(DateTime utcNow, CancellationToken cancellationToken = default);
    Task<bool> ExistsByCapAsync(int maxParticipants, CancellationToken cancellationToken = default);
    Task AddAsync(PackageCapacityOption option, CancellationToken cancellationToken = default);
    void Update(PackageCapacityOption option);
    void Remove(PackageCapacityOption option);
}

public interface IEventStaffMemberRepository
{
    Task<EventStaffMember?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventStaffMember>> ListByEventAsync(
        Guid eventId,
        EventStaffRole? role = null,
        CancellationToken cancellationToken = default);
    Task<bool> ExistsActiveEmailRoleAsync(
        Guid eventId,
        EventStaffRole role,
        string email,
        Guid? excludeMemberId = null,
        CancellationToken cancellationToken = default);
    Task<bool> ExistsActiveStaffUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default);
    Task AddAsync(EventStaffMember member, CancellationToken cancellationToken = default);
    void Update(EventStaffMember member);
    Task<IReadOnlyList<EventStaffMember>> ListInvitedByEmailOrUserAsync(
        string email,
        Guid userId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventStaffMember>> ListActiveByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

public interface IEventSupplyItemRepository
{
    Task<EventSupplyItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EventSupplyItem>> ListByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);
    Task AddAsync(EventSupplyItem item, CancellationToken cancellationToken = default);
    void Update(EventSupplyItem item);
    void Remove(EventSupplyItem item);
    Task RemoveAllForEventAsync(Guid eventId, CancellationToken cancellationToken = default);
}
