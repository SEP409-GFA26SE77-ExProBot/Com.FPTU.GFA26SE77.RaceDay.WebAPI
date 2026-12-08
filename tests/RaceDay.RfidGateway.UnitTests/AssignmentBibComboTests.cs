using System.Reflection;
using System.Runtime.InteropServices;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.WinForms;

namespace RaceDay.RfidGateway.UnitTests;

public class AssignmentBibComboTests
{
    private const int WmCommand = 0x0111;
    private const int WmReflect = 0x2000;
    private const int SelectionOk = 9;
    private const int SelectionCancel = 10;
    private const int CloseUp = 8;
    private const string ReaderId = "rd-1";
    private static readonly Guid Registration2001 = Guid.Parse("20010000-0000-4000-8000-000000002001");
    private static readonly Guid Registration2002 = Guid.Parse("20020000-0000-4000-8000-000000002002");

    [Fact]
    public void Esc_or_clicking_away_keeps_the_offline_bib()
    {
        RunSta(() =>
        {
            using var host = new FormHost();
            host.ChooseOffline2001();

            var commits = host.Commits;
            host.Reflect(SelectionCancel);
            host.Reflect(CloseUp);

            Assert.Equal(commits, host.Commits);
            Assert.True(host.Closes >= 1);
            Assert.Equal(AssignmentMode.Offline, host.Session.Mode);
            Assert.Equal(Registration2001, host.Session.RegistrationId);
            Assert.Equal("2001", host.Session.BibNumber);
            Assert.Equal(ReaderId, host.Session.ReaderId);
        });
    }

    [Fact]
    public void Committing_the_same_bib_switches_to_online()
    {
        RunSta(() =>
        {
            using var host = new FormHost();
            host.ChooseOffline2001();

            var indexChanges = host.IndexChanges;
            host.Reflect(SelectionOk);

            Assert.Equal(indexChanges, host.IndexChanges);
            Assert.Equal(AssignmentMode.Online, host.Session.Mode);
            Assert.Equal(Registration2001, host.Session.RegistrationId);
            Assert.Equal("2001", host.Session.BibNumber);
            Assert.Equal(ReaderId, host.Session.ReaderId);
        });
    }

    [Fact]
    public void Committing_bib_2002_uses_that_registration_for_the_request_and_confirm()
    {
        RunSta(() =>
        {
            using var host = new FormHost();
            host.ChooseOffline2001();
            host.Bibs.SelectedIndex = 1;

            Assert.Equal("2002", host.Bibs.SelectedItem!.ToString());
            Assert.Equal(AssignmentMode.Online, host.Session.Mode);
            Assert.Equal(Registration2002, host.Session.RegistrationId);
            Assert.Equal("2002", host.Session.BibNumber);
            Assert.Equal(ReaderId, host.Session.ReaderId);

            Guid? createdFor = null;
            var requestId = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2");
            var started = host.Session.BeginOnlineAsync(
                (registration, reader, _) =>
                {
                    createdFor = registration;
                    Assert.Equal(ReaderId, reader);
                    return Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
                    {
                        RequestId = requestId,
                        RegistrationId = registration,
                        ReaderId = reader,
                        Status = "Reading"
                    }));
                },
                CancellationToken.None).GetAwaiter().GetResult();

            Assert.True(started.Attachable);
            Assert.Null(started.RequestToCancel);
            Assert.Equal(Registration2002, createdFor);
            Assert.Equal(requestId, host.Session.RequestId);
            host.Session.NoteHeld("E2000011223344556677889A");
            Assert.Equal("BIB 2002 · EPC: E2000011223344556677889A", host.Session.HeldLine());
            var confirmed = host.Session.ConfirmOnlineAsync(
                (id, tag, _) =>
                {
                    Assert.Equal(requestId, id);
                    Assert.Equal("E2000011223344556677889A", tag);
                    return Task.FromResult(ApiCall<AssignmentItem>.Ok(new AssignmentItem
                    {
                        Created = true,
                        TagId = tag
                    }));
                },
                CancellationToken.None).GetAwaiter().GetResult();
            Assert.NotNull(confirmed);
            Assert.True(confirmed.Succeeded);
            Assert.Equal(Registration2002, host.Session.RegistrationId);
            Assert.Equal("2002", host.Session.BibNumber);
        });
    }

    [Fact]
    public void Reloading_the_list_keeps_the_open_session()
    {
        RunSta(() =>
        {
            using var host = new FormHost();
            host.ChooseOffline2001();
            host.Suppress = 1;
            host.Bibs.SelectedIndex = 1;
            host.Reflect(SelectionOk);
            host.Suppress = 0;

            Assert.Equal(AssignmentMode.Offline, host.Session.Mode);
            Assert.Equal(Registration2001, host.Session.RegistrationId);
            Assert.Equal("2001", host.Session.BibNumber);
            Assert.Equal(ReaderId, host.Session.ReaderId);
        });
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new Xunit.Sdk.XunitException(error.ToString());
        }
    }

    private static OfflineAssignPick Pick() =>
        new(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "Giải",
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            "10K",
            Registration2001,
            "2001",
            "Vận động viên",
            "profile.json");

    private sealed class FormHost : IDisposable
    {
        private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly OrganizerMainForm _form = new()
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000)
        };
        private readonly FieldInfo _suppress = typeof(OrganizerMainForm).GetField("_suppress", Flags)!;

        public ComboBox Bibs { get; }
        public OrganizerAssignmentSession Session { get; }
        public int Closes { get; private set; }
        public int Commits { get; private set; }
        public int IndexChanges { get; private set; }

        public int Suppress
        {
            get => (int)_suppress.GetValue(_form)!;
            set => _suppress.SetValue(_form, value);
        }

        public FormHost()
        {
            Bibs = (ComboBox)typeof(OrganizerMainForm).GetField("_bibs", Flags)!.GetValue(_form)!;
            var readers = (ComboBox)typeof(OrganizerMainForm).GetField("_assignReaders", Flags)!.GetValue(_form)!;
            Session = (OrganizerAssignmentSession)typeof(OrganizerMainForm).GetField("_assignment", Flags)!.GetValue(_form)!;
            _form.Show();
            Bibs.DropDownClosed += (_, _) => Closes++;
            Bibs.SelectionChangeCommitted += (_, _) => Commits++;
            Bibs.SelectedIndexChanged += (_, _) => IndexChanges++;
            Suppress = 1;
            Bibs.Items.Add(new OrganizerMainForm.Choice(Registration2001, "2001", "2001"));
            Bibs.Items.Add(new OrganizerMainForm.Choice(Registration2002, "2002", "2002"));
            readers.Items.Add(new OrganizerMainForm.Choice(Guid.Empty, ReaderId, ReaderId));
            readers.SelectedIndex = 0;
            Bibs.SelectedIndex = 0;
            Suppress = 0;
        }

        public void ChooseOffline2001() => Session.ChooseOffline(Pick(), ReaderId);

        public void Reflect(int notification)
        {
            var packed = (IntPtr)(notification << 16);
            SendMessage(Bibs.Handle, WmReflect + WmCommand, packed, Bibs.Handle);
        }

        public void Dispose() => _form.Dispose();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
