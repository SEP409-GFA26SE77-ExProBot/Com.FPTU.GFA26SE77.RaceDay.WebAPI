using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public class OrganizerAssignmentSessionTests
{
    private const string Url = "https://tunnel-a.example";
    private const string ReaderId = "rd-1";
    private const string Epc2001 = "E20000112233445566778899";
    private const string Epc2002 = "E2000011223344556677889A";
    private static readonly Guid OrganizerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DistanceId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Registration2001 = Guid.Parse("20010000-0000-4000-8000-000000002001");
    private static readonly Guid Registration2002 = Guid.Parse("20020000-0000-4000-8000-000000002002");
    private static readonly Guid OnlineRequestId = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2");
    private static readonly DateTime When = new(2026, 12, 8, 5, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Offline_2001_then_online_2002_writes_the_api_for_2002()
    {
        using var dir = new TempDir();
        var store = new OfflineAssignmentStore(dir.Path);
        var session = new OrganizerAssignmentSession();
        var creates = new List<(Guid Registration, string Reader)>();
        var confirms = new List<(Guid Request, string Tag)>();

        session.ChooseOffline(Pick(Registration2001, "2001"), ReaderId);
        var localId = session.OpenLocalRead();
        var localReport = Held(localId, Registration2001, Epc2001);
        Assert.True(session.Matches(localReport));
        session.NoteHeld(Epc2001);
        var saved = session.ConfirmOffline(store, Url, When);

        Assert.Equal(OfflineAssignmentOutcome.SavedLocal, saved.Outcome);
        Assert.Equal(Epc2001, store.List(Url, OrganizerId, EventId).Single().Epc);
        Assert.Empty(creates);
        Assert.Empty(confirms);

        session.ChooseOnline(Registration2002, "2002", ReaderId);
        Assert.Equal(AssignmentMode.Online, session.Mode);
        Assert.Equal(Registration2002, session.RegistrationId);
        Assert.Equal(ReaderId, session.ReaderId);
        Assert.Null(session.RequestId);
        Assert.False(session.CanConfirm(null));
        Assert.Equal("EPC: —", session.HeldLine());
        Assert.Equal(Epc2001, store.List(Url, OrganizerId, EventId).Single().Epc);

        var created = await session.BeginOnlineAsync(
            (registration, reader, _) =>
            {
                creates.Add((registration, reader));
                return Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
                {
                    RequestId = OnlineRequestId,
                    RegistrationId = registration,
                    ReaderId = reader,
                    Status = "Reading",
                    TagIds = []
                }));
            },
            CancellationToken.None);
        Assert.True(created.Attachable);
        Assert.True(created.Created.Succeeded);
        Assert.Equal([(Registration2002, ReaderId)], creates);

        var onlineReport = Held(OnlineRequestId, Registration2002, Epc2002);
        Assert.True(session.Matches(onlineReport));
        session.NoteHeld(Epc2002);
        var confirmed = await session.ConfirmOnlineAsync(
            (requestId, tag, _) =>
            {
                confirms.Add((requestId, tag));
                return Task.FromResult(ApiCall<AssignmentItem>.Ok(new AssignmentItem { Created = true, TagId = tag }));
            },
            CancellationToken.None);

        Assert.NotNull(confirmed);
        Assert.True(confirmed.Succeeded);
        Assert.Equal([(OnlineRequestId, Epc2002)], confirms);
        Assert.Equal(Epc2001, store.List(Url, OrganizerId, EventId).Single().Epc);
        Assert.DoesNotContain(store.List(Url, OrganizerId), item => item.RegistrationId == Registration2002);
    }

    [Fact]
    public async Task Choosing_online_2001_again_writes_the_api_for_the_same_registration()
    {
        using var dir = new TempDir();
        var store = new OfflineAssignmentStore(dir.Path);
        var session = new OrganizerAssignmentSession();
        var creates = new List<Guid>();
        var confirms = new List<Guid>();

        session.ChooseOffline(Pick(Registration2001, "2001"), ReaderId);
        session.ChooseOnline(Registration2001, "2001", ReaderId);

        Assert.Equal(AssignmentMode.Online, session.Mode);
        Assert.Equal(Registration2001, session.RegistrationId);
        Assert.Equal(ReaderId, session.ReaderId);

        await session.BeginOnlineAsync(
            (registration, reader, _) =>
            {
                creates.Add(registration);
                Assert.Equal(ReaderId, reader);
                return Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
                {
                    RequestId = OnlineRequestId,
                    RegistrationId = registration,
                    ReaderId = reader,
                    Status = "Reading"
                }));
            },
            CancellationToken.None);
        Assert.True(session.Matches(Held(OnlineRequestId, Registration2001, Epc2002)));
        session.NoteHeld(Epc2002);
        var confirmed = await session.ConfirmOnlineAsync(
            (requestId, _, _) =>
            {
                confirms.Add(requestId);
                return Task.FromResult(ApiCall<AssignmentItem>.Ok(new AssignmentItem { Created = true }));
            },
            CancellationToken.None);

        Assert.Equal([Registration2001], creates);
        Assert.NotNull(confirmed);
        Assert.Equal([OnlineRequestId], confirms);
        Assert.Empty(store.List(Url, OrganizerId, EventId));
        Assert.Equal(AssignmentMode.Online, session.Mode);
        Assert.Equal(Registration2001, session.RegistrationId);
        Assert.Equal(ReaderId, session.ReaderId);
    }

    [Fact]
    public async Task Late_epc_after_cancel_writes_nothing()
    {
        using var dir = new TempDir();
        var store = new OfflineAssignmentStore(dir.Path);
        var session = new OrganizerAssignmentSession();
        var confirms = 0;

        session.ChooseOnline(Registration2002, "2002", ReaderId);
        await session.BeginOnlineAsync(
            (_, _, _) => Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
            {
                RequestId = OnlineRequestId,
                RegistrationId = Registration2002,
                ReaderId = ReaderId,
                Status = "Reading"
            })),
            CancellationToken.None);
        var report = Held(OnlineRequestId, Registration2002, Epc2002);
        Assert.True(session.Matches(report));
        session.NoteHeld(Epc2002);

        session.Cancel();
        var confirmed = await session.ConfirmOnlineAsync(
            (_, _, _) =>
            {
                confirms++;
                return Task.FromResult(ApiCall<AssignmentItem>.Ok(new AssignmentItem { Created = true }));
            },
            CancellationToken.None);
        var offline = session.ConfirmOffline(store, Url, When);

        Assert.Null(confirmed);
        Assert.Equal(0, confirms);
        Assert.Equal(OfflineAssignmentOutcome.WriteFailed, offline.Outcome);
        Assert.Empty(store.List(Url, OrganizerId));
        Assert.Null(session.RequestId);
        Assert.Equal("EPC: —", session.HeldLine());

        Assert.False(session.Matches(report));
        Assert.Null(session.RequestId);
        Assert.Equal("EPC: —", session.HeldLine());
        Assert.Empty(store.List(Url, OrganizerId));
    }

    [Theory]
    [InlineData("bib")]
    [InlineData("reader")]
    [InlineData("cancel")]
    public async Task Late_create_is_not_attached_when_the_session_changes(string change)
    {
        var session = new OrganizerAssignmentSession();
        session.ChooseOnline(Registration2001, "2001", ReaderId);
        var gate = new TaskCompletionSource<ApiCall<ReadRequestItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = session.BeginOnlineAsync((_, _, _) => gate.Task, CancellationToken.None);

        switch (change)
        {
            case "bib":
                session.ChooseOnline(Registration2002, "2002", ReaderId);
                break;
            case "reader":
                session.SetReader("rd-2");
                break;
            default:
                session.Cancel();
                break;
        }

        var staleId = Guid.Parse("cccccccc-cccc-4ccc-8ccc-ccccccccccc1");
        gate.SetResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
        {
            RequestId = staleId,
            RegistrationId = Registration2001,
            ReaderId = ReaderId,
            Status = "Reading",
            TagIds = ["E20000112233445566778899"]
        }));
        var started = await pending;

        Assert.False(started.Attachable);
        Assert.Equal(staleId, started.RequestToCancel);
        Assert.Null(session.RequestId);
        Assert.Equal("EPC: —", session.HeldLine());
        Assert.NotEqual(staleId, session.RequestId);
        if (change == "bib")
        {
            Assert.Equal(AssignmentMode.Online, session.Mode);
            Assert.Equal(Registration2002, session.RegistrationId);
            Assert.Equal("2002", session.BibNumber);
            Assert.Equal(ReaderId, session.ReaderId);
        }
        else if (change == "reader")
        {
            Assert.Equal(Registration2001, session.RegistrationId);
            Assert.Equal("2001", session.BibNumber);
            Assert.Equal("rd-2", session.ReaderId);
        }
        else
        {
            Assert.Equal(Registration2001, session.RegistrationId);
            Assert.Equal("2001", session.BibNumber);
        }
    }

    [Fact]
    public void The_form_switches_mode_only_after_the_suppress_check()
    {
        var folder = RepoFolder(Path.Combine("src", "Gateways", "RaceDay.RfidGateway.WinForms"));
        var source = string.Join(
            Environment.NewLine,
            Directory.EnumerateFiles(folder, "OrganizerMainForm*.cs").Select(File.ReadAllText));
        var handler = source.IndexOf("private void OnAssignmentSelectionChanged(bool bibChanged)", StringComparison.Ordinal);
        var suppress = source.IndexOf("if (_suppress > 0)", handler, StringComparison.Ordinal);
        var choose = source.IndexOf("_assignment.ChooseOnline(", handler, StringComparison.Ordinal);

        Assert.True(handler >= 0);
        Assert.True(suppress > handler);
        Assert.True(choose > suppress);
        Assert.DoesNotContain("if (_offlineAssign is not null)", source);
    }

    private static AssignmentReadReport Held(Guid requestId, Guid registrationId, string epc) =>
        new(requestId, ReaderId, registrationId, AssignmentReadState.Held, 1, false, AssignmentRoundKind.Tags, epc);

    private static OfflineAssignPick Pick(Guid registrationId, string bib) =>
        new(OrganizerId, EventId, "Giải", DistanceId, "10K", registrationId, bib, "Vận động viên", "profile.json");

    private static string RepoFolder(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relative);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(relative);
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("raceday-assign-").FullName;

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
