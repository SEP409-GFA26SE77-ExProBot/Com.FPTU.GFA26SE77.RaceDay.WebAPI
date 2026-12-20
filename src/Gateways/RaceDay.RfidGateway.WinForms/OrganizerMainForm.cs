using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.WinForms;

public sealed partial class OrganizerMainForm : Form
{
    private readonly OrganizerApiClient _api;
    private readonly string _preferencesPath;
    private readonly string _profileDirectory;
    private readonly HttpMessageHandler? _gatewayHandler;
    private readonly GatewayRunGate _gate = new();
    private readonly SelectionGeneration _selection = new();
    private readonly CheckpointScanSwitch _scan = new();
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1200 };
    private readonly System.Windows.Forms.Timer _timelineTimer = new() { Interval = 3000 };

    private readonly TextBox _username = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly TextBox _host = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly TextBox _port = new() { Text = "8899", Width = 80 };
    private readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9f),
        Dock = DockStyle.Fill
    };

    private readonly Label _session = new() { AutoSize = true, Text = "Chưa đăng nhập" };
    private readonly Label _raceDay = new() { AutoSize = true, Text = "RaceDay: Chưa kiểm tra" };
    private readonly Label _readerLink = new() { AutoSize = true, Text = "Đầu đọc: Chưa kiểm tra" };
    private readonly Label _keyState = new() { AutoSize = true, Text = "ServiceKey: (chưa cấu hình)" };
    private readonly Label _readStatus = new() { AutoSize = true, Text = "Yêu cầu: —" };
    private readonly Label _epc = new() { AutoSize = true, Font = new Font("Consolas", 12f), Text = "EPC: —" };
    private readonly Label _hint = new() { AutoSize = true, MaximumSize = new Size(980, 0), Text = AssignmentSessionPolicy.ReadPrompt };
    // Hai nhãn cùng một nội dung: trạng thái phiên Gateway dùng chung, hiện trên cả hai tab.
    private readonly Label _assignGateway = new() { AutoSize = true, MaximumSize = new Size(980, 0), Text = "Gateway: Đang dừng" };
    private readonly Label _gatewayState = new() { AutoSize = true, Margin = new Padding(12, 8, 0, 0), Text = "Gateway: Đang dừng" };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(8), Text = "" };

    private readonly ComboBox _events = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _distances = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _checkpoints = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _profiles = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _bibs = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _assignReaders = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };

    private readonly ListView _readers = new()
    {
        View = View.Details,
        FullRowSelect = true,
        GridLines = true,
        Dock = DockStyle.Fill
    };

    private readonly ListView _timeline = new()
    {
        View = View.Details,
        FullRowSelect = true,
        GridLines = true,
        Dock = DockStyle.Fill
    };

    private readonly Button _login = new() { Text = "Đăng nhập", AutoSize = true };
    private readonly Button _openStaff = new() { Text = "Race-staff", AutoSize = true };
    private readonly Button _logout = new() { Text = "Đăng xuất", AutoSize = true };
    private readonly Button _setOfflinePin = new() { Text = "Thiết lập PIN offline", AutoSize = true };
    private readonly Button _probeApi = new() { Text = "Kiểm tra RaceDay", AutoSize = true };
    private readonly Button _probeReader = new() { Text = "Kiểm tra TCP đầu đọc", AutoSize = true };
    private readonly Button _saveHost = new() { Text = "Lưu IP/cổng", AutoSize = true };
    private readonly Button _pair = new() { Text = "Ghép đầu đọc", AutoSize = true };
    private readonly Button _reissue = new() { Text = "Cấp lại mã", AutoSize = true };
    private readonly Button _revoke = new() { Text = "Thu hồi", AutoSize = true };
    private readonly Button _browse = new() { Text = "Chọn file…", AutoSize = true };
    private readonly Button _createProfile = new() { Text = "Tạo cấu hình", AutoSize = true };
    private readonly Button _editProfile = new() { Text = "Chỉnh sửa cấu hình…", AutoSize = true };
    private readonly Label _gatewayUrl = new()
    {
        AutoSize = true,
        MaximumSize = new Size(980, 0),
        Text = "URL Gateway (lần chạy sau): (chưa có file)"
    };
    private readonly Button _findReader = new() { Text = "Tìm đầu đọc", AutoSize = true };
    private readonly Button _refreshAdapters = new() { Text = "Làm mới", AutoSize = true };
    private readonly RadioButton _modeAp = new() { Text = "AP — đầu đọc phát Wi-Fi", AutoSize = true, Checked = true };
    private readonly RadioButton _modeSta = new() { Text = "STA — nhập IP thủ công", AutoSize = true };
    private readonly ComboBox _adapters = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        DropDownWidth = 760
    };
    private readonly Label _adapterLabel = new()
    {
        Text = "Adapter",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 8, 8, 0)
    };
    private readonly Label _adapterDetail = new()
    {
        AutoSize = true,
        MaximumSize = new Size(980, 0),
        Text = "Chưa chọn adapter."
    };
    private readonly Label _apHint = new()
    {
        AutoSize = true,
        MaximumSize = new Size(980, 0),
        Text = "Kết nối Windows vào Wi-Fi do đầu đọc phát, rồi chọn đúng adapter. Tìm đầu đọc chỉ thử một địa chỉ gateway IPv4 của adapter đó, một lần TCP, không gửi lệnh thiết bị."
    };
    private readonly Button _read = new() { Text = "Đọc thẻ", AutoSize = true };
    private readonly Button _pickOfflineBib = new() { Text = "Gán từ danh sách đã lưu", AutoSize = true };
    private readonly Label _assignBanner = new()
    {
        AutoSize = true,
        MaximumSize = new Size(980, 0),
        Text = "Gán online: chọn BIB và đầu đọc đã ghép trên RaceDay."
    };
    private readonly Button _confirm = new() { Text = "Xác nhận gán", AutoSize = true };
    private readonly Button _cancelRead = new() { Text = "Hủy yêu cầu", AutoSize = true };
    private readonly Button _retry = new() { Text = "Thử lại", AutoSize = true };
    private readonly Button _syncAssignments = new() { Text = "Đồng bộ", AutoSize = true };
    private readonly Button _startGateway = new() { Text = "Chạy Gateway", AutoSize = true };
    private readonly Button _stopGateway = new() { Text = "Dừng Gateway", AutoSize = true };
    private readonly Button _startScan = new() { Text = "Bật quét checkpoint", AutoSize = true };
    private readonly Button _reloadTimeline = new() { Text = "Xem timeline", AutoSize = true };
    private readonly Button _exportScans = new() { Text = "Xuất CSV lượt quét", AutoSize = true };
    private readonly Label _timingBoard = new()
    {
        AutoSize = true,
        MaximumSize = new Size(980, 0),
        Text = "Timing trên máy: chưa có lượt."
    };
    private readonly OfflineTimingRecorder _timingCapture;
    private readonly OfflineAssignmentStore _assignments;
    private readonly LocalAssignmentGate _localAssign = new();
    private readonly System.Windows.Forms.Timer _timingTimer = new() { Interval = 1000 };
    private readonly Button _downloadBibs = new() { Text = "Tải danh sách BIB", AutoSize = true };
    private readonly Button _cancelDownload = new() { Text = "Hủy tải BIB", AutoSize = true };
    private readonly Button _openSavedBibs = new() { Text = "Mở danh sách BIB đã lưu", AutoSize = true };
    private readonly Label _savedRoster = new()
    {
        AutoSize = true,
        MaximumSize = new Size(980, 0),
        Text = "Danh sách BIB trên máy: bấm «Mở danh sách BIB đã lưu» để xem bản đã tải. Không cần mạng."
    };
    private readonly OfflineBibStore _offlineBibs;
    private readonly OfflineOperatorLock _operatorLock;

    private string? _token;
    private Guid _authenticatedOrganizerId;
    private string? _authenticatedEnvironmentKey;
    private Guid _unlockedOrganizerId;
    private string? _unlockedEnvironmentKey;
    private JsonObject? _draft;
    private readonly AssignmentWatch _watch = new();
    private ReadRequestItem? _request;
    private AssignmentReadReport? _localRead;
    private string? _powerNote;
    private List<RegistrationItem> _registrations = [];
    private List<OrganizerEventItem> _eventRows = [];
    private List<OrganizerDistanceItem> _distanceRows = [];
    private Guid _organizerId;
    private CancellationTokenSource? _downloadCts;
    private OfflineTimingScope? _timingScope;
    private int _timingSync;
    private readonly OrganizerAssignmentSession _assignment = new();
    private List<RfidReaderItem> _readerRows = [];
    private List<RfidCheckpointItem> _checkpointRows = [];
    private int _busy;
    private int _linkGeneration;
    private int _suppress;
    private bool _pollBusy;
    private bool _timelineBusy;
    private bool _gatewayRunning;
    private bool _allowClose;
    private bool _closing;
    private string? _runningPath;
    private string? _probedReaderId;
    private bool? _probeOk;
    private string? _liveReaderId;
    private bool _liveConnected;
    private string? _sessionReaderId;
    private Guid? _failRequestId;
    private CancellationTokenSource? _gatewayCts;
    private Task? _gatewayTask;
    private CancellationTokenSource? _discoverCts;
    private int _discoverGeneration;
    private bool _discoveryClosed;

    public OrganizerMainForm()
        : this(
            new OrganizerApiClient(),
            OrganizerUiPreferences.DefaultPath,
            OrganizerUiPreferences.ProfileDirectory,
            OfflineBibPaths.Root(),
            gatewayHandler: null)
    {
    }

    internal OrganizerMainForm(
        OrganizerApiClient api,
        string preferencesPath,
        string profileDirectory,
        string offlineRoot,
        HttpMessageHandler? gatewayHandler)
    {
        _api = api;
        _preferencesPath = preferencesPath;
        _profileDirectory = profileDirectory;
        _gatewayHandler = gatewayHandler;
        _timingCapture = new OfflineTimingRecorder(new OfflineTimingStore(offlineRoot));
        _assignments = new OfflineAssignmentStore(offlineRoot);
        _offlineBibs = new OfflineBibStore(offlineRoot);
        _operatorLock = new OfflineOperatorLock(offlineRoot);
        Text = "RaceDay RFID — Organizer";
        ClientSize = new Size(1100, 760);
        MinimumSize = new Size(980, 680);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10f);

        _readers.Columns.Add("ReaderId", 220);
        _readers.Columns.Add("Checkpoint", 240);
        _readers.Columns.Add("Trạng thái", 120);
        _readers.Columns.Add("Kết nối", 130);
        _readers.Columns.Add("Mode", 140);
        _timeline.Columns.Add("Thời điểm", 180);
        _timeline.Columns.Add("BIB", 80);
        _timeline.Columns.Add("Checkpoint", 220);
        _timeline.Columns.Add("Sequence", 90);
        _timeline.Columns.Add("Loại", 180);
        _timeline.Columns.Add("Quét", 80);

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildPlacePage());
        tabs.TabPages.Add(BuildAssignPage());
        tabs.TabPages.Add(BuildGatewayPage());
        var login = BuildLogin();
        login.Dock = DockStyle.Top;
        Controls.Add(tabs);
        Controls.Add(login);
        Controls.Add(_status);

        _login.Click += async (_, _) => await RunAction(LoginAsync);
        _openStaff.Click += (_, _) => OpenStaffMode();
        _logout.Click += (_, _) => SignOut(clearMessage: true);
        _setOfflinePin.Click += (_, _) => SetOfflinePin();
        _probeApi.Click += async (_, _) => await RunAction(ProbeRaceDayAsync);
        _probeReader.Click += async (_, _) =>
        {
            if (!ReaderDiscoveryGate.CanStart(_gatewayRunning, Volatile.Read(ref _busy) != 0))
            {
                ShowStatus(_gatewayRunning
                    ? "Dừng Gateway trước khi kiểm tra TCP."
                    : "Đang có một lần dò khác. Hãy đợi xong.", false);
                return;
            }

            await RunAction(ProbeReaderAsync);
        };
        _saveHost.Click += async (_, _) => await RunAction(SaveHostAsync);
        _pair.Click += async (_, _) => await RunAction(PairAsync);
        _reissue.Click += async (_, _) => await RunAction(ReissueAsync);
        _revoke.Click += async (_, _) => await RunAction(RevokeAsync);
        _browse.Click += (_, _) => BrowseProfile();
        _createProfile.Click += (_, _) => CreateProfile();
        _editProfile.Click += (_, _) => EditProfile();
        _findReader.Click += async (_, _) =>
        {
            if (!ReaderDiscoveryGate.OffersSearch(_modeAp.Checked))
            {
                ShowStatus("Chế độ STA giữ cách nhập IP và cổng thủ công.", false);
                return;
            }

            if (!ReaderDiscoveryGate.CanStart(_gatewayRunning, Volatile.Read(ref _busy) != 0))
            {
                ShowStatus(_gatewayRunning
                    ? "Dừng Gateway trước khi tìm đầu đọc."
                    : "Đang có một lần dò khác. Hãy đợi xong.", false);
                return;
            }

            await RunAction(FindReaderAsync);
        };
        _refreshAdapters.Click += (_, _) => ReloadAdapters();
        _modeAp.CheckedChanged += (_, _) => OnNetworkModeChanged();
        _modeSta.CheckedChanged += (_, _) => OnNetworkModeChanged();
        _adapters.SelectedIndexChanged += (_, _) => OnAdapterChanged();
        _read.Click += async (_, _) => await RunAction(ReadTagAsync);
        _pickOfflineBib.Click += (_, _) => PickOfflineAssignment();
        _confirm.Click += async (_, _) => await RunAction(ConfirmAsync);
        _cancelRead.Click += async (_, _) => await RunAction(CancelReadAsync);
        _retry.Click += async (_, _) => await RunAction(RetryReadAsync);
        _syncAssignments.Click += async (_, _) => await RunAction(SyncSavedAssignmentsAsync);
        _startGateway.Click += async (_, _) => await StartGatewayAsync();
        _stopGateway.Click += async (_, _) => await StopGatewayAsync();
        _startScan.Click += async (_, _) => await RunAction(StartScanAsync);
        _reloadTimeline.Click += async (_, _) => await RunAction(() => LoadTimelineAsync(showEmpty: true));
        _exportScans.Click += async (_, _) => await RunAction(ExportScansAsync);
        _downloadBibs.Click += async (_, _) => await RunAction(DownloadBibsAsync);
        _cancelDownload.Click += (_, _) => _downloadCts?.Cancel();
        _openSavedBibs.Click += (_, _) => ShowSavedBibs();
        _events.SelectedIndexChanged += (_, _) => OnEventChanged();
        _distances.SelectedIndexChanged += (_, _) => OnDistanceChanged();
        _checkpoints.SelectedIndexChanged += (_, _) => OnCheckpointChanged();
        _profiles.SelectedIndexChanged += (_, _) => OnProfileChanged();
        AssignmentBibCombo.WireUserChoice(_bibs, () => OnAssignmentSelectionChanged(bibChanged: true));
        _assignReaders.SelectedIndexChanged += (_, _) => OnAssignmentSelectionChanged(bibChanged: false);
        _password.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await RunAction(LoginAsync);
            }
        };
        _pollTimer.Tick += async (_, _) => await RefreshRequestAsync();
        _timelineTimer.Tick += async (_, _) => await LoadTimelineAsync(showEmpty: false);
        _timingTimer.Tick += async (_, _) => await SyncTimingAsync();
        Load += (_, _) =>
        {
            LoadPreferences();
            ReloadAdapters();
            ApplyNetworkMode();
            _timingTimer.Start();
            ShowTimingBoard();
        };
        UpdateButtons();
    }

    private int _surfaceGeneration;
    private bool _staffCovering;

    internal static bool StaffSwitchRequiresSignOut(string? token, Guid unlockedOrganizerId)
        => !string.IsNullOrEmpty(token) || unlockedOrganizerId != Guid.Empty;

    internal void UseSessionForTests(string? token, Guid unlockedOrganizerId)
    {
        _token = token;
        _unlockedOrganizerId = unlockedOrganizerId;
    }

    internal string StatusTextForTests() => _status.Text;

    internal bool StaffCoveringForTests() => _staffCovering;

    internal void OpenStaffMode()
    {
        if (_gatewayRunning || _gatewayTask is { IsCompleted: false })
        {
            ShowStatus("Dừng Gateway Organizer trước khi chuyển sang Race-staff.", false);
            return;
        }

        if (StaffSwitchRequiresSignOut(_token, _unlockedOrganizerId))
        {
            ShowStatus("Đăng xuất khỏi phiên Organizer, kể cả PIN offline, trước khi chuyển sang Race-staff.", false);
            return;
        }

        _surfaceGeneration++;
        _staffCovering = true;
        _pollTimer.Stop();
        _timelineTimer.Stop();
        _timingTimer.Stop();
        Hide();
        try
        {
            using var staff = new StaffMainForm();
            staff.ShowDialog();
        }
        finally
        {
            _staffCovering = false;
            Show();
            if (string.IsNullOrEmpty(_token) && _unlockedOrganizerId == Guid.Empty)
            {
                _timingTimer.Start();
            }
        }
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        _discoveryClosed = true;
        InvalidateDiscovery();
        if (_gatewayTask is { IsCompleted: false } && !_allowClose)
        {
            e.Cancel = true;
            if (_closing)
            {
                return;
            }

            _closing = true;
            await CancelOpenReadAsync();
            _watch.End();
            await StopGatewayAsync();
            _allowClose = true;
            _closing = false;
            Close();
            return;
        }

        _pollTimer.Stop();
        _timelineTimer.Stop();
        _gatewayCts?.Dispose();
        _api.Dispose();
        base.OnFormClosing(e);
    }
}
