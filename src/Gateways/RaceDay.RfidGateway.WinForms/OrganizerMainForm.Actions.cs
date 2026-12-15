using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;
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
        var prefs = OrganizerUiPreferences.Load(_preferencesPath);
        _username.Text = prefs.Username;
        BindProfiles(prefs.ConfigPath);
    }

    private void SavePreferences()
    {
        try
        {
            var prefs = new OrganizerUiPreferences
            {
                BaseUrl = OrganizerBackend.BaseUrl,
                Username = _username.Text.Trim(),
                ConfigPath = SelectedPath() ?? ""
            };
            prefs.Save(_preferencesPath);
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
        _organizerId = result.Value.UserId;
        _authenticatedOrganizerId = result.Value.UserId;
        _authenticatedEnvironmentKey = OfflineEnvironmentKey.TryCreate(BaseUrl(), out var environmentKey)
            ? environmentKey
            : null;
        _unlockedOrganizerId = Guid.Empty;
        _unlockedEnvironmentKey = null;
        var restoreWarning = false;
        if (_operatorLock.TryPreparedOrganizer(BaseUrl(), out var prepared) && prepared != result.Value.UserId)
        {
            var revoked = _operatorLock.Revoke(BaseUrl());
            if (!revoked.Succeeded)
            {
                restoreWarning = true;
                ShowStatus(revoked.Message, false);
            }
        }

        _password.Clear();
        _session.Text = result.Value.ToString();
        _raceDay.Text = "RaceDay: Đã kết nối";
        SavePreferences();
        if (!restoreWarning)
        {
            ShowStatus(result.Value.MustChangePassword
                ? "Đã đăng nhập. Tài khoản đang được yêu cầu đổi mật khẩu trên web."
                : "Đã đăng nhập.", true);
        }
        await LoadEventChildrenAsync(_selection.Current, reloadEvents: true);
    }

    private void SignOut(bool clearMessage)
    {
        var token = _token;
        var open = _request;
        var revoked = _operatorLock.Revoke(BaseUrl());
        _token = null;
        _organizerId = Guid.Empty;
        _authenticatedOrganizerId = Guid.Empty;
        _authenticatedEnvironmentKey = null;
        _unlockedOrganizerId = Guid.Empty;
        _unlockedEnvironmentKey = null;
        _session.Text = "Chưa đăng nhập";
        _selection.Invalidate();
        _watch.End();
        AbandonRead(cancelOnServer: false);
        if (!string.IsNullOrEmpty(token)
            && open is not null
            && RfidReadRequestRules.CanCancel(open.Status))
        {
            _ = _api.CancelAsync(BaseUrl(), token, open.RequestId, CancellationToken.None);
        }
        ClearPlaceData();
        if (!revoked.Succeeded)
        {
            ShowStatus(revoked.Message, false);
        }
        else if (clearMessage)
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
        _distanceRows = [];
        _readerRows = [];
        BindReaders();
        ShowLocalRosterHint("Chọn cự ly để xem bản BIB đã lưu của giải này, hoặc bấm «Mở danh sách BIB đã lưu».");
        UpdateButtons();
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
        ShowSavedRosterForSelection();
        UpdateButtons();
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
            _eventRows = eventsTask.Result.Value ?? [];
            var previous = eventId;
            BindChoices(_events, (eventsTask.Result.Value ?? [])
                .Select(item => new Choice(item.Id, "", EventLabel(item)))
                .ToList(), previous);

            if (SelectedId(_events) == Guid.Empty)
            {
                _registrations = [];
                _distanceRows = [];
                _readerRows = [];
                BindReaders();
                BindBibs();
                ShowLocalRosterHint("Chọn giải và cự ly, rồi bấm «Tải danh sách BIB».");
                return;
            }

            if (SelectedId(_events) != eventId)
            {
                await LoadEventChildrenAsync(generation, reloadEvents: false);
                return;
            }
        }

        _distanceRows = distancesTask.Result.Value?.Distances ?? [];
        BindChoices(_distances, _distanceRows
            .Select(item => new Choice(item.Id, "", DistanceLabel(item)))
            .ToList());
        _readerRows = readersTask.Result.Value ?? [];
        _registrations = registrationsTask.Result.Value ?? [];
        BindReaders();
        BindBibs();
        ShowSavedRosterForSelection();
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

        OrganizerBackend.Retarget(draft);
        GatewayPairingWorkflow.PrepareDraft(draft, OrganizerBackend.BaseUrl, host, port);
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

        OrganizerBackend.Retarget(draft);
        GatewayPairingWorkflow.PrepareDraft(draft, OrganizerBackend.BaseUrl, host, port);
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
        if (_assignment.Mode == AssignmentMode.Offline)
        {
            await ReadOfflineTagAsync();
            return;
        }

        if (string.IsNullOrEmpty(_token))
        {
            ShowStatus("Hãy đăng nhập.", false);
            return;
        }

        var online = _assignment.Mode == AssignmentMode.Online;
        var scanBusy = AssignmentSessionPolicy.IsScanBusy(_gatewayRunning, CheckpointTimingEnabled);
        var rejection = AssignmentSessionPolicy.RejectRead(
            online ? _assignment.RegistrationId != Guid.Empty : SelectedBib() is not null,
            online ? _assignment.ReaderId : SelectedAssignReader(),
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

        if (online)
        {
            await ReadOnlineSessionAsync();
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
            if (result.GatewayReady)
            {
                _watch.Begin(SelectedId(_events), bib.Id, readerId, result.Request.RequestId);
            }

            ApplyRequest(result.Request);
            if (RfidReadRequestRules.BlocksNewRequest(result.Request.Status))
            {
                _pollTimer.Start();
            }
        }

        ShowStatus(result.Message, result.GatewayReady);
    }

    private async Task ReadOnlineSessionAsync()
    {
        var token = _token;
        if (string.IsNullOrEmpty(token))
        {
            return;
        }

        var eventId = SelectedId(_events);
        var readerId = _assignment.ReaderId;
        var registrationId = _assignment.RegistrationId;
        var started = await _assignment.BeginOnlineAsync(
            (registration, reader, ct) => _api.CreateReadRequestAsync(BaseUrl(), token, eventId, registration, reader, ct),
            CancellationToken.None);
        if (!started.Attachable)
        {
            if (started.RequestToCancel is Guid staleId)
            {
                await _api.CancelAsync(BaseUrl(), token, staleId, CancellationToken.None);
            }

            return;
        }

        var created = started.Created;
        if (!created.Succeeded || created.Value is null || created.Value.RequestId == Guid.Empty)
        {
            ShowFailure(created.Failure);
            if (created.Failure.Kind == OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            return;
        }

        var request = created.Value;
        var attached = AttachGateway(request.RequestId, readerId);
        if (attached.Kind == GatewayAttachKind.Failed)
        {
            _assignment.Cancel();
            await _api.CancelAsync(BaseUrl(), token, request.RequestId, CancellationToken.None);
            ShowStatus(string.IsNullOrWhiteSpace(attached.Message) ? "Không mở được Gateway." : attached.Message, false);
            return;
        }

        _watch.Begin(eventId, registrationId, readerId, request.RequestId);
        ApplyRequest(request);
        if (RfidReadRequestRules.BlocksNewRequest(request.Status))
        {
            _pollTimer.Start();
        }

        ShowStatus(
            string.IsNullOrWhiteSpace(attached.Message)
                ? "Đã tạo yêu cầu đọc. Gateway đang chạy sẽ nộp EPC."
                : attached.Message,
            true);
    }

    private async Task RefreshRequestAsync()
    {
        if (_staffCovering || _pollBusy || _request is null || string.IsNullOrEmpty(_token))
        {
            return;
        }

        var generation = _selection.Current;
        var requestId = _request.RequestId;
        _pollBusy = true;
        try
        {
            var result = await _api.GetReadRequestAsync(BaseUrl(), _token, requestId, CancellationToken.None);
            if (_staffCovering || !_selection.IsCurrent(generation)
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

            var decision = _watch.Decide(
                result.Value,
                _gatewayRunning,
                SelectedBib()?.Id ?? Guid.Empty,
                SelectedAssignReader());
            if (decision == AssignmentRenewal.Ignore)
            {
                return;
            }

            if (decision == AssignmentRenewal.Renew)
            {
                await RenewAssignmentAsync();
                return;
            }

            ApplyRequest(result.Value);
        }
        finally
        {
            _pollBusy = false;
        }
    }

    private async Task RenewAssignmentAsync()
    {
        if (!_watch.TryBeginRenewal() || string.IsNullOrEmpty(_token))
        {
            return;
        }

        var token = _token;
        var eventId = _watch.EventId;
        var registrationId = _watch.RegistrationId;
        var readerId = _watch.ReaderId;
        var previousId = _watch.RequestId;
        try
        {
            var created = await _api.CreateReadRequestAsync(
                BaseUrl(),
                token,
                eventId,
                registrationId,
                readerId,
                CancellationToken.None);
            var stillWaiting = _watch.Active
                && !_watch.Holding
                && _gatewayRunning
                && AssignmentSessionPolicy.SameSelection(
                    registrationId,
                    readerId,
                    SelectedBib()?.Id ?? Guid.Empty,
                    SelectedAssignReader());
            if (!stillWaiting)
            {
                if (created.Succeeded && created.Value is { RequestId: var createdId } && createdId != Guid.Empty)
                {
                    await _api.CancelAsync(BaseUrl(), token, createdId, CancellationToken.None);
                }

                return;
            }

            if (!created.Succeeded || created.Value is null || created.Value.RequestId == Guid.Empty)
            {
                ShowFailure(created.Failure);
                if (_watch.Active)
                {
                    _pollTimer.Start();
                }

                return;
            }

            _watch.Replace(created.Value.RequestId);
            ApplyRequest(created.Value);
            _pollTimer.Start();
            AppendLog($"Yêu cầu {previousId} đã hết hạn. Tiếp tục chờ thẻ với yêu cầu {created.Value.RequestId}.");
        }
        finally
        {
            _watch.FinishRenewalAttempt();
        }
    }

    private void PickOfflineAssignment()
    {
        var profiles = new List<(string Path, string Label)>();
        foreach (Choice item in _profiles.Items)
        {
            if (!string.IsNullOrWhiteSpace(item.Key))
            {
                profiles.Add((item.Key, item.ToString()));
            }
        }

        var snapshot = _offlineBibs.LoadCatalog(BaseUrl());
        using var dialog = new OfflineAssignDialog(snapshot, profiles);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Selection is not OfflineAssignPick pick)
        {
            return;
        }

        SelectProfile(pick.ProfilePath);
        var readerId = DraftReaderId();
        var profileEvent = _readerRows
            .FirstOrDefault(item => string.Equals(item.ReaderId, readerId, StringComparison.OrdinalIgnoreCase))
            ?.EventId;
        var rejection = OfflineAssignmentStore.RejectStart(
            AssignmentSessionPolicy.IsScanBusy(_gatewayRunning, CheckpointTimingEnabled),
            _draft is null ? null : GatewayConfigLoader.ReadString(_draft, "Api", "BaseUrl"),
            BaseUrl(),
            profileEvent is Guid eventId && eventId != Guid.Empty ? eventId : null,
            pick.EventId);
        if (rejection is not null || string.IsNullOrWhiteSpace(readerId))
        {
            ShowStatus(rejection ?? "Profile chưa có ReaderId. Hãy ghép đầu đọc trước.", false);
            return;
        }

        var dropped = _assignment.ChooseOffline(pick, readerId);
        _organizerId = pick.OrganizerId;
        AlignCombosToSession();
        ApplyAssignmentChange(dropped);
        ShowStatus($"Đang thao tác offline. {pick.FullName} · BIB {pick.BibNumber} · đầu đọc {readerId}.", true);
        UpdateButtons();
    }

    private async Task ReadOfflineTagAsync()
    {
        var pick = _assignment.Offline;
        if (pick is null || _assignment.Mode != AssignmentMode.Offline)
        {
            return;
        }

        SelectProfile(pick.ProfilePath);
        var readerId = _assignment.ReaderId;
        if (!string.Equals(readerId, DraftReaderId(), StringComparison.OrdinalIgnoreCase))
        {
            ShowStatus("File cấu hình local không khớp đầu đọc đang chọn.", false);
            return;
        }

        var knownEvent = _readerRows
            .FirstOrDefault(item => string.Equals(item.ReaderId, readerId, StringComparison.OrdinalIgnoreCase))
            ?.EventId;
        var rejection = OfflineAssignmentStore.RejectStart(
            AssignmentSessionPolicy.IsScanBusy(_gatewayRunning, CheckpointTimingEnabled),
            _draft is null ? null : GatewayConfigLoader.ReadString(_draft, "Api", "BaseUrl"),
            BaseUrl(),
            knownEvent is Guid eventId && eventId != Guid.Empty ? eventId : null,
            pick.EventId);
        if (rejection is not null || string.IsNullOrWhiteSpace(readerId))
        {
            ShowStatus(rejection ?? "Profile chưa có ReaderId.", false);
            return;
        }

        if (_gatewayRunning && !string.Equals(_sessionReaderId, readerId, StringComparison.OrdinalIgnoreCase))
        {
            ShowStatus("Gateway đang chạy cho đầu đọc khác. Dừng Gateway trước khi gán.", false);
            return;
        }

        if (!_gatewayRunning)
        {
            var started = StartGatewayCore(assignmentWait: true);
            if (!started.Ok)
            {
                ShowStatus(started.Error ?? "Không mở được Gateway.", false);
                return;
            }
        }

        var requestId = _assignment.OpenLocalRead();
        _localAssign.Begin(requestId, pick.RegistrationId, readerId);
        _watch.Begin(pick.EventId, pick.RegistrationId, readerId, requestId);
        ApplyRequest(new ReadRequestItem
        {
            RequestId = requestId,
            RegistrationId = pick.RegistrationId,
            ReaderId = readerId,
            Status = "Reading",
            TagIds = []
        });
        ShowOfflineBanner();
        ShowStatus("Đang chờ thẻ trên máy. Lượt rỗng sẽ đọc tiếp. Chưa lưu ánh xạ.", true);
        await Task.CompletedTask;
    }

    private void ConfirmOfflineAssignment()
    {
        var result = _assignment.ConfirmOffline(_assignments, BaseUrl(), DateTime.UtcNow);
        if (result.Outcome == OfflineAssignmentOutcome.WriteFailed && result.Assignment is null)
        {
            ShowStatus(result.Message, false);
            return;
        }

        _localAssign.End();
        _watch.End();
        _request = null;
        _localRead = null;
        RenderRequest();
        ShowOfflineBanner();
        ShowStatus(result.Message, result.Outcome is OfflineAssignmentOutcome.SavedLocal or OfflineAssignmentOutcome.ServerConfirmed);
        UpdateButtons();
    }

    private void ShowOfflineBanner()
    {
        if (_assignment.Mode != AssignmentMode.Offline || _assignment.Offline is not OfflineAssignPick pick)
        {
            _assignBanner.Text = "Gán online: chọn BIB và đầu đọc đã ghép trên RaceDay.";
            return;
        }

        var saved = _assignments.List(BaseUrl(), pick.OrganizerId, pick.EventId)
            .FirstOrDefault(item => item.RegistrationId == pick.RegistrationId);
        var state = saved?.Status switch
        {
            OfflineAssignmentStatus.ServerConfirmed => "Server đã xác nhận",
            OfflineAssignmentStatus.Conflict => "Xung đột cần xử lý",
            OfflineAssignmentStatus.SavedLocal => "Đã lưu trên máy",
            _ => "Chưa lưu ánh xạ"
        };
        _assignBanner.Text =
            $"Đang thao tác offline. {pick.EventName} · {pick.DistanceName} · {pick.FullName} · BIB {pick.BibNumber} · đầu đọc {_assignment.ReaderId}. {state}. {saved?.ConflictReason}";
    }

    private async Task CancelOpenReadAsync()
    {
        if (_request is null || string.IsNullOrEmpty(_token) || !RfidReadRequestRules.CanCancel(_request.Status))
        {
            return;
        }

        var id = _request.RequestId;
        var token = _token;
        _watch.End();
        await _api.CancelAsync(BaseUrl(), token, id, CancellationToken.None);
    }

    private async Task ConfirmAsync()
    {
        if (_assignment.Mode == AssignmentMode.Offline)
        {
            ConfirmOfflineAssignment();
            return;
        }

        if (_assignment.Mode == AssignmentMode.Online)
        {
            await ConfirmOnlineSessionAsync();
            return;
        }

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

    private async Task ConfirmOnlineSessionAsync()
    {
        if (string.IsNullOrEmpty(_token) || !_assignment.CanConfirm(_request))
        {
            ShowStatus(
                _request is not null
                && RfidReadRequestRules.CanConfirm(_request.Status, _request.TagIds)
                    ? "Yêu cầu đọc không còn khớp BIB hoặc đầu đọc đang chọn."
                    : "Chỉ xác nhận khi yêu cầu đọc được đúng một EPC.",
                false);
            return;
        }

        var requestId = _request!.RequestId;
        var saved = await _assignment.ConfirmOnlineAsync(
            (id, tag, ct) => _api.ConfirmAssignmentAsync(BaseUrl(), _token, id, tag, ct),
            CancellationToken.None);
        if (saved is null || !AssignmentSessionPolicy.IsCurrent(_request?.RequestId, requestId))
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
        if (_localAssign.Current is not null || _assignment.Mode == AssignmentMode.Offline)
        {
            _assignment.Cancel();
            _localAssign.End();
            _watch.End();
            _request = null;
            _localRead = null;
            RenderRequest();
            ShowOfflineBanner();
            ShowStatus("Đã hủy. Chưa lưu ánh xạ.", true);
            UpdateButtons();
            return;
        }

        if (_request is null || string.IsNullOrEmpty(_token))
        {
            return;
        }

        var requestId = _request.RequestId;
        _assignment.Cancel();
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
        _powerNote = null;
        var scope = TryTimingScope(readerId);
        var scanning = plan.Kind == ScanStartKind.LocalSession
            && scope is not null
            && _scan.TryEnable(readerId);
        _timingScope = scanning ? scope : null;
        _timingCapture.Use(_timingScope);
        var message = scanning || plan.Kind == ScanStartKind.ServerOnly
            ? plan.Message
            : "RaceDay đã nhận lệnh bật quét, nhưng Gateway trong ứng dụng đã dừng hoặc đổi đầu đọc. Chưa quét tại máy này.";
        if (plan.Kind == ScanStartKind.LocalSession && scope is null)
        {
            message = "Chưa xác định được giải hoặc checkpoint của đầu đọc. Chưa bật lưu timing trên máy.";
        }
        ShowStatus(message, scanning || (plan.Kind == ScanStartKind.ServerOnly && scope is not null));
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
        if (_staffCovering || _timelineBusy)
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
            if (_staffCovering || !_selection.IsCurrent(generation))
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
            options = OrganizerBackend.ForOrganizerSession(loaded.Options);
            foreach (var line in new LoadedGatewayConfig(loaded.Path, options, loaded.Document).DescribeStartup())
            {
                AppendLog(line);
            }

            foreach (var warning in ReaderIdentityWarnings.Find(loaded.Path, options))
            {
                AppendLog(warning);
            }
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
                    assignmentReport: report => OnAssignmentReport(generation, report),
                    powerReport: report => OnPowerReport(generation, report),
                    offlineTiming: _timingCapture,
                    pollBudget: Ypd202ReaderControlLoop.PollCadence,
                    localAssignment: () => _localAssign.Current,
                    httpHandler: _gatewayHandler);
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
            _watch.End();
            return;
        }

        var cancelWaiting = _watch.Active && !_watch.Holding;
        var open = _request;
        var token = _token;
        _watch.End();
        if (cancelWaiting
            && open is not null
            && !string.IsNullOrEmpty(token)
            && RfidReadRequestRules.CanCancel(open.Status))
        {
            var cancelled = await _api.CancelAsync(BaseUrl(), token, open.RequestId, CancellationToken.None);
            if (cancelled.Succeeded
                && cancelled.Value is not null
                && AssignmentSessionPolicy.IsCurrent(_request?.RequestId, open.RequestId))
            {
                ApplyRequest(cancelled.Value);
            }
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
        _powerNote = null;
        _scan.Close();
        _timingScope = null;
        _timingCapture.Use(null);
        _localAssign.End();
        _liveReaderId = null;
        _liveConnected = false;
        UpdateButtons();
        BindReaders();
        ShowTimingBoard();
    }

    private OfflineTimingScope? TryTimingScope(string readerId)
    {
        if (_organizerId == Guid.Empty || string.IsNullOrWhiteSpace(readerId))
        {
            return null;
        }

        var row = _readerRows.FirstOrDefault(item =>
            string.Equals(item.ReaderId, readerId, StringComparison.OrdinalIgnoreCase));
        var eventId = row?.EventId is Guid readerEvent && readerEvent != Guid.Empty
            ? readerEvent
            : SelectedId(_events);
        var checkpointId = row?.CheckpointId ?? Guid.Empty;
        if (checkpointId == Guid.Empty)
        {
            checkpointId = SelectedId(_checkpoints);
        }

        var distanceId = row?.DistanceId is Guid readerDistance && readerDistance != Guid.Empty
            ? readerDistance
            : SelectedId(_distances);
        if (eventId == Guid.Empty || checkpointId == Guid.Empty || distanceId == Guid.Empty)
        {
            return null;
        }

        return new OfflineTimingScope(BaseUrl(), _organizerId, eventId, distanceId, checkpointId, readerId.Trim());
    }

    private Guid? CurrentCheckpoint(string readerId)
    {
        var row = _readerRows.FirstOrDefault(item =>
            string.Equals(item.ReaderId, readerId, StringComparison.OrdinalIgnoreCase));
        if (row is not null && row.CheckpointId != Guid.Empty)
        {
            return row.CheckpointId;
        }

        if (_timingScope is { } scope
            && string.Equals(scope.ReaderId, readerId, StringComparison.OrdinalIgnoreCase))
        {
            return scope.CheckpointId;
        }

        return null;
    }

    private async Task SyncTimingAsync()
    {
        if (_staffCovering || Interlocked.Exchange(ref _timingSync, 1) == 1)
        {
            return;
        }

        try
        {
            if (!string.IsNullOrEmpty(_token) && _organizerId != Guid.Empty)
            {
                var laps = _timingCapture.Store.List(BaseUrl(), _organizerId);
                foreach (var sample in laps.GroupBy(item => item.EventId).Select(group => group.First()))
                {
                    if (_staffCovering)
                    {
                        return;
                    }

                    OfflineAssignmentTiming.Annotate(
                        _timingCapture.Store,
                        _assignments,
                        new OfflineTimingScope(
                            BaseUrl(),
                            _organizerId,
                            sample.EventId,
                            sample.DistanceId,
                            sample.CheckpointId,
                            sample.ReaderId),
                        DateTime.UtcNow);
                }

                await LookupSavedAssignmentsAsync();
                laps = _timingCapture.Store.List(BaseUrl(), _organizerId);
                foreach (var readerId in laps.Select(item => item.ReaderId).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var checkpoint = CurrentCheckpoint(readerId);
                    if (checkpoint is not Guid current)
                    {
                        continue;
                    }

                    var sample = laps.First(item =>
                        string.Equals(item.ReaderId, readerId, StringComparison.OrdinalIgnoreCase));
                    var scope = new OfflineTimingScope(
                        BaseUrl(),
                        _organizerId,
                        sample.EventId,
                        sample.DistanceId,
                        current,
                        readerId);
                    await OfflineTimingSync.SendAsync(
                        _timingCapture.Store,
                        scope,
                        current,
                        (read, ct) => SendTimingAsync(scope.BaseUrl, read, ct),
                        registrationId => _offlineBibs.FindBibNumber(BaseUrl(), _organizerId, sample.EventId, registrationId),
                        DateTime.UtcNow,
                        CancellationToken.None);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OfflineBibWriteException or InvalidOperationException)
        {
            ShowStatus(GatewayLog.Redact($"Không gửi được timing trên máy. {_timingCapture.Store.Root}. {ex.Message}", ServiceKey()), false);
        }
        finally
        {
            Interlocked.Exchange(ref _timingSync, 0);
            ShowTimingBoard();
        }
    }

    private async Task<TimingReadAck> SendTimingAsync(string baseUrl, TimingRead read, CancellationToken cancellationToken)
    {
        var path = SelectedPath();
        if (path is null || !File.Exists(path))
        {
            throw new HttpRequestException("Chưa có file cấu hình đầu đọc.");
        }

        var options = GatewayConfigLoader.Load(path, AppContext.BaseDirectory, Path.GetDirectoryName(path)!).Options;
        var serviceKey = OrganizerBackend.ServiceKeyForSession(options.BaseUrl, options.ServiceKey);
        if (serviceKey is null
            || !OfflineEnvironmentKey.TryCreate(baseUrl, out var saved)
            || !OfflineEnvironmentKey.TryCreate(OrganizerBackend.BaseUrl, out var official)
            || !string.Equals(saved, official, StringComparison.Ordinal))
        {
            throw new HttpRequestException("Đầu đọc chưa ghép với RaceDay hoặc lượt không thuộc môi trường này.");
        }

        using var sender = new TimingReadSender(OrganizerBackend.BaseUrl, options.TimingReadsPath, serviceKey, _gatewayHandler);
        return await sender.SendAsync(read, cancellationToken);
    }

    private void ShowTimingBoard()
    {
        if (_organizerId == Guid.Empty)
        {
            _timingBoard.Text = "Timing trên máy: đăng nhập để xem và gửi bù các lượt đã lưu. Mở roster không bật quét.";
            return;
        }

        var counts = _timingCapture.Store.Count(BaseUrl(), _organizerId);
        var latest = _timingCapture.Store.List(BaseUrl(), _organizerId)
            .OrderByDescending(item => item.ObservedAtUtc)
            .FirstOrDefault();
        var where = latest is null
            ? "Chưa có lượt."
            : latest.Status == OfflineTimingStatus.ServerConfirmed
                ? $"Lượt mới nhất đã có trên server ({latest.ServerOutcome}).{BibNote(latest)}"
                : $"Lượt mới nhất chỉ trên máy.{BibNote(latest)} {latest.Reason}".Trim();
        _timingBoard.Text =
            $"Trên máy: {counts.OnDisk} · chờ gửi: {counts.Pending} · server đã nhận: {counts.Confirmed} · cần xử lý: {counts.NeedsAttention}. {where}";
    }

    private static string BibNote(OfflineTimingLap lap)
    {
        var bib = string.IsNullOrWhiteSpace(lap.BibNumber) ? "" : $" BIB {lap.BibNumber}.";
        var source = lap.MapSource switch
        {
            "local" => " Nguồn ánh xạ: trên máy.",
            "server" => " Nguồn ánh xạ: server.",
            "conflict" => " Nguồn ánh xạ: xung đột.",
            _ => ""
        };
        return bib + source;
    }

    private async Task SyncSavedAssignmentsAsync()
    {
        if (string.IsNullOrEmpty(_token) || _organizerId == Guid.Empty)
        {
            ShowStatus("Phiên đăng nhập đã hết. Hãy đăng nhập lại.", false);
            return;
        }

        var eventId = SelectedId(_events);
        if (eventId == Guid.Empty)
        {
            ShowStatus("Hãy chọn giải trước khi đồng bộ.", false);
            return;
        }

        var pending = _assignments.List(BaseUrl(), _organizerId, eventId)
            .Count(item => item.Status != OfflineAssignmentStatus.ServerConfirmed);
        if (pending == 0)
        {
            ShowStatus("Không có cặp chờ đồng bộ trên giải đang chọn.", true);
            return;
        }

        var progress = new Progress<OfflineSyncProgress>(step =>
        {
            _hint.Text = $"Đang đồng bộ {step.Index}/{step.Total} · BIB {step.BibNumber}";
        });
        var result = await OfflineAssignmentSync.PushAsync(
            _assignments,
            BaseUrl(),
            _organizerId,
            eventId,
            (row, ct) => _api.SyncAssignmentAsync(BaseUrl(), _token, row.EventId, row.RegistrationId, row.Epc, ct),
            progress,
            CancellationToken.None);
        _hint.Text = result.Message;
        await SyncTimingAsync();
        ShowStatus(result.Message, !result.SessionExpired);
    }

    private void SetOfflinePin()
    {
        if (!TryOnlineAuthority(out var organizerId))
        {
            ShowStatus(OfflineOperatorLock.SetupMessage, false);
            return;
        }

        using var dialog = new OfflinePinSetupDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var saved = _operatorLock.SetPin(BaseUrl(), organizerId, dialog.Pin, dialog.ConfirmPin);
        ShowStatus(saved.Message, saved.Succeeded);
    }

    private Task ExportScansAsync()
    {
        if (!TryExportAuthority(out var authority))
        {
            var gate = _operatorLock.Inspect(BaseUrl());
            if (gate.Gate != OfflineOperatorGate.ReadyForPin)
            {
                ShowStatus(gate.Message, false);
                return Task.CompletedTask;
            }

            using var pinDialog = new OfflinePinEntryDialog();
            if (pinDialog.ShowDialog(this) != DialogResult.OK)
            {
                return Task.CompletedTask;
            }

            if (!_operatorLock.TryUnlock(BaseUrl(), pinDialog.Pin, out var unlocked, out var unlockMessage)
                || !OfflineEnvironmentKey.TryCreate(BaseUrl(), out var unlockedKey))
            {
                ShowStatus(string.IsNullOrEmpty(unlockMessage) ? OfflineOperatorLock.WrongPinMessage : unlockMessage, false);
                return Task.CompletedTask;
            }

            _unlockedOrganizerId = unlocked;
            _unlockedEnvironmentKey = unlockedKey;
            if (!TryExportAuthority(out authority))
            {
                ShowStatus(OfflineOperatorLock.SetupMessage, false);
                return Task.CompletedTask;
            }
        }

        IReadOnlyList<OfflineExportChoice> choices;
        try
        {
            choices = OfflineTimingExport.Choices(BaseUrl(), authority, _offlineBibs, _timingCapture.Store);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"Không đọc được lượt quét trên máy. {_timingCapture.Store.Root}. {ex.Message}", false);
            return Task.CompletedTask;
        }

        if (choices.Count == 0)
        {
            ShowStatus(OfflineTimingExport.EmptyMessage, false);
            return Task.CompletedTask;
        }

        using var dialog = new OfflineExportEventDialog(choices, SelectedId(_events));
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Selection is not OfflineExportChoice choice)
        {
            return Task.CompletedTask;
        }

        if (!TryExportAuthority(out var current) || current.OrganizerId != authority.OrganizerId)
        {
            ShowStatus(OfflineTimingExport.OutsideSessionMessage, false);
            return Task.CompletedTask;
        }

        var exported = OfflineTimingExport.Write(
            _timingCapture.Store,
            _offlineBibs,
            _assignments,
            BaseUrl(),
            current,
            choice.OrganizerId,
            choice.EventId,
            choice.Name,
            DateTime.UtcNow);
        ShowStatus(exported.Message, exported.Succeeded);
        return Task.CompletedTask;
    }

    private bool TryOnlineAuthority(out Guid organizerId)
    {
        organizerId = Guid.Empty;
        if (string.IsNullOrEmpty(_token)
            || _authenticatedOrganizerId == Guid.Empty
            || !OfflineEnvironmentKey.TryCreate(BaseUrl(), out var key)
            || !string.Equals(key, _authenticatedEnvironmentKey, StringComparison.Ordinal))
        {
            return false;
        }

        organizerId = _authenticatedOrganizerId;
        return true;
    }

    private bool TryExportAuthority(out OfflineExportAuthority authority)
    {
        if (TryOnlineAuthority(out var online))
        {
            authority = new OfflineExportAuthority(online);
            return true;
        }

        if (_unlockedOrganizerId != Guid.Empty
            && OfflineEnvironmentKey.TryCreate(BaseUrl(), out var key)
            && string.Equals(key, _unlockedEnvironmentKey, StringComparison.Ordinal))
        {
            authority = new OfflineExportAuthority(_unlockedOrganizerId);
            return true;
        }

        authority = new OfflineExportAuthority(Guid.Empty);
        return false;
    }

    private async Task LookupSavedAssignmentsAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            return;
        }

        var now = DateTime.UtcNow;
        foreach (var row in _assignments.List(BaseUrl(), _organizerId))
        {
            if (row.Status == OfflineAssignmentStatus.ServerConfirmed)
            {
                continue;
            }

            if (row.LastLookupUtc is DateTime seen && now - seen < TimeSpan.FromSeconds(30))
            {
                continue;
            }

            var found = await _api.LookupAssignmentAsync(BaseUrl(), _token, row.EventId, row.RegistrationId, CancellationToken.None);
            if (!found.Succeeded)
            {
                return;
            }

            _assignments.NoteLookup(
                BaseUrl(),
                _organizerId,
                row.EventId,
                row.RegistrationId,
                found.Value?.TagId,
                found.Value is not null,
                now);
        }
    }

    private void OnAssignmentReport(int generation, AssignmentReadReport report)
    {
        Post(() =>
        {
            if (generation != Volatile.Read(ref _linkGeneration))
            {
                return;
            }

            if (_assignment.Mode == AssignmentMode.Offline)
            {
                if (!_assignment.Matches(report))
                {
                    return;
                }

                _localRead = report;
                if (report.State == AssignmentReadState.Held && !string.IsNullOrWhiteSpace(report.HeldEpc))
                {
                    _assignment.NoteHeld(report.HeldEpc);
                    _request = new ReadRequestItem
                    {
                        RequestId = report.RequestId,
                        RegistrationId = _assignment.RegistrationId,
                        ReaderId = _assignment.ReaderId,
                        Status = "Observed",
                        TagIds = [report.HeldEpc]
                    };
                    _watch.NoteHeld(report.RequestId);
                }

                RenderRequest();
                UpdateButtons();
                return;
            }

            if (_assignment.Mode == AssignmentMode.Online && !_assignment.Matches(report))
            {
                return;
            }

            if (!AssignmentSessionPolicy.IsCurrent(_request?.RequestId, report.RequestId))
            {
                return;
            }

            _localRead = report;
            if (report.State == AssignmentReadState.Held && report.EpcCount == 1)
            {
                _watch.NoteHeld(report.RequestId);
                if (_assignment.Mode == AssignmentMode.Online && !string.IsNullOrWhiteSpace(report.HeldEpc))
                {
                    _assignment.NoteHeld(report.HeldEpc);
                }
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
        _epc.Text = DescribeEpc(tags);
        _hint.Text = RfidReadRequestRules.Describe(_request.Status, local);
    }

    private string DescribeEpc(IReadOnlyList<string> tags)
    {
        if (_assignment.Mode != AssignmentMode.None && !SessionOwnsRequest())
        {
            return "EPC: —";
        }

        if (tags.Count == 0)
        {
            return "EPC: —";
        }

        if (tags.Count == 1 && AssignBib() is string bib)
        {
            return $"BIB {bib} · EPC: {tags[0]}";
        }

        return "EPC: " + string.Join(", ", tags);
    }

    private bool SessionOwnsRequest() =>
        _request is not null
        && _assignment.RequestId == _request.RequestId
        && _request.RegistrationId == _assignment.RegistrationId
        && string.Equals(_request.ReaderId?.Trim(), _assignment.ReaderId, StringComparison.OrdinalIgnoreCase);

    private string? AssignBib()
    {
        if (_assignment.Mode != AssignmentMode.None && !string.IsNullOrWhiteSpace(_assignment.BibNumber))
        {
            return _assignment.BibNumber.Trim();
        }

        var selected = SelectedBib();
        return selected is null || string.IsNullOrWhiteSpace(selected.Key) ? null : selected.Key.Trim();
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
        if (RfidReadRequestRules.CanConfirm(request.Status, request.TagIds))
        {
            _watch.NoteHeld(request.RequestId);
            if (_assignment.Mode != AssignmentMode.None && SessionOwnsRequest())
            {
                _assignment.NoteHeld(request.TagIds![0]);
            }
        }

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
        _assignment.Cancel();
        _localAssign.End();
        _watch.End();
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
        var directory = _profileDirectory;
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

        _gatewayUrl.Text = GatewayConfigEditor.DescribeNextRunUrl(OrganizerBackend.BaseUrl);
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
        var keep = _assignment.Mode == AssignmentMode.None ? previous : _assignment.ReaderId;
        _suppress++;
        try
        {
            BindChoices(_assignReaders, choices);
            if (!string.IsNullOrWhiteSpace(keep))
            {
                SelectKey(_assignReaders, keep);
            }
        }
        finally
        {
            _suppress--;
        }
    }

    private async Task DownloadBibsAsync()
    {
        if (string.IsNullOrEmpty(_token))
        {
            ShowStatus("Cần đăng nhập trước khi tải danh sách BIB.", false);
            return;
        }

        if (_organizerId == Guid.Empty)
        {
            ShowStatus("Phiên đăng nhập không có mã người tổ chức. Chưa ghi file.", false);
            return;
        }

        var eventId = SelectedId(_events);
        var distanceId = SelectedId(_distances);
        if (eventId == Guid.Empty || distanceId == Guid.Empty)
        {
            ShowStatus("Chọn giải và cự ly trước khi tải danh sách BIB.", false);
            return;
        }

        var scope = new OfflineDownloadScope(
            BaseUrl(),
            _organizerId,
            eventId,
            SelectedEventName(eventId),
            SelectedEventDate(eventId),
            distanceId,
            SelectedDistanceName(distanceId));
        var generation = _selection.Current;
        var token = _token;
        using var download = new CancellationTokenSource();
        _downloadCts = download;
        UpdateButtons();
        try
        {
            var result = await OfflineBibDownload.RunAsync(
                _offlineBibs,
                scope,
                (id, ct) => _api.ListRegistrationsAsync(scope.BaseUrl, token, id, ct),
                () => _selection.IsCurrent(generation)
                    && SelectedId(_events) == scope.EventId
                    && SelectedId(_distances) == scope.DistanceId,
                download.Token);
            if (result.FailureKind == OrganizerFailureKind.SessionExpired)
            {
                SignOut(clearMessage: false);
            }

            if (result.Status == OfflineBibDownloadStatus.Saved && result.AppliesToCurrentSelection)
            {
                ShowSavedRosterForSelection();
            }

            ShowStatus(result.Message, result.Status == OfflineBibDownloadStatus.Saved);
        }
        finally
        {
            if (ReferenceEquals(_downloadCts, download))
            {
                _downloadCts = null;
            }
        }
    }

    private void ShowSavedBibs()
    {
        try
        {
            var snapshot = _offlineBibs.LoadCatalog(BaseUrl());
            using var dialog = new SavedBibListDialog(snapshot);
            dialog.ShowDialog(this);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"Không đọc được danh sách BIB trên máy. {_offlineBibs.Root}. {ex.Message}", false);
        }
    }

    private void ShowSavedRosterForSelection()
    {
        var eventId = SelectedId(_events);
        var distanceId = SelectedId(_distances);
        if (eventId == Guid.Empty || distanceId == Guid.Empty || _organizerId == Guid.Empty)
        {
            if (eventId == Guid.Empty || distanceId == Guid.Empty)
            {
                ShowLocalRosterHint("Chọn giải và cự ly để tải, hoặc bấm «Mở danh sách BIB đã lưu».");
            }

            return;
        }

        var opened = _offlineBibs.Open(BaseUrl(), _organizerId, eventId, distanceId);
        if (!opened.Ok || opened.Roster is null)
        {
            ShowLocalRosterHint("Danh sách BIB trên máy: chưa có bản lưu cho giải và cự ly đang chọn.");
            return;
        }

        var count = opened.Roster.Registrations.Count;
        var lead = count == 0 ? "Đã tải thành công 0 BIB" : $"Đã lưu {count} BIB";
        ShowLocalRosterHint(
            $"{lead} trên máy này. {opened.Roster.EventName} · {opened.Roster.DistanceName}. Lúc {OfflineBibClock.FormatVietnam(opened.Roster.DownloadedAtUtc)}.");
    }

    private void ShowLocalRosterHint(string text) => _savedRoster.Text = text;

    private string SelectedEventName(Guid eventId)
    {
        var row = _eventRows.FirstOrDefault(item => item.Id == eventId);
        if (!string.IsNullOrWhiteSpace(row?.Name))
        {
            return row.Name.Trim();
        }

        return _events.SelectedItem?.ToString() ?? eventId.ToString("D");
    }

    private string? SelectedEventDate(Guid eventId)
    {
        var row = _eventRows.FirstOrDefault(item => item.Id == eventId);
        return string.IsNullOrWhiteSpace(row?.Date) ? null : row.Date.Trim();
    }

    private string SelectedDistanceName(Guid distanceId)
    {
        var row = _distanceRows.FirstOrDefault(item => item.Id == distanceId);
        if (!string.IsNullOrWhiteSpace(row?.Name))
        {
            return row.Name.Trim();
        }

        return _distances.SelectedItem?.ToString() ?? distanceId.ToString("D");
    }

    private void BindBibs()
    {
        var distanceId = SelectedId(_distances);
        var previous = SelectedBib()?.Id ?? Guid.Empty;
        var choices = _registrations
            .Where(row => BibRosterRules.IsSelectable(row, distanceId))
            .OrderBy(row => row.BibNumber, StringComparer.OrdinalIgnoreCase)
            .Select(row => new Choice(row.Id, row.BibNumber!.Trim(), BibLabel(row)))
            .ToList();
        var selectId = _assignment.Mode == AssignmentMode.None ? previous : _assignment.RegistrationId;
        BindChoices(_bibs, choices, selectId);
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
        _eventRows = [];
        _distanceRows = [];
        _readerRows = [];
        _checkpointRows = [];
        ShowLocalRosterHint("Danh sách BIB trên máy: bấm «Mở danh sách BIB đã lưu» để xem bản đã tải. Không cần mạng.");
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
        _setOfflinePin.Enabled = loggedIn && !busy && _authenticatedOrganizerId != Guid.Empty;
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
        var offlineReady = _assignment.Mode == AssignmentMode.Offline
            && _localAssign.Current is null
            && _assignment.HasReadTarget;
        var localRead = _assignment.Mode == AssignmentMode.Offline && _localAssign.Current is not null;
        var onlineReady = _assignment.Mode == AssignmentMode.Online
            ? _assignment.HasReadTarget
            : SelectedBib() is not null && SelectedAssignReader() is not null;
        _bibs.Enabled = loggedIn && !busy && !openRequest;
        _assignReaders.Enabled = loggedIn && !busy && !openRequest;
        _pickOfflineBib.Enabled = !busy && !localRead;
        _read.Enabled = !busy && !scanBusy && !openRequest && ((loggedIn && onlineReady) || offlineReady);
        _confirm.Enabled = !busy && (
            (_assignment.Mode == AssignmentMode.Online && loggedIn && _assignment.CanConfirm(_request))
            || (_assignment.Mode == AssignmentMode.Offline && _assignment.CanConfirm(_request))
            || (_assignment.Mode == AssignmentMode.None && loggedIn && CanConfirmCurrent()));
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
            _request?.Status,
            CheckpointTimingEnabled ? _powerNote : null);
        _assignGateway.Text = gatewayText;
        _gatewayState.Text = gatewayText;
        _cancelRead.Enabled = !busy && ((loggedIn && RfidReadRequestRules.CanCancel(_request?.Status)) || localRead);
        _retry.Enabled = loggedIn && !busy && RfidReadRequestRules.CanRetry(_request?.Status, LocalRead());
        _syncAssignments.Enabled = loggedIn && !busy && SelectedId(_events) != Guid.Empty;
        _startGateway.Enabled = !busy && !_gatewayRunning;
        _stopGateway.Enabled = _gatewayRunning;
        _startScan.Enabled = loggedIn && !busy;
        _reloadTimeline.Enabled = loggedIn && !busy;
        _exportScans.Enabled = !busy && GatewayConfigRules.IsValidBaseUrl(BaseUrl());
        _downloadBibs.Enabled = loggedIn
            && !busy
            && SelectedId(_events) != Guid.Empty
            && SelectedId(_distances) != Guid.Empty;
        _openSavedBibs.Enabled = !busy;
        _cancelDownload.Enabled = _downloadCts is not null;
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

    private void OnAssignmentSelectionChanged(bool bibChanged)
    {
        if (_suppress > 0)
        {
            return;
        }

        if (bibChanged)
        {
            var bib = SelectedBib();
            if (bib is null)
            {
                return;
            }

            ApplyAssignmentChange(_assignment.ChooseOnline(bib.Id, bib.Key, SelectedAssignReader()));
            return;
        }

        ApplyAssignmentChange(_assignment.SetReader(SelectedAssignReader()));
    }

    private void ApplyAssignmentChange(OpenAssignmentRequest? dropped)
    {
        if (dropped is { } open)
        {
            _localAssign.End();
            _watch.End();
            _pollTimer.Stop();
            if (_request?.RequestId == open.RequestId)
            {
                _request = null;
                _localRead = null;
                if (open.Online && !string.IsNullOrEmpty(_token))
                {
                    var token = _token;
                    var id = open.RequestId;
                    _ = _api.CancelAsync(BaseUrl(), token, id, CancellationToken.None);
                }
            }
        }

        ShowOfflineBanner();
        RenderRequest();
        UpdateButtons();
    }

    private void AlignCombosToSession()
    {
        _suppress++;
        try
        {
            if (_assignment.RegistrationId == Guid.Empty)
            {
                _bibs.SelectedIndex = -1;
            }
            else
            {
                SelectId(_bibs, _assignment.RegistrationId);
                if (SelectedBib()?.Id != _assignment.RegistrationId)
                {
                    _bibs.SelectedIndex = -1;
                }
            }

            if (!string.IsNullOrWhiteSpace(_assignment.ReaderId))
            {
                SelectKey(_assignReaders, _assignment.ReaderId);
            }
        }
        finally
        {
            _suppress--;
        }
    }

    private void OnPowerReport(int generation, CheckpointPowerReport report)
    {
        Post(() =>
        {
            if (generation != Volatile.Read(ref _linkGeneration))
            {
                return;
            }

            _powerNote = report.Display;
            AppendLog(report.Verified
                ? "Công suất checkpoint đã đọc lại đúng 23 dBm."
                : "Công suất checkpoint: " + (report.Display ?? "không đọc được."));
            UpdateButtons();
        });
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

    private string BaseUrl() => OrganizerBackend.BaseUrl;

    private string? ServiceKey() =>
        _draft is null
            ? null
            : OrganizerBackend.ServiceKeyForSession(
                GatewayConfigLoader.ReadString(_draft, "Api", "BaseUrl"),
                GatewayConfigLoader.ReadString(_draft, "Api", "ServiceKey"));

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

    internal sealed class Choice(Guid id, string key, string text)
    {
        public Guid Id { get; } = id;
        public string Key { get; } = key;
        public override string ToString() => text;
    }
}
