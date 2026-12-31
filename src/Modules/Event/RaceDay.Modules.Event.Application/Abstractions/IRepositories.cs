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
    /// Tên giải đã có ở giải khác trên toàn hệ thống (mọi trạng thái, mọi BTC).
    /// So sánh sau khi bỏ khoảng trắng đầu/cuối, không phân biệt hoa thường.
    /// </summary>
    Task<bool> NameExistsAsync(string name, Guid? excludeEventId, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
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
    Task<IReadOnlyList<EventRegistration>> ListByRunnerAsync(Guid userId, CancellationToken cancellationToken = default)
        => ListByUserAsync(userId, cancellationToken);
    Task<bool> ExistsForUserDistanceAsync(Guid eventId, Guid distanceId, Guid userId, CancellationToken cancellationToken = default);
    /// <summary>Đơn còn hiệu lực (không Rejected/Cancelled) của CHÍNH chủ tài khoản trên giải — bỏ qua đơn đăng ký hộ.</summary>
    Task<IReadOnlyList<EventRegistration>> ListActiveByUserEventAsync(Guid eventId, Guid userId, CancellationToken cancellationToken = default);
    /// <summary>Đơn còn hiệu lực trên giải có CCCD (đã chuẩn hoá) thuộc danh sách — gồm cả đơn đăng ký hộ.</summary>
    Task<IReadOnlyList<EventRegistration>> ListActiveByEventAndIdNumbersAsync(
        Guid eventId,
        IReadOnlyCollection<string> normalizedIdNumbers,
        CancellationToken cancellationToken = default);
    /// <summary>Đơn còn hiệu lực trên giải gửi vé về email này (đã chuẩn hoá) — gồm cả đơn đăng ký hộ.</summary>
    Task<IReadOnlyList<EventRegistration>> ListActiveByEventAndEmailAsync(
        Guid eventId,
        string normalizedEmail,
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
    Task<bool> ExistsActiveStaffUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default);
    /// <summary>Phân công chưa Revoked của hồ sơ trong giải (mỗi hồ sơ tối đa một).</summary>
    Task<EventStaffMember?> GetOpenAssignmentAsync(
        Guid eventId,
        Guid organizerStaffId,
        CancellationToken cancellationToken = default);
    /// <summary>Mọi phân công của hồ sơ (kể cả đã Revoked), kèm thông tin giải.</summary>
    Task<IReadOnlyList<StaffAssignmentWithEvent>> ListByProfileWithEventsAsync(
        Guid organizerStaffId,
        CancellationToken cancellationToken = default);
    /// <summary>Phân công chưa Revoked của các hồ sơ, kèm thông tin giải (cho danh sách nhân sự).</summary>
    Task<IReadOnlyList<StaffAssignmentWithEvent>> ListOpenByProfilesWithEventsAsync(
        IReadOnlyCollection<Guid> organizerStaffIds,
        CancellationToken cancellationToken = default);
    /// <summary>
    /// Giải khác (không phải <paramref name="excludeEventId"/>, chưa huỷ) mà hồ sơ đang được phân công
    /// và có khoảng ngày giao với [start, end].
    /// </summary>
    Task<IReadOnlyList<StaffScheduleConflict>> ListScheduleConflictsAsync(
        Guid organizerStaffId,
        Guid excludeEventId,
        DateOnly start,
        DateOnly end,
        CancellationToken cancellationToken = default);
    /// <summary>
    /// Phân công chưa Revoked của giải <paramref name="eventId"/> sẽ trùng lịch nếu giải có ngày [start, end]
    /// (so với giải khác của cùng hồ sơ). Trả entity đang theo dõi để Revoke cùng lần lưu.
    /// </summary>
    Task<IReadOnlyList<(EventStaffMember Member, StaffScheduleConflict Conflict)>> ListEventScheduleConflictsAsync(
        Guid eventId,
        DateOnly start,
        DateOnly end,
        CancellationToken cancellationToken = default);
    /// <summary>Tên nhân sự của phân công (đọc từ hồ sơ).</summary>
    Task<string?> GetDisplayNameAsync(Guid memberId, CancellationToken cancellationToken = default);
    Task AddAsync(EventStaffMember member, CancellationToken cancellationToken = default);
    void Update(EventStaffMember member);
    Task<IReadOnlyList<EventStaffMember>> ListInvitedByUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
    /// <summary>Phân công Active của tài khoản, bỏ qua hồ sơ đã bị xoá khỏi Organizer.</summary>
    Task<IReadOnlyList<EventStaffMember>> ListActiveByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Một phân công kèm thông tin giải (tên, trạng thái, ngày). <c>StartTime</c> = giờ xuất phát sớm nhất của các cự ly
/// (không có thì của giải).
/// </summary>
public sealed record StaffAssignmentWithEvent(
    EventStaffMember Member,
    string EventName,
    RaceEventStatus EventStatus,
    DateOnly EventDate,
    DateOnly? EndDate,
    TimeOnly? StartTime);

/// <summary>Giải bị trùng lịch với giải đang xét.</summary>
public sealed record StaffScheduleConflict(
    Guid OrganizerStaffId,
    Guid EventId,
    string EventName,
    DateOnly EventDate,
    DateOnly? EndDate);

public interface IOrganizerStaffRepository
{
    Task<OrganizerStaff?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrganizerStaff>> ListByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default);
    /// <summary>Hồ sơ chưa Removed đang giữ email (bất kỳ Organizer nào).</summary>
    Task<OrganizerStaff?> GetHolderByEmailAsync(string email, CancellationToken cancellationToken = default);
    /// <summary>Hồ sơ chưa Removed đang giữ tài khoản.</summary>
    Task<OrganizerStaff?> GetHolderByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
    /// <summary>Hồ sơ Removed có email này, mới xoá nhất trước.</summary>
    Task<IReadOnlyList<OrganizerStaff>> ListRemovedByEmailAsync(
        string email,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrganizerStaff>> ListByOrganizerAsync(
        Guid organizerUserId,
        EventStaffRole? role,
        OrganizerStaffStatus? status,
        string? search,
        CancellationToken cancellationToken = default);
    Task<int> CountActiveByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrganizerStaff>> ListInvitedByUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
    Task AddAsync(OrganizerStaff profile, CancellationToken cancellationToken = default);
    void Update(OrganizerStaff profile);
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
