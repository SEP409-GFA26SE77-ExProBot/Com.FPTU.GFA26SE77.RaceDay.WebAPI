using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.WinForms;

public sealed partial class OrganizerMainForm
{
    private async Task RunAction(Func<Task> action)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            return;
        }

        UpdateButtons();
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            ShowStatus(GatewayLog.Redact(ex.Message, _token, ServiceKey()), false);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
            UpdateButtons();
        }
    }

    private void LoadPreferences()
    {
        var prefs = OrganizerUiPreferences.Load(OrganizerUiPreferences.DefaultPath);
        if (GatewayConfigRules.IsValidBaseUrl(prefs.BaseUrl))
        {
            _baseUrl.Text = prefs.BaseUrl;
        }

        _username.Text = prefs.Username;
        BindProfiles(prefs.ConfigPath);
    }

    private void SavePreferences()
    {
        try
        {
            var prefs = new OrganizerUiPreferences
            {
                BaseUrl = BaseUrl(),
                Username = _username.Text.Trim(),
                ConfigPath = SelectedPath() ?? ""
            };
            prefs.Save(OrganizerUiPreferences.DefaultPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowStatus("Không lưu được tùy chọn giao diện.", false);
        }
    }

    private async Task ProbeRaceDayAsync()
    {
        var result = await _api.ProbeRaceDayAsync(BaseUrl(), CancellationToken.None);
        if (result.Succeeded)
        {
            _raceDay.Text = "RaceDay: Đã kết nối";
            ShowStatus(result.Value ?? "Đã kết nối RaceDay.", true);
            return;
        }

        _raceDay.Text = result.Failure.Kind == OrganizerFailureKind.Offline
            ? "RaceDay: Mất kết nối"
            : "RaceDay: Không kết nối";
        ShowFailure(result.Failure);
    }

    private async Task LoginAsync()
    {
        var result = await _api.LoginAsync(BaseUrl(), _username.Text, _password.Text, CancellationToken.None);
        if (!result.Succeeded || result.Value?.AccessToken is not string token || token.Length == 0)
        {
            _raceDay.Text = result.Failure.Kind == OrganizerFailureKind.Offline
                ? "RaceDay: Mất kết nối"
                : "RaceDay: Không đăng nhập được";
            ShowFailure(result.Failure);
            return;
        }

        _token = token;
        _password.Clear();
        _session.Text = result.Value.ToString();
        _raceDay.Text = "RaceDay: Đã kết nối";
        SavePreferences();
        ShowStatus(result.Value.MustChangePassword
            ? "Đã đăng nhập. Tài khoản đang được yêu cầu đổi mật khẩu trên web."
            : "Đã đăng nhập.", true);
        await LoadEventChildrenAsync(_selection.Current, reloadEvents: true);
    }

    private void SignOut(bool clearMessage)
    {
        _token = null;
        _session.Text = "Chưa đăng nhập";
        _selection.Invalidate();
        AbandonRead(cancelOnServer: false);
        ClearPlaceData();
        if (clearMessage)
        {
            ShowStatus("Đã đăng xuất.", true);
        }

        UpdateButtons();
    }

    private void OnEventChanged()
    {
        if (_suppress > 0)
        {
            return;
        }

        var generation = _selection.Invalidate();
        AbandonRead(cancelOnServer: true);
        _timelineTimer.Stop();
        ClearTimeline();
        BindChoices(_distances, []);
        BindChoices(_checkpoints, []);
        BindChoices(_bibs, []);
        BindChoices(_assignReaders, []);
        _checkpointRows = [];
        _registrations = [];
        _readerRows = [];
        BindReaders();
        _ = LoadEventChildrenAsync(generation, reloadEvents: false);
    }

    private void OnDistanceChanged()
    {
        if (_suppress > 0)
        {
            return;
        }

        var generation = _selection.Invalidate();
        AbandonRead(cancelOnServer: true);
        BindChoices(_checkpoints, []);
        _checkpointRows = [];
        BindBibs();
        _ = LoadCheckpointsAsync(generation);
    }

    private void OnCheckpointChanged()
    {
        if (_suppress > 0)
        {
            return;
        }

        _selection.Invalidate();
        AbandonRead(cancelOnServer: true);
        BindAssignReaders();
    }

    private void OnProfileChanged()
    {
        if (_suppress > 0)
        {
            return;
        }

        InvalidateDiscovery();
        if (_gatewayRunning)
        {
            ShowStatus("Gateway đang chạy. Dừng Gateway trước khi đổi file cấu hình.", false);
            SelectProfile(_runningPath);
            return;
        }

        _probeOk = null;
        _probedReaderId = null;
        _readerLink.Text = "Đầu đọc: Chưa kiểm tra";
        LoadDraftIntoFields();
        SavePreferences();
        BindReaders();
    }

    private async Task LoadEventChildrenAsync(int generation, bool reloadEvents)
    {
        if (string.IsNullOrEmpty(_token))
        {
            return;
        }

        var eventsTask = reloadEvents
            ? _api.ListEventsAsync(BaseUrl(), _token, CancellationToken.None)
            : Task.FromResult(ApiCall<List<OrganizerEventItem>>.Ok(null));
        var eventId = SelectedId(_events);
        var distancesTask = eventId == Guid.Empty
            ? Task.FromResult(ApiCall<OrganizerDistancePage>.Ok(null))
            : _api.ListDistancesAsync(BaseUrl(), _token, eventId, CancellationToken.None);
        var readersTask = eventId == Guid.Empty
            ? Task.FromResult(ApiCall<List<RfidReaderItem>>.Ok([]))
            : _api.ListReadersAsync(BaseUrl(), _token, eventId, CancellationToken.None);
        var registrationsTask = eventId == Guid.Empty
            ? Task.FromResult(ApiCall<List<RegistrationItem>>.Ok([]))
            : _api.ListRegistrationsAsync(BaseUrl(), _token, eventId, CancellationToken.None);
        await Task.WhenAll(eventsTask, distancesTask, readersTask, registrationsTask);
        if (!_selection.IsCurrent(generation))
        {
            return;
        }

        if (Failed(eventsTask.Result) || Failed(distancesTask.Result) || Failed(readersTask.Result) || Failed(registrationsTask.Result))
        {
            return;
        }

        if (reloadEvents)
        {
            var previous = eventId;
            BindChoices(_events, (eventsTask.Result.Value ?? [])
                .Select(item => new Choice(item.Id, "", EventLabel(item)))
                .ToList(), previous);

            if (SelectedId(_events) == Guid.Empty)
            {
                _registrations = [];
                _readerRows = [];
                BindReaders();
                BindBibs();
                return;
            }

            if (SelectedId(_events) != eventId)
            {
                await LoadEventChildrenAsync(generation, reloadEvents: false);
                return;
            }
        }

        BindChoices(_distances, (distancesTask.Result.Value?.Distances ?? [])
            .Select(item => new Choice(item.Id, "", DistanceLabel(item)))
            .ToList());
        _readerRows = readersTask.Result.Value ?? [];
        _registrations = registrationsTask.Result.Value ?? [];
        BindReaders();
        BindBibs();
        _raceDay.Text = "RaceDay: Đã kết nối";
    }

    private async Task LoadCheckpointsAsync(int generation)
    {
        var eventId = SelectedId(_events);
        var distanceId = SelectedId(_distances);
        if (string.IsNullOrEmpty(_token) || eventId == Guid.Empty || distanceId == Guid.Empty)
        {
            return;
        }

        var result = await _api.ListCheckpointsAsync(BaseUrl(), _token, eventId, distanceId, CancellationToken.None);
        if (!_selection.IsCurrent(generation))
        {
            return;
        }

        if (!result.Succeeded)
        {
            ShowFailure(result.Failure);
            if (result.Failure.Kind == OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            return;
        }

        _checkpointRows = result.Value ?? [];
        BindChoices(_checkpoints, _checkpointRows
            .Select(item => new Choice(item.CheckpointId, item.Type ?? "", CheckpointLabels.Format(item.Name, item.Type, item.Km)))
            .ToList());
        if (_checkpointRows.Count == 0)
        {
            ShowStatus("Cự ly này chưa có checkpoint trong event_checkpoints. Hãy lưu bản đồ course rồi tải lại.", false);
        }

        BindReaders();
        BindAssignReaders();
    }

    private async Task ProbeReaderAsync()
    {
        if (_gatewayRunning)
        {
            ShowStatus("Dừng Gateway trước khi kiểm tra TCP.", false);
            return;
        }

        if (!TryReadEndpoint(out var host, out var port))
        {
            return;
        }

        _readerLink.Text = "Đầu đọc: đang kiểm tra…";
        var result = await ReaderConnectionProbe.ProbeAsync(host, port, CancellationToken.None);
        var readerId = DraftReaderId();
        _probedReaderId = string.IsNullOrWhiteSpace(readerId) ? null : readerId;
        _probeOk = result.Connected;
        _readerLink.Text = result.Connected ? "Đầu đọc: Đang kết nối" : "Đầu đọc: Không kết nối";
        ShowStatus(result.Message, result.Connected);
        BindReaders();
    }

    private async Task SaveHostAsync()
    {
        if (!TryReadEndpoint(out var host, out var port))
        {
            return;
        }

        var path = RequireProfilePath();
        if (path is null)
        {
            return;
        }

        JsonObject draft;
        try
        {
            draft = GatewayPairingWorkflow.LoadOrCreate(path);
        }
        catch (InvalidOperationException ex)
        {
            ShowStatus(ex.Message, false);
            return;
        }

        GatewayPairingWorkflow.PrepareDraft(
            draft,
            GatewayConfigEditor.ResolveEndpointSaveBaseUrl(
                GatewayConfigLoader.ReadString(draft, "Api", "BaseUrl"),
                BaseUrl()),
            host,
            port);
        var failure = GatewayConfigStore.TrySave(path, draft);
        if (failure is not null)
        {
            ShowStatus(GatewayConfigStore.DescribeNotWritable(path), false);
            return;
        }

        _draft = draft;
        ApplyKeyLabel();
        SavePreferences();
        ShowStatus($"Đã lưu IP/cổng vào {path}", true);
    }

    private async Task PairAsync() => await RedeemIntoFileAsync(
        reissue: false,
        readerId: null,
        confirmOverwrite: true);

    private async Task ReissueAsync()
    {
        var readerId = SelectedServerReader() ?? DraftReaderId();
        if (string.IsNullOrWhiteSpace(readerId))
        {
            ShowStatus("Chọn đầu đọc trên danh sách để cấp lại.", false);
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Cấp lại mã sẽ vô hiệu khóa hiện tại của đầu đọc {readerId}. Ứng dụng đổi mã mới ngay và chỉ báo thành công sau khi lưu file. Tiếp tục?",
            "Cấp lại mã ghép",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        await RedeemIntoFileAsync(reissue: true, readerId, confirmOverwrite: true);
    }

    private async Task RedeemIntoFileAsync(bool reissue, string? readerId, bool confirmOverwrite)
    {
        if (!GatewayConfigRules.IsPairingBaseUrl(BaseUrl()))
        {
            ShowStatus("Ghép đầu đọc cần https, hoặc http trên localhost.", false);
            return;
        }

        if (string.IsNullOrEmpty(_token))
        {
            ShowStatus("Hãy đăng nhập.", false);
            return;
        }

        if (!TryReadEndpoint(out var host, out var port))
        {
            return;
        }

        var path = RequireProfilePath();
        if (path is null)
        {
            return;
        }

        if (!reissue && (SelectedId(_events) == Guid.Empty || SelectedId(_distances) == Guid.Empty || SelectedId(_checkpoints) == Guid.Empty))
        {
            ShowStatus("Chọn giải, cự ly và checkpoint.", false);
            return;
        }

        if (GatewayConfigStore.ProbeWritable(path) is not null)
        {
            ShowStatus(GatewayConfigStore.DescribeNotWritable(path), false);
            return;
        }

        JsonObject draft;
        try
        {
            draft = GatewayPairingWorkflow.LoadOrCreate(path);
        }
        catch (InvalidOperationException ex)
        {
            ShowStatus(ex.Message, false);
            return;
        }

        var existing = GatewayConfigLoader.ReadString(draft, "Reader", "ReaderId") ?? "";
        if (confirmOverwrite
            && existing.StartsWith("rd-", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(existing, readerId, StringComparison.OrdinalIgnoreCase))
        {
            var replace = MessageBox.Show(
                this,
                $"File đang chọn đang giữ đầu đọc {existing}. Khóa trong file sẽ bị thay. Tiếp tục?",
                "Ghép đầu đọc",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (replace != DialogResult.Yes)
            {
                return;
            }
        }

        GatewayPairingWorkflow.PrepareDraft(draft, BaseUrl(), host, port);
        var issued = reissue
            ? await _api.ReissuePairingCodeAsync(BaseUrl(), _token, readerId!, CancellationToken.None)
            : await _api.IssuePairingCodeAsync(BaseUrl(), _token, SelectedId(_events), SelectedId(_distances), SelectedId(_checkpoints), CancellationToken.None);
        if (!issued.Succeeded || string.IsNullOrWhiteSpace(issued.Value?.PairingCode))
        {
            ShowFailure(issued.Failure);
            if (issued.Failure.Kind == OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            return;
        }

        var code = issued.Value.PairingCode!;
        var knownReader = string.IsNullOrWhiteSpace(issued.Value.ReaderId) ? readerId : issued.Value.ReaderId;
        var completed = await GatewayPairingWorkflow.CompleteAsync(
            draft,
            path,
            code,
            (value, token) => GatewayPairingClient.RedeemAsync(BaseUrl(), value, token),
            GatewayConfigStore.TrySave,
            CancellationToken.None);
        code = "";
        _draft = draft;
        ApplyDraftFields();
        if (!completed.Saved && reissue)
        {
            ShowStatus($"Khóa cũ của {knownReader} đã bị vô hiệu. {completed.Message}", false);
        }
        else
        {
            ShowStatus(completed.Message, completed.Saved);
        }

        if (completed.Saved)
        {
            _probeOk = null;
            _probedReaderId = null;
            _readerLink.Text = "Đầu đọc: Chưa kiểm tra";
        }

        var generation = _selection.Current;
        await ReloadReadersAsync(generation);
    }

    private async Task RevokeAsync()
    {
        var readerId = SelectedServerReader();
        if (string.IsNullOrEmpty(_token) || string.IsNullOrWhiteSpace(readerId))
        {
            ShowStatus("Chọn đầu đọc trên danh sách để thu hồi.", false);
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Thu hồi đầu đọc {readerId}? Khóa trên RaceDay sẽ bị xóa.",
            "Thu hồi đầu đọc",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var result = await _api.RevokeAsync(BaseUrl(), _token, readerId, CancellationToken.None);
        if (!result.Succeeded)
        {
            ShowFailure(result.Failure);
            if (result.Failure.Kind == OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            return;
        }

        var note = string.Equals(DraftReaderId(), readerId, StringComparison.OrdinalIgnoreCase)
            ? $" Đã thu hồi {readerId}. Khóa trong file cấu hình không còn hiệu lực."
            : $" Đã thu hồi {readerId}.";
        ShowStatus(note.Trim(), true);
        await ReloadReadersAsync(_selection.Current);
    }

    private async Task ReloadReadersAsync(int generation)
    {
        var eventId = SelectedId(_events);
        if (string.IsNullOrEmpty(_token) || eventId == Guid.Empty)
        {
            return;
        }

        var result = await _api.ListReadersAsync(BaseUrl(), _token, eventId, CancellationToken.None);
        if (!_selection.IsCurrent(generation))
        {
            return;
        }

        if (!result.Succeeded)
        {
            ShowFailure(result.Failure);
            return;
        }

        _readerRows = result.Value ?? [];
        BindReaders();
        BindAssignReaders();
    }

    private async Task ReadTagAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            ShowStatus("Hãy đăng nhập.", false);
            return;
        }

        var scanBusy = AssignmentSessionPolicy.IsScanBusy(_gatewayRunning, CheckpointTimingEnabled);
        var rejection = AssignmentSessionPolicy.RejectRead(
            SelectedBib() is not null,
            SelectedAssignReader(),
            DraftReaderId(),
            ConfigFileReady(),
            scanBusy,
            _request?.Status);
        if (rejection is not null)
        {
            if (scanBusy)
            {
                _readStatus.Text = "Yêu cầu: Đầu đọc đang bận";
                _hint.Text = rejection;
            }

            ShowStatus(rejection, false);
            return;
        }

        var bib = SelectedBib()!;
        var readerId = SelectedAssignReader()!;
        var token = _token;
        var result = await AssignmentSessionPolicy.LaunchAsync(
            ct => _api.CreateReadRequestAsync(BaseUrl(), token, SelectedId(_events), bib.Id, readerId, ct),
            (id, ct) => _api.CancelAsync(BaseUrl(), token, id, ct),
            (request, _) => Task.FromResult(AttachGateway(request.RequestId, readerId)),
            CancellationToken.None);
        if (result.Status == AssignmentLaunchStatus.CreateFailed)
        {
            ShowFailure(result.Failure);
            if (result.Failure.Kind == OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            return;
        }

        if (result.Request is not null)
        {
            ApplyRequest(result.Request);
            if (RfidReadRequestRules.BlocksNewRequest(result.Request.Status))
            {
                _pollTimer.Start();
            }
        }

        ShowStatus(result.Message, result.GatewayReady);
    }

    private async Task RefreshRequestAsync()
    {
        if (_pollBusy || _request is null || string.IsNullOrEmpty(_token))
        {
            return;
        }

        var generation = _selection.Current;
        var requestId = _request.RequestId;
        _pollBusy = true;
        try
        {
            var result = await _api.GetReadRequestAsync(BaseUrl(), _token, requestId, CancellationToken.None);
            if (!_selection.IsCurrent(generation)
                || !AssignmentSessionPolicy.IsCurrent(_request?.RequestId, requestId))
            {
                return;
            }

            if (!result.Succeeded || result.Value is null)
            {
                ShowFailure(result.Failure);
                if (result.Failure.Kind == OrganizerFailureKind.SessionExpired)
                {
                    SignOut(clearMessage: false);
                }

                return;
            }

            ApplyRequest(result.Value);
        }
        finally
        {
            _pollBusy = false;
        }
    }

    private async Task ConfirmAsync()
    {
        if (_request is null || string.IsNullOrEmpty(_token) || !CanConfirmCurrent())
        {
            ShowStatus(
                _request is not null
                && RfidReadRequestRules.CanConfirm(_request.Status, _request.TagIds)
                && !AssignmentSessionPolicy.SameSelection(
                    _request.RegistrationId,
                    _request.ReaderId,
                    SelectedBib()?.Id ?? Guid.Empty,
                    SelectedAssignReader())
                    ? "Yêu cầu đọc không còn khớp BIB hoặc đầu đọc đang chọn."
                    : "Chỉ xác nhận khi yêu cầu đọc được đúng một EPC.",
                false);
            return;
        }

        var tag = _request.TagIds![0];
        var requestId = _request.RequestId;
        var saved = await _api.ConfirmAssignmentAsync(BaseUrl(), _token, requestId, tag, CancellationToken.None);
        if (!AssignmentSessionPolicy.IsCurrent(_request?.RequestId, requestId))
        {
            return;
        }

        if (!saved.Succeeded)
        {
            ShowFailure(saved.Failure);
            if (saved.Failure.Kind == OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            return;
        }

        ShowStatus(saved.Value?.Created == false ? "Cặp này đã được gán từ trước." : "Đã lưu gán EPC.", true);
        await RefreshRequestAsync();
    }

    private async Task CancelReadAsync()
    {
        if (_request is null || string.IsNullOrEmpty(_token))
        {
            return;
        }

        var requestId = _request.RequestId;
        var result = await _api.CancelAsync(BaseUrl(), _token, requestId, CancellationToken.None);
        if (!AssignmentSessionPolicy.IsCurrent(_request?.RequestId, requestId))
        {
            // Tab đã chuyển sang yêu cầu khác. Phản hồi hủy của yêu cầu cũ không được ghi đè.
            return;
        }

        if (!result.Succeeded || result.Value is null)
        {
            ShowFailure(result.Failure);
            return;
        }

        ApplyRequest(result.Value);
        ShowStatus(RfidReadRequestRules.Describe(result.Value.Status), result.Value.Status != "Expired");
    }

    private async Task RetryReadAsync()
    {
        if (_request is not null && RfidReadRequestRules.CanCancel(_request.Status))
        {
            await CancelReadAsync();
        }

        _request = _request?.Status is "Cancelled" or "Expired" ? null : _request;
        if (RfidReadRequestRules.BlocksNewRequest(_request?.Status))
        {
            return;
        }

        await ReadTagAsync();
    }

    private async Task StartScanAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            ShowStatus("Hãy đăng nhập.", false);
            return;
        }

        var plan = AssignmentSessionPolicy.PlanScanStart(
            _gatewayRunning,
            _sessionReaderId,
            SelectedAssignReader() ?? SelectedServerReader() ?? DraftReaderId(),
            _request?.Status,
            _request?.ReaderId);
        if (plan.Kind == ScanStartKind.Rejected)
        {
            ShowStatus(plan.Message, false);
            return;
        }

        var readerId = plan.ReaderId;
        var result = await _api.StartCheckpointScanAsync(BaseUrl(), _token, readerId, CancellationToken.None);
        if (!result.Succeeded)
        {
            ShowFailure(result.Failure);
            if (result.Failure.Kind is OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            return;
        }

        // Quyền quét chỉ bật ở đây, sau khi RaceDay nhận lệnh, và chỉ cho phiên đang chạy đúng đầu đọc này.
        var scanning = plan.Kind == ScanStartKind.LocalSession && _scan.TryEnable(readerId);
        var message = scanning || plan.Kind == ScanStartKind.ServerOnly
            ? plan.Message
            : "RaceDay đã nhận lệnh bật quét, nhưng Gateway trong ứng dụng đã dừng hoặc đổi đầu đọc. Chưa quét tại máy này.";
        ShowStatus(message, scanning);
        AppendLog(scanning
            ? $"Bật quét checkpoint cho {readerId}. Mode: {result.Value?.Mode}"
            : $"Đã gửi lệnh bật quét cho {readerId} lên RaceDay. Gateway tại máy này chưa quét. Mode: {result.Value?.Mode}");
        UpdateButtons();
        await LoadTimelineAsync(showEmpty: true);
        _timelineTimer.Start();
        await ReloadReadersAsync(_selection.Current);
    }

    private async Task LoadTimelineAsync(bool showEmpty)
    {
        if (_timelineBusy)
        {
            return;
        }

        var bib = SelectedBib();
        var eventId = SelectedId(_events);
        if (string.IsNullOrEmpty(_token) || bib is null || eventId == Guid.Empty)
        {
            if (showEmpty)
            {
                ShowStatus("Chọn giải và BIB để xem timeline.", false);
            }

            return;
        }

        var generation = _selection.Current;
        var distanceId = SelectedId(_distances);
        _timelineBusy = true;
        try
        {
            var page = await _api.ListTimelineAsync(
                BaseUrl(),
                _token,
                eventId,
                bib.Key,
                distanceId == Guid.Empty ? null : distanceId,
                CancellationToken.None);
            if (!_selection.IsCurrent(generation))
            {
                return;
            }

            if (!page.Succeeded)
            {
                ShowFailure(page.Failure);
                if (page.Failure.Kind == OrganizerFailureKind.SessionExpired)
                {
                    SignOut(clearMessage: false);
                }

                return;
            }

            BindTimeline(page.Value?.Items ?? []);
            _raceDay.Text = "RaceDay: Đã kết nối";
        }
        finally
        {
            _timelineBusy = false;
        }
    }

    private async Task StartGatewayAsync()
    {
        if (_gatewayRunning)
        {
            ShowStatus("Gateway đang chạy.", false);
            return;
        }

        var started = StartGatewayCore(assignmentWait: false);
        ShowStatus(
            started.Ok
                ? "Gateway đang chạy ở trạng thái chờ. Chưa quét checkpoint cho tới khi bấm Bật quét checkpoint."
                : started.Error ?? "Không mở được Gateway.",
            started.Ok);
        await Task.CompletedTask;
    }

    private GatewayAttachResult AttachGateway(Guid requestId, string readerId)
    {
        var kind = AssignmentSessionPolicy.Attach(_gatewayRunning, _sessionReaderId, readerId);
        if (kind == GatewayAttachKind.Failed)
        {
            return new GatewayAttachResult(kind, "Gateway đang chạy cho đầu đọc khác. Không mở thêm kết nối.");
        }

        if (kind == GatewayAttachKind.Reuse)
        {
            _failRequestId = requestId;
            return new GatewayAttachResult(kind, "Đã tạo yêu cầu đọc. Gateway đang chạy sẽ nộp EPC.");
        }

        _failRequestId = requestId;
        var started = StartGatewayCore(assignmentWait: true);
        if (!started.Ok)
        {
            _failRequestId = null;
            return new GatewayAttachResult(GatewayAttachKind.Failed, started.Error ?? "Không mở được Gateway.");
        }

        return new GatewayAttachResult(GatewayAttachKind.Start, "Đã tạo yêu cầu đọc và mở Gateway ở chế độ chờ gán.");
    }

    private (bool Ok, string? Error) StartGatewayCore(bool assignmentWait)
    {
        if (_gatewayRunning)
        {
            return (false, "Gateway đang chạy.");
        }

        var path = RequireProfilePath();
        if (path is null || !File.Exists(path))
        {
            return (false, "Hãy ghép và lưu cấu hình trước khi chạy Gateway.");
        }

        GatewayRuntimeOptions options;
        try
        {
            var loaded = GatewayConfigLoader.Load(path, AppContext.BaseDirectory, Path.GetDirectoryName(path)!);
            foreach (var line in loaded.DescribeStartup())
            {
                AppendLog(line);
            }

            foreach (var warning in ReaderIdentityWarnings.Find(loaded.Path, loaded.Options))
            {
                AppendLog(warning);
            }

            options = loaded.Options;
        }
        catch (InvalidOperationException ex)
        {
            return (false, GatewayLog.Redact(ex.Message, ServiceKey()));
        }

        if (!_gate.TryEnter(path, options.ReaderId, out var reason))
        {
            return (false, reason);
        }

        var generation = Interlocked.Increment(ref _linkGeneration);
        _gatewayCts?.Dispose();
        _gatewayCts = new CancellationTokenSource();
        var token = _gatewayCts.Token;
        _gatewayRunning = true;
        _runningPath = path;
        _sessionReaderId = options.ReaderId;
        // Phiên nào cũng mở ở trạng thái chưa quét, kể cả khi phiên trước đã bật quét.
        _scan.Open(options.ReaderId);
        UpdateButtons();
        AppendLog(assignmentWait
            ? "Mở Gateway ở chế độ chờ gán. Chưa quét checkpoint."
            : "Chạy Gateway ở trạng thái chờ. Chỉ quét checkpoint sau khi Bật quét checkpoint thành công.");
        _gatewayTask = Task.Run(async () =>
        {
            try
            {
                var result = await GatewaySession.RunAsync(
                    options,
                    token,
                    line => AppendLog(line),
                    readerConnected: connected => OnReaderLink(generation, options.ReaderId, connected),
                    allowCheckpointTiming: _scan.AllowsTiming,
                    assignmentReport: report => OnAssignmentReport(generation, report));
                Post(() =>
                {
                    var failedRequest = result.ExitCode != 0 ? _failRequestId : null;
                    if (failedRequest is Guid id
                        && _request?.RequestId == id
                        && RfidReadRequestRules.CanCancel(_request.Status))
                    {
                        ShowStatus(result.Message ?? "Gateway dừng vì lỗi.", false);
                        _ = CancelReadAsync();
                        return;
                    }

                    ShowStatus(result.Message ?? "Gateway đã dừng.", result.ExitCode == 0);
                });
            }
            finally
            {
                _gate.Exit(path);
                Post(() =>
                {
                    // Dừng Gateway đã tăng thế hệ và tự dọn. Chỉ phiên tự thoát mới dọn ở đây,
                    // để lời gọi đến muộn không tắt một phiên mới mở.
                    if (generation == Volatile.Read(ref _linkGeneration))
                    {
                        FinishGateway();
                    }
                });
            }
        });
        return (true, null);
    }

    private async Task StopGatewayAsync()
    {
        if (!_gatewayRunning || _gatewayCts is null)
        {
            return;
        }

        Interlocked.Increment(ref _linkGeneration);
        _gatewayCts.Cancel();
        var task = _gatewayTask;
        if (task is not null)
        {
            var finished = await Task.WhenAny(task, Task.Delay(8000));
            if (finished != task)
            {
                ShowStatus("Gateway chưa thoát hết sau 8 giây.", false);
            }
        }

        FinishGateway();
        AppendLog("Đã dừng RFID Gateway.");
    }

    private void FinishGateway()
    {
        _gatewayRunning = false;
        _runningPath = null;
        _sessionReaderId = null;
        _scan.Close();
        _liveReaderId = null;
        _liveConnected = false;
        UpdateButtons();
        BindReaders();
    }

    private void OnAssignmentReport(int generation, AssignmentReadReport report)
    {
        Post(() =>
        {
            if (generation != Volatile.Read(ref _linkGeneration))
            {
                return;
            }

            // Luôn giữ báo cáo mới nhất; tab chỉ dùng khi nó thuộc đúng yêu cầu đang mở.
            _localRead = report;
            if (!AssignmentSessionPolicy.IsCurrent(_request?.RequestId, report.RequestId))
            {
                return;
            }

            RenderRequest();
            UpdateButtons();
            if (report.Posted || report.State == AssignmentReadState.ServerHasResult)
            {
                // Kết quả đã lên RaceDay: hỏi lại ngay thay vì chờ nhịp hẹn giờ của tab.
                _ = RefreshRequestAsync();
            }
        });
    }

    private AssignmentReadReport? LocalRead() =>
        _request is not null && _localRead is not null && _localRead.RequestId == _request.RequestId
            ? _localRead
            : null;

    private void RenderRequest()
    {
        if (_request is null)
        {
            _readStatus.Text = "Yêu cầu: —";
            _epc.Text = "EPC: —";
            _hint.Text = AssignmentSessionPolicy.ReadPrompt;
            return;
        }

        var tags = _request.TagIds ?? [];
        var local = LocalRead();
        _readStatus.Text = "Yêu cầu: " + RfidReadRequestRules.StatusLabel(_request.Status, local);
        _epc.Text = tags.Count == 0 ? "EPC: —" : "EPC: " + string.Join(", ", tags);
        _hint.Text = RfidReadRequestRules.Describe(_request.Status, local);
    }

    private void OnReaderLink(int generation, string readerId, bool connected)
    {
        if (generation != Volatile.Read(ref _linkGeneration))
        {
            return;
        }

        Post(() =>
        {
            if (generation != Volatile.Read(ref _linkGeneration))
            {
                return;
            }

            _liveReaderId = readerId;
            _liveConnected = connected;
            _readerLink.Text = connected ? "Đầu đọc: Đang kết nối" : "Đầu đọc: Không kết nối";
            BindReaders();
        });
    }

    private void ApplyRequest(ReadRequestItem request)
    {
        _request = request;
        RenderRequest();
        if (!RfidReadRequestRules.BlocksNewRequest(request.Status))
        {
            _pollTimer.Stop();
        }

        if (string.Equals(request.Status, "Expired", StringComparison.Ordinal))
        {
            ShowStatus("Yêu cầu đọc đã hết hạn.", false);
        }

        UpdateButtons();
    }

    private void AbandonRead(bool cancelOnServer)
    {
        var open = _request;
        _request = null;
        _pollTimer.Stop();
        RenderRequest();
        if (cancelOnServer
            && open is not null
            && !string.IsNullOrEmpty(_token)
            && RfidReadRequestRules.CanCancel(open.Status))
        {
            var token = _token;
            var id = open.RequestId;
            _ = _api.CancelAsync(BaseUrl(), token, id, CancellationToken.None);
        }

        UpdateButtons();
    }

    private void BindProfiles(string? selectedPath)
    {
        var directory = OrganizerUiPreferences.ProfileDirectory;
        Directory.CreateDirectory(directory);
        var paths = OrganizerUiPreferences.StandardFiles
            .Select(name => Path.Combine(directory, name))
            .ToList();
        if (Directory.Exists(directory))
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
            {
                if (string.Equals(Path.GetFileName(file), "organizer-ui.json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!paths.Any(path => string.Equals(path, file, StringComparison.OrdinalIgnoreCase)))
                {
                    paths.Add(file);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(selectedPath)
            && !paths.Any(path => string.Equals(path, selectedPath, StringComparison.OrdinalIgnoreCase)))
        {
            paths.Add(selectedPath);
        }

        _suppress++;
        try
        {
            _profiles.Items.Clear();
            foreach (var path in paths)
            {
                _profiles.Items.Add(new Choice(Guid.Empty, path, Path.GetFileName(path)));
            }
        }
        finally
        {
            _suppress--;
        }

        SelectProfile(string.IsNullOrWhiteSpace(selectedPath) ? paths.FirstOrDefault() : selectedPath);
    }

    private void BrowseProfile()
    {
        if (_gatewayRunning)
        {
            ShowStatus("Gateway đang chạy. Dừng Gateway trước khi đổi file cấu hình.", false);
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Filter = "Cấu hình Gateway (*.json)|*.json",
            CheckFileExists = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        BindProfiles(dialog.FileName);
    }

    private void LoadDraftIntoFields()
    {
        var path = SelectedPath();
        if (path is null)
        {
            _draft = null;
            ApplyKeyLabel();
            return;
        }

        try
        {
            _draft = GatewayPairingWorkflow.LoadOrCreate(path);
        }
        catch (InvalidOperationException ex)
        {
            _draft = null;
            ApplyGatewayUrlLabel();
            ShowStatus(ex.Message, false);
            return;
        }

        ApplyDraftFields();
    }

    private void ApplyDraftFields()
    {
        if (_draft is null)
        {
            ApplyGatewayUrlLabel();
            return;
        }

        _host.Text = GatewayConfigLoader.ReadString(_draft, "Reader", "Host") ?? "";
        _port.Text = (GatewayConfigLoader.ReadOptionalInt(_draft, "Reader", "Port") ?? GatewayConfigRules.DefaultPort).ToString();
        ApplyKeyLabel();
    }

    private void ApplyKeyLabel()
    {
        _keyState.Text = "ServiceKey: " + GatewayConfigRules.MaskServiceKey(ServiceKey());
        ApplyGatewayUrlLabel();
    }

    private void ApplyGatewayUrlLabel()
    {
        var path = SelectedPath();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _gatewayUrl.Text = GatewayConfigEditor.DescribeMissingFileUrl();
            return;
        }

        if (_draft is null)
        {
            _gatewayUrl.Text = GatewayConfigEditor.DescribeUnreadableUrl();
            return;
        }

        _gatewayUrl.Text = GatewayConfigEditor.DescribeNextRunUrl(
            GatewayConfigLoader.ReadString(_draft, "Api", "BaseUrl"));
    }

    private void BindReaders()
    {
        var selected = SelectedServerReader();
        _readers.BeginUpdate();
        _readers.Items.Clear();
        foreach (var row in _readerRows)
        {
            var readerId = row.ReaderId ?? "";
            var checkpoint = _checkpointRows.FirstOrDefault(item => item.CheckpointId == row.CheckpointId);
            var checkpointText = checkpoint is null
                ? row.CheckpointId.ToString()
                : CheckpointLabels.Format(checkpoint.Name, checkpoint.Type, checkpoint.Km);
            var item = new ListViewItem(readerId);
            item.SubItems.Add(checkpointText);
            item.SubItems.Add(CheckpointLabels.RegistryStatus(row.Status));
            item.SubItems.Add(ConnectionText(readerId));
            item.SubItems.Add(row.Mode ?? "");
            item.Tag = readerId;
            _readers.Items.Add(item);
            if (string.Equals(readerId, selected, StringComparison.OrdinalIgnoreCase))
            {
                item.Selected = true;
            }
        }

        _readers.EndUpdate();
        BindAssignReaders();
    }

    private void BindAssignReaders()
    {
        var checkpointId = SelectedId(_checkpoints);
        var previous = SelectedAssignReader();
        var choices = _readerRows
            .Where(row => CheckpointLabels.IsUsableReader(row.Status))
            .Where(row => checkpointId == Guid.Empty || row.CheckpointId == checkpointId)
            .Select(row => new Choice(Guid.Empty, row.ReaderId ?? "", AssignReaderLabel(row)))
            .ToList();
        BindChoices(_assignReaders, choices);
        if (!string.IsNullOrWhiteSpace(previous))
        {
            SelectKey(_assignReaders, previous);
        }
    }

    private void BindBibs()
    {
        var distanceId = SelectedId(_distances);
        var previous = SelectedBib()?.Id ?? Guid.Empty;
        var choices = _registrations
            .Where(row => string.Equals(row.Status, "Confirmed", StringComparison.OrdinalIgnoreCase))
            .Where(row => !string.IsNullOrWhiteSpace(row.BibNumber))
            .Where(row => distanceId == Guid.Empty || row.DistanceId == distanceId)
            .OrderBy(row => row.BibNumber, StringComparer.OrdinalIgnoreCase)
            .Select(row => new Choice(row.Id, row.BibNumber!.Trim(), BibLabel(row)))
            .ToList();
        BindChoices(_bibs, choices);
        if (previous != Guid.Empty)
        {
            SelectId(_bibs, previous);
        }
    }

    private void BindTimeline(IReadOnlyList<TimelineItem> items)
    {
        _timeline.BeginUpdate();
        _timeline.Items.Clear();
        foreach (var item in items)
        {
            var checkpoint = string.IsNullOrWhiteSpace(item.CheckpointName)
                ? item.CheckpointId?.ToString() ?? ""
                : item.CheckpointName;
            var row = new ListViewItem(FormatWhen(item.OccurredAtUtc));
            row.SubItems.Add(item.BibNumber ?? "");
            row.SubItems.Add(checkpoint);
            row.SubItems.Add(item.Sequence.ToString());
            row.SubItems.Add(item.EventType ?? "");
            row.SubItems.Add(item.ScanMethod ?? "");
            _timeline.Items.Add(row);
        }

        _timeline.EndUpdate();
    }

    private void ClearTimeline() => _timeline.Items.Clear();

    private void ClearPlaceData()
    {
        _suppress++;
        try
        {
            _events.Items.Clear();
            _distances.Items.Clear();
            _checkpoints.Items.Clear();
            _bibs.Items.Clear();
            _assignReaders.Items.Clear();
            _readers.Items.Clear();
            _timeline.Items.Clear();
        }
        finally
        {
            _suppress--;
        }
        _registrations = [];
        _readerRows = [];
        _checkpointRows = [];
    }

    private string ConnectionText(string readerId)
    {
        if (!string.IsNullOrEmpty(_liveReaderId)
            && string.Equals(_liveReaderId, readerId, StringComparison.OrdinalIgnoreCase))
        {
            return _liveConnected ? "Đang kết nối" : "Không kết nối";
        }

        if (!string.IsNullOrEmpty(_probedReaderId)
            && string.Equals(_probedReaderId, readerId, StringComparison.OrdinalIgnoreCase)
            && _probeOk is bool ok)
        {
            return ok ? "Đang kết nối" : "Không kết nối";
        }

        return "Chưa kiểm tra";
    }

    private void UpdateButtons()
    {
        var loggedIn = !string.IsNullOrEmpty(_token);
        var busy = Volatile.Read(ref _busy) != 0;
        _login.Enabled = !busy;
        _logout.Enabled = loggedIn && !busy;
        _probeApi.Enabled = !busy;
        _events.Enabled = loggedIn && !busy;
        _distances.Enabled = loggedIn && !busy;
        _checkpoints.Enabled = loggedIn && !busy;
        var discovery = ReaderDiscoveryGate.CanStart(_gatewayRunning, busy);
        _profiles.Enabled = !_gatewayRunning;
        _browse.Enabled = !_gatewayRunning && !busy;
        _createProfile.Enabled = !_gatewayRunning && !busy;
        _editProfile.Enabled = !_gatewayRunning && !busy;
        _probeReader.Enabled = discovery;
        _findReader.Enabled = discovery && _modeAp.Checked;
        _refreshAdapters.Enabled = !_gatewayRunning && _modeAp.Checked;
        _adapters.Enabled = !_gatewayRunning && _modeAp.Checked;
        _modeAp.Enabled = !_gatewayRunning && !busy;
        _modeSta.Enabled = !_gatewayRunning && !busy;
        _saveHost.Enabled = !busy && !_gatewayRunning;
        _pair.Enabled = loggedIn && !busy && !_gatewayRunning;
        _reissue.Enabled = loggedIn && !busy && !_gatewayRunning;
        _revoke.Enabled = loggedIn && !busy && !_gatewayRunning;
        var openRequest = RfidReadRequestRules.BlocksNewRequest(_request?.Status);
        var scanBusy = AssignmentSessionPolicy.IsScanBusy(_gatewayRunning, CheckpointTimingEnabled);
        _bibs.Enabled = loggedIn && !busy && !openRequest;
        _assignReaders.Enabled = loggedIn && !busy && !openRequest;
        _read.Enabled = loggedIn && !busy && !scanBusy && !openRequest && SelectedBib() is not null && SelectedAssignReader() is not null;
        _confirm.Enabled = loggedIn && !busy && CanConfirmCurrent();
        if (scanBusy && !openRequest)
        {
            _readStatus.Text = "Yêu cầu: Đầu đọc đang bận";
            _hint.Text = AssignmentSessionPolicy.ScanBusyMessage;
        }
        else if (_hint.Text == AssignmentSessionPolicy.ScanBusyMessage)
        {
            RenderRequest();
        }

        var gatewayText = AssignmentSessionPolicy.DescribeGateway(
            _gatewayRunning,
            _sessionReaderId,
            CheckpointTimingEnabled,
            _request?.Status);
        _assignGateway.Text = gatewayText;
        _gatewayState.Text = gatewayText;
        _cancelRead.Enabled = loggedIn && !busy && RfidReadRequestRules.CanCancel(_request?.Status);
        _retry.Enabled = loggedIn && !busy && RfidReadRequestRules.CanRetry(_request?.Status, LocalRead());
        _startGateway.Enabled = !busy && !_gatewayRunning;
        _stopGateway.Enabled = _gatewayRunning;
        _startScan.Enabled = loggedIn && !busy;
        _reloadTimeline.Enabled = loggedIn && !busy;
        _host.ReadOnly = _gatewayRunning;
        _port.ReadOnly = _gatewayRunning;
    }

    private bool Failed<T>(ApiCall<T> call)
    {
        if (call.Succeeded)
        {
            return false;
        }

        ShowFailure(call.Failure);
        if (call.Failure.Kind == OrganizerFailureKind.SessionExpired)
        {
            SignOut(clearMessage: false);
        }

        return true;
    }

    private void ShowFailure(OrganizerFailure failure)
    {
        if (failure.Kind == OrganizerFailureKind.Cancelled)
        {
            return;
        }

        var text = failure.Kind switch
        {
            OrganizerFailureKind.Offline => "Mất kết nối tới RaceDay.",
            OrganizerFailureKind.SessionExpired => "Phiên đăng nhập đã hết. Hãy đăng nhập lại.",
            OrganizerFailureKind.ReadExpired => "Yêu cầu đọc đã hết hạn.",
            OrganizerFailureKind.ReaderNotReady => failure.Message,
            _ => failure.Message
        };
        if (failure.Kind == OrganizerFailureKind.Offline)
        {
            _raceDay.Text = "RaceDay: Mất kết nối";
        }

        ShowStatus(string.IsNullOrWhiteSpace(text) ? "Không thực hiện được thao tác." : text, false);
    }

    private void ShowStatus(string message, bool ok)
    {
        var safe = GatewayLog.Redact(message, _token, ServiceKey());
        _status.Text = safe;
        _status.ForeColor = ok ? Color.FromArgb(15, 107, 76) : Color.FromArgb(157, 28, 28);
    }

    private void AppendLog(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        var safe = GatewayLog.Redact(line, _token, ServiceKey());
        Post(() =>
        {
            _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {safe}{Environment.NewLine}");
            var lines = _log.Lines;
            if (lines.Length > 400)
            {
                _log.Lines = lines[^400..];
            }
        });
    }

    private void Post(Action action)
    {
        if (IsDisposed)
        {
            return;
        }

        try
        {
            if (InvokeRequired)
            {
                BeginInvoke(action);
            }
            else
            {
                action();
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnAssignmentSelectionChanged()
    {
        if (_suppress > 0 || _request is null)
        {
            return;
        }

        if (RfidReadRequestRules.BlocksNewRequest(_request.Status))
        {
            return;
        }

        if (AssignmentSessionPolicy.SameSelection(
                _request.RegistrationId,
                _request.ReaderId,
                SelectedBib()?.Id ?? Guid.Empty,
                SelectedAssignReader()))
        {
            return;
        }

        _request = null;
        _pollTimer.Stop();
        RenderRequest();
        UpdateButtons();
    }

    private bool CanConfirmCurrent() =>
        _request is not null
        && RfidReadRequestRules.CanConfirmSelection(
            _request.Status,
            _request.TagIds,
            _request.RegistrationId,
            _request.ReaderId,
            SelectedBib()?.Id ?? Guid.Empty,
            SelectedAssignReader());

    private bool ConfigFileReady()
    {
        var path = SelectedPath();
        return path is not null && File.Exists(path) && _draft is not null;
    }

    private bool CheckpointTimingEnabled => _scan.Enabled;

    private bool TryReadEndpoint(out string host, out int port)
    {
        host = _host.Text.Trim();
        if (!GatewayConfigRules.IsValidHost(host) || !GatewayConfigRules.TryParsePort(_port.Text, out port))
        {
            ShowStatus("Cần IP và cổng đầu đọc hợp lệ.", false);
            port = 0;
            return false;
        }

        return true;
    }

    private string? RequireProfilePath()
    {
        var path = SelectedPath();
        if (path is null)
        {
            ShowStatus("Chọn file cấu hình cục bộ.", false);
        }

        return path;
    }

    private string BaseUrl() => _baseUrl.Text.Trim();

    private string? ServiceKey() =>
        _draft is null ? null : GatewayConfigLoader.ReadString(_draft, "Api", "ServiceKey");

    private string DraftReaderId() =>
        _draft is null ? "" : GatewayConfigLoader.ReadString(_draft, "Reader", "ReaderId") ?? "";

    private string? SelectedPath() => _profiles.SelectedItem is Choice choice && choice.Key.Length > 0 ? choice.Key : null;

    private string? SelectedServerReader() =>
        _readers.SelectedItems.Count == 0 ? null : _readers.SelectedItems[0].Tag as string;

    private string? SelectedAssignReader() =>
        _assignReaders.SelectedItem is Choice choice && choice.Key.Length > 0 ? choice.Key : null;

    private Choice? SelectedBib() => _bibs.SelectedItem as Choice;

    private static Guid SelectedId(ComboBox box) => box.SelectedItem is Choice choice ? choice.Id : Guid.Empty;

    private void SelectProfile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            LoadDraftIntoFields();
            return;
        }

        _suppress++;
        try
        {
            SelectKey(_profiles, path);
            if (_profiles.SelectedIndex < 0 && _profiles.Items.Count > 0)
            {
                _profiles.SelectedIndex = 0;
            }
        }
        finally
        {
            _suppress--;
        }

        LoadDraftIntoFields();
    }

    private static void SelectId(ComboBox box, Guid id)
    {
        for (var index = 0; index < box.Items.Count; index++)
        {
            if (box.Items[index] is Choice choice && choice.Id == id)
            {
                box.SelectedIndex = index;
                return;
            }
        }
    }

    private static void SelectKey(ComboBox box, string key)
    {
        for (var index = 0; index < box.Items.Count; index++)
        {
            if (box.Items[index] is Choice choice && string.Equals(choice.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = index;
                return;
            }
        }
    }

    private void BindChoices(ComboBox box, IReadOnlyList<Choice> choices, Guid selectId = default)
    {
        _suppress++;
        try
        {
            box.BeginUpdate();
            box.Items.Clear();
            foreach (var choice in choices)
            {
                box.Items.Add(choice);
            }

            if (selectId != Guid.Empty)
            {
                SelectId(box, selectId);
            }
            else
            {
                box.SelectedIndex = -1;
            }

            box.EndUpdate();
        }
        finally
        {
            _suppress--;
        }
    }

    private static string EventLabel(OrganizerEventItem item)
    {
        var name = string.IsNullOrWhiteSpace(item.Name) ? item.Id.ToString() : item.Name.Trim();
        return string.IsNullOrWhiteSpace(item.Date) ? name : $"{name} · {item.Date}";
    }

    private static string DistanceLabel(OrganizerDistanceItem item)
    {
        var name = string.IsNullOrWhiteSpace(item.Name) ? item.Id.ToString() : item.Name.Trim();
        return item.DistanceKm > 0 ? $"{name} · {item.DistanceKm:0.##} km" : name;
    }

    private static string BibLabel(RegistrationItem item)
    {
        var name = string.IsNullOrWhiteSpace(item.FullName) ? "" : " — " + item.FullName.Trim();
        var check = item.CheckedInAtUtc is null ? "" : " · đã check-in";
        return $"BIB {item.BibNumber}{name}{check}";
    }

    private static string AssignReaderLabel(RfidReaderItem row) =>
        $"{row.ReaderId} · {CheckpointLabels.RegistryStatus(row.Status)}";

    private static string FormatWhen(DateTime utc)
    {
        var value = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh" })
        {
            try
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
                return TimeZoneInfo.ConvertTimeFromUtc(value, zone).ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return value.ToString("yyyy-MM-dd HH:mm:ss'Z'");
    }

    private sealed class Choice(Guid id, string key, string text)
    {
        public Guid Id { get; } = id;
        public string Key { get; } = key;
        public override string ToString() => text;
    }
}
