using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Staff;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.WinForms;

public sealed class StaffMainForm : Form
{
    private readonly OrganizerApiClient _loginApi;
    private readonly StaffApiClient _api;
    private readonly StaffTimingQueue _queue;
    private readonly StaffWorkstationController _work;
    private readonly StaffTimelineCursor _timelineCursor = new();
    private readonly System.Windows.Forms.Timer _captureTimer = new() { Interval = 200 };
    private readonly System.Windows.Forms.Timer _serviceTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _timelineTimer = new() { Interval = 3000 };
    private readonly System.Windows.Forms.Timer _localTimer = new() { Interval = 1000 };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly List<StaffAssignmentItem> _assignments = [];
    private readonly List<StaffReaderItem> _readers = [];
    private readonly List<NetworkAdapterSnapshot> _adapters = [];
    private readonly List<Button> _configButtons = [];
    private string? _profilePath;
    private int _selection;
    private int _eventIndex = -1;
    private int _readerIndex = -1;
    private bool _reverting;
    private bool _captureBusy;
    private bool _serviceBusy;
    private bool _timelineBusy;
    private bool _localBusy;
    private bool _allowClose;
    internal bool CloseFinished;
    internal Func<string, bool>? ConfirmClose;
    internal const MessageBoxDefaultButton CloseDefaultButton = MessageBoxDefaultButton.Button2;

    internal static bool CloseMeansYes(DialogResult result) => result == DialogResult.Yes;

    private readonly TextBox _username = new() { Width = 180 };
    private readonly TextBox _password = new() { Width = 180, UseSystemPasswordChar = true };
    private readonly ComboBox _events = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly Label _station = new() { AutoSize = true, Text = "Trạm: —" };
    private readonly ComboBox _readerList = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly TextBox _host = new() { Width = 180 };
    private readonly TextBox _port = new() { Width = 80, Text = "" };
    private readonly ComboBox _adapterList = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly ListView _timeline = new() { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
    private readonly Label _state = new() { AutoSize = true, Text = "Chưa đăng nhập. Chọn chế độ không cấp quyền." };

    public StaffMainForm()
        : this(
            new OrganizerApiClient(),
            new StaffApiClient(OrganizerBackend.BaseUrl),
            new StaffTimingQueue(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RaceDay",
                "RfidGateway")),
            TimeProvider.System,
            ReadTagsAsync)
    {
    }

    internal StaffMainForm(
        OrganizerApiClient loginApi,
        StaffApiClient api,
        StaffTimingQueue queue,
        TimeProvider clock,
        Func<string, int, CancellationToken, Task<IReadOnlyList<StaffObservedTag>>> inventory)
    {
        _loginApi = loginApi;
        _api = api;
        _queue = queue;
        _work = new StaffWorkstationController(api, queue, clock, inventory);
        Text = "RaceDay RFID — Race-staff";
        ClientSize = new Size(980, 720);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10f);

        _timeline.Columns.Add("Thời điểm", 180);
        _timeline.Columns.Add("BIB", 80);
        _timeline.Columns.Add("Nguồn", 140);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        layout.Controls.Add(BuildActions(), 0, 0);
        layout.Controls.Add(_timeline, 0, 1);
        layout.Controls.Add(_log, 0, 2);
        Controls.Add(layout);

