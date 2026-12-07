using RaceDay.RfidGateway.Organizer;

namespace RaceDay.RfidGateway.UnitTests;

public class AssignmentWatchTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid RegistrationId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid RequestId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid NextRequestId = Guid.Parse("55555555-5555-4555-8555-555555555555");

    [Fact]
    public void An_Expired_Request_Renews_Only_While_The_Same_Operation_Is_Waiting()
    {
        var watch = Started();

        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Reading"), true, RegistrationId, "rd-1"));
        Assert.Equal(AssignmentRenewal.Renew, watch.Decide(Item(RequestId, "Expired"), true, RegistrationId, "rd-1"));
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Expired"), false, RegistrationId, "rd-1"));
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Expired"), true, Guid.NewGuid(), "rd-1"));
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Expired"), true, RegistrationId, "rd-2"));
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Cancelled"), true, RegistrationId, "rd-1"));
    }

    [Fact]
    public void A_Late_Snapshot_Of_The_Old_Request_Is_Ignored_After_Renewal()
    {
        var watch = Started();
        Assert.True(watch.TryBeginRenewal());
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Expired"), true, RegistrationId, "rd-1"));
        watch.Replace(NextRequestId);

        Assert.Equal(NextRequestId, watch.RequestId);
        Assert.Equal(AssignmentRenewal.Ignore, watch.Decide(Item(RequestId, "Expired"), true, RegistrationId, "rd-1"));
        Assert.Equal(AssignmentRenewal.Ignore, watch.Decide(Item(RequestId, "Observed"), true, RegistrationId, "rd-1"));
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(NextRequestId, "Reading"), true, RegistrationId, "rd-1"));
    }

    [Fact]
    public void Holding_An_Epc_Does_Not_Renew_Or_Move_It()
    {
        var watch = Started();
        watch.NoteHeld(Guid.NewGuid());
        Assert.False(watch.Holding);
        watch.NoteHeld(RequestId);

        Assert.True(watch.Holding);
        Assert.False(watch.TryBeginRenewal());
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Expired"), true, RegistrationId, "rd-1"));
        watch.Replace(NextRequestId);
        Assert.Equal(RequestId, watch.RequestId);
    }

    [Fact]
    public void Cancel_Stop_Close_Or_Session_Change_Ends_The_Operation()
    {
        var watch = Started();
        watch.End();

        Assert.False(watch.Active);
        Assert.False(watch.TryBeginRenewal());
        Assert.Equal(AssignmentRenewal.None, watch.Decide(Item(RequestId, "Expired"), true, RegistrationId, "rd-1"));
    }

    [Fact]
    public void The_Gateway_Label_Shows_23_Dbm_Only_When_The_Device_Returned_It()
    {
        Assert.Equal(
            "Gateway: Đang quét checkpoint · rd-1",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", true, null));
        Assert.Equal(
            "Gateway: Đang quét checkpoint · 23 dBm · rd-1",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", true, null, "23 dBm"));
        Assert.Equal(
            "Gateway: Đang quét checkpoint · 21 dBm · rd-1",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", true, null, "21 dBm"));
        Assert.DoesNotContain(
            "23 dBm",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", false, "Reading", "23 dBm"));
    }

    private static AssignmentWatch Started()
    {
        var watch = new AssignmentWatch();
        watch.Begin(EventId, RegistrationId, "rd-1", RequestId);
        return watch;
    }

    private static ReadRequestItem Item(Guid requestId, string status) => new()
    {
        RequestId = requestId,
        RegistrationId = RegistrationId,
        ReaderId = "rd-1",
        Status = status
    };
}