        _captureTimer.Tick += async (_, _) => await RunTimerAsync(() => _work.CaptureOnceAsync(_lifetime.Token), () => _captureBusy, value => _captureBusy = value);
        _serviceTimer.Tick += async (_, _) => await RunTimerAsync(() => _work.MaintainOnceAsync(_lifetime.Token), () => _serviceBusy, value => _serviceBusy = value);
        _timelineTimer.Tick += async (_, _) => await RunTimerAsync(ShowTimelineAsync, () => _timelineBusy, value => _timelineBusy = value);
        _localTimer.Tick += (_, _) => PersistLocalTick();
        _localTimer.Start();
        FormClosing += async (_, e) =>
        {
            if (_allowClose)
            {
                return;
            }

            e.Cancel = true;
            if (!await ShutdownAsync())
            {
                return;
            }

            _allowClose = true;
            CloseFinished = true;
            Close();
        };
        Load += (_, _) => ReloadAdapters();
    }

    private Control BuildActions()
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(8) };
        panel.Controls.Add(new Label { Text = "Tài khoản", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });
        panel.Controls.Add(_username);
        panel.Controls.Add(_password);
        panel.Controls.Add(MakeButton("Đăng nhập", async () => await LoginAsync()));
        panel.Controls.Add(MakeButton("Đăng xuất", async () => await LogoutAsync()));
        panel.Controls.Add(MakeButton("Quay lại Organizer", () => Close()));
        panel.Controls.Add(_events);
        panel.Controls.Add(_station);
        panel.Controls.Add(_readerList);
        panel.Controls.Add(ConfigButton("Tải cấu hình", async () => await DownloadAsync()));
        panel.Controls.Add(new Label { Text = "IP", AutoSize = true, Padding = new Padding(8, 8, 0, 0) });
        panel.Controls.Add(_host);
        panel.Controls.Add(new Label { Text = "Cổng", AutoSize = true, Padding = new Padding(8, 8, 0, 0) });
        panel.Controls.Add(_port);
        panel.Controls.Add(_adapterList);
        panel.Controls.Add(ConfigButton("Tìm đầu đọc", async () => await FindReaderAsync()));
        panel.Controls.Add(ConfigButton("Kiểm tra TCP", async () => await ProbeAsync()));
        panel.Controls.Add(ConfigButton("Lưu IP/cổng", () => SaveEndpoint()));
        panel.Controls.Add(ConfigButton("Chạy Gateway", async () => await OpenGatewayAsync()));
        panel.Controls.Add(MakeButton("Bật quét checkpoint", async () => await ArmAsync()));
        panel.Controls.Add(MakeButton("Dừng quét", async () => await StopScanAsync()));
        panel.Controls.Add(MakeButton("Dừng Gateway", async () => await CloseGatewayAsync()));
        panel.Controls.Add(_state);
        _events.SelectedIndexChanged += async (_, _) => await OnEventChangedAsync();
        _readerList.SelectedIndexChanged += (_, _) => OnReaderChanged();
        return panel;
    }

    private async Task LoginAsync()
    {
        var password = _password.Text;
        _password.Clear();
        StopLoops();
        var attempt = _work.BeginLogin();
        await _work.DisconnectAsync(StaffWorkstationController.CloseTimeout);
        if (!_work.IsLogin(attempt))
        {
            return;
        }

        ClearSurface();
        var session = await _loginApi.LoginAsync(OrganizerBackend.BaseUrl, _username.Text, password, _lifetime.Token);
        password = "";
        if (!_work.IsLogin(attempt))
        {
            return;
        }

        if (!session.Succeeded || session.Value is null || string.IsNullOrWhiteSpace(session.Value.AccessToken))
        {
            Note(session.Failure.Message);
            return;
        }

        if (!_work.TryApplyLogin(
                attempt,
                session.Value.AccessToken,
                session.Value.UserId,
                StaffJwt.ReadExpiryUtc(session.Value.AccessToken) ?? DateTime.UtcNow))
        {
            return;
        }

        var assignments = await _api.ListAssignmentsAsync(session.Value.AccessToken, _lifetime.Token);
        if (!_work.IsLogin(attempt))
        {
            return;
        }

        if (!assignments.Succeeded || assignments.Value is null)
        {
            _work.ObserveRemote(assignments.Kind, assignments.Message, assignments.Kind == StaffCallKind.Forbidden);
            Note(assignments.Message);
            return;
        }

        await _work.ReconcileAsync(assignments.Value, _lifetime.Token);
        if (!_work.IsLogin(attempt))
        {
            return;
        }

        _assignments.AddRange(assignments.Value);
        foreach (var assignment in _assignments)
        {
            _events.Items.Add($"{assignment.EventName} · {assignment.CheckpointName}");
        }

        if (_events.Items.Count > 0)
        {
            _events.SelectedIndex = 0;
        }

        Note(_assignments.Count == 0
            ? "Đăng nhập xong. Không có phân công checkpoint."
            : "Đã đăng nhập. Hãy chọn giải và tải cấu hình.");
    }

    private async Task OnEventChangedAsync()
    {
        if (_reverting)
        {
            return;
        }

        if (_work.ConfigurationLocked)
        {
            Note("Dừng Gateway trước khi đổi giải.");
            Revert(_events, _eventIndex);
            return;
        }

        if (_events.SelectedIndex != _eventIndex)
        {
            if (_eventIndex >= 0)
            {
                InvalidateDownloaded();
            }

            _eventIndex = _events.SelectedIndex;
        }

        await LoadReadersAsync();
    }

    private void OnReaderChanged()
    {
        if (_reverting)
        {
            return;
        }

        if (_work.ConfigurationLocked)
        {
            Note("Dừng Gateway trước khi đổi đầu đọc.");
            Revert(_readerList, _readerIndex);
            return;
        }

        if (_readerIndex >= 0 && _readerList.SelectedIndex != _readerIndex)
        {
            InvalidateDownloaded();
        }

        _readerIndex = _readerList.SelectedIndex;
    }

    private async Task LoadReadersAsync()
    {
        if (_work.ConfigurationLocked)
        {
            Note("Dừng Gateway trước khi đổi giải.");
            return;
        }

        var assignment = SelectedAssignment();
        if (assignment is null)
        {
            _station.Text = "Trạm: —";
            return;
        }

        var selection = _selection;
        var userId = _work.State.UserId;
        var eventId = assignment.EventId;
        _station.Text = $"Trạm: {assignment.CheckpointName} ({assignment.StationId})";
        var readers = await _api.ListReadersAsync(_work.State.AccessToken, eventId, _lifetime.Token);
        if (selection != _selection || userId != _work.State.UserId || SelectedAssignment()?.EventId != eventId || _work.ConfigurationLocked)
        {
            return;
        }

        _readers.Clear();
        _reverting = true;
        _readerList.Items.Clear();
        _reverting = false;
        _readerIndex = -1;
        if (!readers.Succeeded || readers.Value is null)
        {
            Note(readers.Message);
            return;
        }

        _readers.AddRange(readers.Value);
        foreach (var reader in _readers)
        {
            _readerList.Items.Add(reader.ReaderId ?? "");
        }

        if (_readerList.Items.Count > 0)
        {
            _readerIndex = 0;
            _readerList.SelectedIndex = 0;
        }
    }

    private async Task DownloadAsync()
    {
        if (Locked("Không tải cấu hình khi phiên đang mở."))
        {
            return;
        }

        var assignment = SelectedAssignment();
        var reader = SelectedReader();
        if (assignment is null || reader?.ReaderId is null)
        {
            Note("Chọn phân công và đầu đọc trước khi tải cấu hình.");
            return;
        }

        var selection = _selection;
        var userId = _work.State.UserId;
        var eventId = assignment.EventId;
        var readerId = reader.ReaderId;
        var downloaded = await _work.DownloadAsync(eventId, readerId, _lifetime.Token);
        if (selection != _selection || userId != _work.State.UserId || _work.ConfigurationLocked)
        {
            return;
        }

        if (SelectedAssignment()?.EventId != eventId || !string.Equals(SelectedReader()?.ReaderId, readerId, StringComparison.OrdinalIgnoreCase))
        {
            Note("Lựa chọn đã đổi. Bỏ phản hồi tải cũ.");
            return;
        }

        if (!downloaded.Succeeded || downloaded.Value is null)
        {
            Note(downloaded.Message);
            return;
        }

        if (downloaded.Value.EventId != assignment.EventId
            || downloaded.Value.DistanceId != assignment.DistanceId
            || downloaded.Value.CheckpointId != assignment.CheckpointId
            || !string.Equals(downloaded.Value.ReaderId, readerId, StringComparison.OrdinalIgnoreCase))
        {
            Note("Máy chủ trả trạm khác lựa chọn hiện tại. Hãy tải lại.");
            return;
        }

        var profile = new StaffProfile(
            downloaded.Value.EventId,
            downloaded.Value.DistanceId,
            downloaded.Value.CheckpointId,
            downloaded.Value.EventName ?? "",
            downloaded.Value.CheckpointName ?? "",
            downloaded.Value.StationId ?? "",
            downloaded.Value.ReaderId ?? reader.ReaderId,
            "",
            0,
            GatewayConfigLoader.DefaultPollIntervalMs,
            GatewayConfigLoader.DefaultRepeatSuppressSeconds);
        var directory = OrganizerUiPreferences.ProfileDirectory;
        Directory.CreateDirectory(directory);
        _profilePath = Path.Combine(directory, "staff-" + profile.ReaderId + ".json");
        if (File.Exists(_profilePath))
        {
            if (!StaffProfileDocument.TryLoadFile(_profilePath, out var existing, out var loadError))
            {
                Note(string.IsNullOrWhiteSpace(loadError) ? "Không ghi đè file cấu hình khác." : loadError);
                return;
            }

            profile = existing with
            {
                EventId = profile.EventId,
                DistanceId = profile.DistanceId,
                CheckpointId = profile.CheckpointId,
                EventName = profile.EventName,
                CheckpointName = profile.CheckpointName,
                StationId = profile.StationId,
                ReaderId = profile.ReaderId
            };
            var failure = GatewayConfigStore.TrySave(_profilePath, StaffProfileDocument.Create(profile));
            if (failure is not null)
            {
                Note("Không lưu được hồ sơ Staff.");
                return;
            }
        }
        else
        {
            var saved = StaffProfileDocument.SaveNew(_profilePath, profile);
            if (!saved.Saved)
            {
                Note(saved.Message);
                return;
            }
        }

        if (selection != _selection)
        {
            return;
        }

        _work.State.Profile = profile;
        _host.Text = profile.Host;
        _port.Text = profile.Port == 0 ? "" : profile.Port.ToString();
        Note("Đã tải cấu hình. IP và cổng nhập sau, trên máy này. Đối chiếu nhãn đầu đọc tại hiện trường.");
        ApplyLock();
    }

    private void SaveEndpoint()
    {
        if (Locked("Không lưu IP khi phiên đang mở."))
        {
            return;
        }

        if (SelectedAssignment() is null || _profilePath is null || _work.State.Profile is null)
        {
            Note("Hãy xác nhận phân công và tải cấu hình trước.");
            return;
        }

        var port = 0;
        if (!string.IsNullOrWhiteSpace(_port.Text) && !GatewayConfigRules.TryParsePort(_port.Text, out port))
        {
            Note("Cổng không hợp lệ.");
            return;
        }

        var saved = StaffProfileDocument.SaveLocalEndpoint(
            _profilePath,
            _host.Text,
            port,
            _work.State.Profile.PollIntervalMs,
            _work.State.Profile.RepeatSuppressSeconds);
        if (!saved.Saved)
        {
            Note(saved.Message);
            return;
        }

        if (!StaffProfileDocument.TryLoadFile(_profilePath, out var profile, out var error))
        {
            Note(error);
            return;
        }

        _work.State.Profile = profile;
        Note(profile.EndpointReady ? "Đã lưu IP và cổng. Có thể chạy Gateway." : saved.Message);
    }

    private async Task ProbeAsync()
    {
        if (Locked("Không dò TCP khi phiên đang mở."))
        {
            return;
        }

        if (!GatewayConfigRules.IsValidHost(_host.Text) || !GatewayConfigRules.TryParsePort(_port.Text, out var port))
        {
            Note("Nhập IP và cổng trước khi kiểm tra TCP.");
            return;
        }

        var result = await ReaderConnectionProbe.ProbeAsync(_host.Text.Trim(), port, _lifetime.Token);
        Note(result.Message);
    }

    private async Task FindReaderAsync()
    {
        if (Locked("Không tìm đầu đọc khi phiên đang mở."))
        {
            return;
        }

        if (_adapterList.SelectedIndex < 0 || _adapterList.SelectedIndex >= _adapters.Count)
        {
            Note("Chọn adapter trước khi tìm đầu đọc.");
            return;
        }

        var port = GatewayConfigRules.TryParsePort(_port.Text, out var parsed) ? parsed : GatewayConfigRules.DefaultPort;
        var attempt = await ReaderApDiscovery.ProbeSelectedAsync(
            _adapters[_adapterList.SelectedIndex],
            port,
            ReaderApProbe.DefaultTimeout,
            _lifetime.Token);
        if (!attempt.Probed || !attempt.Result.TcpOpen || attempt.Candidate.Gateway is null)
        {
            Note(attempt.Candidate.Message);
            return;
        }

        _host.Text = attempt.Candidate.Gateway.ToString();
        _port.Text = port.ToString();
        Note("Đã thấy địa chỉ gateway của adapter. Hãy lưu IP/cổng. Chưa gửi inventory.");
    }

    private async Task OpenGatewayAsync()
    {
        if (Locked("Phiên đang mở. Không chạy Gateway lần nữa."))
        {
            return;
        }

        var assignment = SelectedAssignment();
        if (assignment is null)
        {
            Note("Hãy chọn phân công đã xác nhận trước khi chạy Gateway.");
            return;
        }

        if (!StaffProfileDocument.TryLoadFile(_profilePath ?? "", out var profile, out var error))
        {
            Note(string.IsNullOrWhiteSpace(error) ? "Hãy tải cấu hình trước." : error);
            return;
        }

        if (profile.EventId != assignment.EventId
            || profile.DistanceId != assignment.DistanceId
            || profile.CheckpointId != assignment.CheckpointId
            || !string.Equals(profile.ReaderId, SelectedReader()?.ReaderId, StringComparison.OrdinalIgnoreCase))
        {
            Note("Cấu hình không còn khớp lựa chọn. Hãy tải lại.");
            return;
        }

        _work.State.Profile = profile;
        var opened = await _work.OpenAsync(assignment, _lifetime.Token);
        Note(opened.Succeeded ? "Phiên idle đã mở. Bấm Bật quét checkpoint để đọc thẻ." : opened.Message);
        if (opened.Succeeded)
        {
            _timelineCursor.Reset(_work.State.SessionId, _work.State.BoundScope?.CheckpointId ?? Guid.Empty);
            StartLoops();
        }

        ApplyLock();
    }

    private async Task ArmAsync()
    {
        var armed = await _work.ArmAsync(_lifetime.Token);
        Note(armed.Succeeded ? "Đang quét checkpoint." : armed.Message);
        ApplyLock();
    }

    private async Task StopScanAsync()
    {
        var stopped = await _work.StopScanAsync(_lifetime.Token);
        Note(stopped.Message);
        ApplyLock();
    }

    private async Task CloseGatewayAsync()
    {
        StopLoops();
        var closed = await _work.CloseAsync(StaffWorkstationController.CloseTimeout);
        _work.PersistLocalFiles();
        Note(closed.Message);
        ApplyLock();
    }

    private async Task LogoutAsync()
    {
        StopLoops();
        _work.BeginLogin();
        await _work.DisconnectAsync(StaffWorkstationController.CloseTimeout);
        ClearSurface();
        _work.PersistLocalFiles();
        Note("Đã đăng xuất.");
        ApplyLock();
    }

    private async Task RunTimerAsync(Func<Task> action, Func<bool> busy, Action<bool> setBusy)
    {
        if (busy())
        {
            return;
        }

        setBusy(true);
        try
        {
            await action();
            ShowState();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException or System.Text.Json.JsonException)
        {
            _state.Text = "Thao tác nền bị gián đoạn.";
        }
        finally
        {
            setBusy(false);
        }
    }

    private async Task ShowTimelineAsync()
    {
        if (!_work.State.SessionOpen || _work.State.BoundScope is not StaffQueueScope scope)
        {
            return;
        }

        var generation = _work.State.Generation;
        var userId = _work.State.UserId;
        var sessionId = _work.State.SessionId;
        var checkpointId = scope.CheckpointId;
        var secret = _work.State.SessionSecret;
        var token = _work.State.AccessToken;
        _timelineCursor.ResetIfMoved(sessionId, checkpointId);
        while (generation == _work.State.Generation && userId == _work.State.UserId && sessionId == _work.State.SessionId)
        {
            var rows = await _api.TimelineAsync(token, sessionId, secret, _timelineCursor.AfterSequence, _lifetime.Token);
            if (generation != _work.State.Generation || userId != _work.State.UserId || sessionId != _work.State.SessionId)
            {
                return;
            }

            if (!rows.Succeeded || rows.Value is null)
            {
                _work.ObserveRemote(rows.Kind, rows.Message, rows.Kind == StaffCallKind.Forbidden);
                Note(rows.Message);
                return;
            }

            var added = _timelineCursor.Accept(rows.Value);
            StaffTimelinePresenter.Fill(_timeline, _timelineCursor.Rows);
            if (added == 0 || rows.Value.Count < 50)
            {
                return;
            }
        }
    }

    private void ReloadAdapters()
    {
        _adapters.Clear();
        _adapters.AddRange(NetworkAdapterCatalog.ListActive());
        _adapterList.Items.Clear();
        foreach (var adapter in _adapters)
        {
            _adapterList.Items.Add(adapter.Name);
        }
    }

    private StaffAssignmentItem? SelectedAssignment()
        => _events.SelectedIndex is >= 0 and var index && index < _assignments.Count ? _assignments[index] : null;

    private StaffReaderItem? SelectedReader()
        => _readerList.SelectedIndex is >= 0 and var index && index < _readers.Count ? _readers[index] : null;

    private async Task<bool> ShutdownAsync()
    {
        if (_work.CloseWarning() is string warning)
        {
            var proceed = ConfirmClose?.Invoke(warning)
                ?? CloseMeansYes(MessageBox.Show(
                    this,
                    warning,
                    Text,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    CloseDefaultButton));
            if (!proceed)
            {
                return false;
            }
        }

        StopLoops();
        _localTimer.Stop();
        await _work.DisconnectAsync(StaffWorkstationController.CloseTimeout);
        ClearSurface();
        _lifetime.Cancel();
        return true;
    }

    private void StartLoops()
    {
        _captureTimer.Start();
        _serviceTimer.Start();
        _timelineTimer.Start();
    }

    private void StopLoops()
    {
        _captureTimer.Stop();
        _serviceTimer.Stop();
        _timelineTimer.Stop();
    }

    private void PersistLocalTick()
    {
        if (_localBusy)
        {
            return;
        }

        _localBusy = true;
        try
        {
            _work.PersistLocalFiles();
            ShowState();
        }
        finally
        {
            _localBusy = false;
        }
    }

    private void ClearSurface()
    {
        _selection++;
        _work.ClearSeen();
        _timelineCursor.Reset(Guid.Empty, Guid.Empty);
        _reverting = true;
        _timeline.Items.Clear();
        _events.Items.Clear();
        _readerList.Items.Clear();
        _reverting = false;
        _assignments.Clear();
        _readers.Clear();
        _eventIndex = -1;
        _readerIndex = -1;
        _station.Text = "Trạm: —";
        _host.Clear();
        _port.Clear();
        _profilePath = null;
        _password.Clear();
        _log.Clear();
        ApplyLock();
    }

    private void Note(string message)
    {
        ShowState();
        if (!string.IsNullOrWhiteSpace(message) && _state.Text != message)
        {
            _state.Text = string.IsNullOrEmpty(_work.State.StorageWarning) ? message : _work.State.StorageWarning;
        }

        _log.AppendText(message + Environment.NewLine);
    }

    private void ShowState()
    {
        _state.Text = string.IsNullOrEmpty(_work.State.StorageWarning) ? _work.State.Message : _work.State.StorageWarning;
    }

    private bool Locked(string message)
    {
        if (!_work.ConfigurationLocked)
        {
            return false;
        }

        Note(message);
        ApplyLock();
        return true;
    }

    private void ApplyLock()
    {
        var locked = _work.ConfigurationLocked;
        foreach (var button in _configButtons)
        {
            button.Enabled = !locked;
        }

        _events.Enabled = !locked;
        _readerList.Enabled = !locked;
        _host.ReadOnly = locked;
        _port.ReadOnly = locked;
        _adapterList.Enabled = !locked;
    }

    private void InvalidateDownloaded()
    {
        _selection++;
        _work.ClearSeen();
        _work.DropProfile();
        _profilePath = null;
        _host.Clear();
        _port.Clear();
    }

    private void Revert(ComboBox box, int index)
    {
        _reverting = true;
        if (index >= 0 && index < box.Items.Count)
        {
            box.SelectedIndex = index;
        }

        _reverting = false;
    }

    internal Task LoginForTests() => LoginAsync();

    internal Task LogoutForTests() => LogoutAsync();

    internal Task CloseGatewayForTests() => CloseGatewayAsync();

    internal void PersistLocalForTests() => _work.PersistLocalFiles();

    internal void StartLoopsForTests() => StartLoops();

    internal bool CaptureTimerEnabled() => _captureTimer.Enabled;

    internal bool ServiceTimerEnabled() => _serviceTimer.Enabled;

    internal bool TimelineTimerEnabled() => _timelineTimer.Enabled;

    internal string LogText() => _log.Text;

    internal string ListedEvents() => string.Join("|", _events.Items.Cast<object>());

    internal string StorageWarning() => _work.State.StorageWarning;

    internal Task<bool> ShutdownForTests() => ShutdownAsync();

    internal void SetCredentialsForTests(string username, string password)
    {
        _username.Text = username;
        _password.Text = password;
    }

    internal string AccessToken() => _work.State.AccessToken;

    internal Guid LoggedInUser() => _work.State.UserId;

    internal string StateText() => _state.Text;

    internal int TimelineCount() => _timeline.Items.Count;

    internal string TimelineSource(int index) => _timeline.Items[index].SubItems[2].Text;

    private Button ConfigButton(string text, Action action)
    {
        var button = MakeButton(text, action);
        _configButtons.Add(button);
        return button;
    }

    private Button ConfigButton(string text, Func<Task> action)
    {
        var button = MakeButton(text, action);
        _configButtons.Add(button);
        return button;
    }

    private static Button MakeButton(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => action();
        return button;
    }

    private static Button MakeButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += async (_, _) =>
        {
            try
            {
                await action();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
            }
        };
        return button;
    }

    private static async Task<IReadOnlyList<StaffObservedTag>> ReadTagsAsync(string host, int port, CancellationToken cancellationToken)
    {
        using var reader = await Ypd202Reader.ConnectAsync(host, port, cancellationToken);
        var result = await reader.InventoryOnceAsync(cancellationToken);
        return result.Observations
            .Select(item => new StaffObservedTag(item.Epc, item.ObservedAt.UtcDateTime))
            .ToArray();
    }
}
