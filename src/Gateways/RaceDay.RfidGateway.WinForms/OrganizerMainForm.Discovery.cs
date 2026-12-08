using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.WinForms;

public sealed partial class OrganizerMainForm
{
    private void CreateProfile()
    {
        if (_gatewayRunning)
        {
            ShowStatus("Gateway đang chạy. Dừng Gateway trước khi tạo cấu hình.", false);
            return;
        }

        var entered = ProfileNameDialog.Ask(this);
        var result = OrganizerProfileFactory.TryCreateFromEntry(
            OrganizerUiPreferences.ProfileDirectory,
            entered,
            cancelled: entered is null);
        if (!result.Created || result.Path is null)
        {
            ShowStatus(result.Message, false);
            return;
        }

        BindProfiles(result.Path);
        _probeOk = null;
        _probedReaderId = null;
        _readerLink.Text = "Đầu đọc: Chưa ghép";
        BindReaders();
        SavePreferences();
        ShowStatus("Đã tạo cấu hình. Chưa ghép. Hãy nhập hoặc tìm IP, rồi bấm Lưu IP/cổng và ghép đầu đọc.", true);
    }

    private void EditProfile()
    {
        if (_gatewayRunning)
        {
            ShowStatus("Gateway đang chạy. Dừng Gateway trước khi sửa cấu hình.", false);
            return;
        }

        var path = RequireProfilePath();
        if (path is null)
        {
            return;
        }

        if (!File.Exists(path))
        {
            ShowStatus("File cấu hình chưa có. Hãy tạo cấu hình trước khi sửa.", false);
            return;
        }

        GatewayConfigEditSession session;
        try
        {
            session = GatewayConfigEditor.Open(path);
        }
        catch (InvalidOperationException ex)
        {
            ShowStatus(ex.Message, false);
            return;
        }

        var input = ConfigEditDialog.Ask(this, session);
        var result = GatewayConfigEditor.TryApplyFromEntry(
            session,
            input?.BaseUrl,
            input?.Host,
            input?.PortText,
            cancelled: input is null,
            urlChangeAccepted: input?.UrlChangeAccepted ?? false);
        if (!result.Saved)
        {
            ShowStatus(result.Message, false);
            return;
        }

        _probeOk = null;
        _probedReaderId = null;
        _readerLink.Text = "Đầu đọc: Chưa kiểm tra";
        LoadDraftIntoFields();
        BindReaders();
        ShowStatus(result.Message, true);
    }

    private async Task FindReaderAsync()
    {
        if (!ReaderDiscoveryGate.OffersSearch(_modeAp.Checked))
        {
            ShowStatus("Chế độ STA giữ cách nhập IP và cổng thủ công.", false);
            return;
        }

        if (!ReaderDiscoveryGate.CanStart(_gatewayRunning, probeInProgress: false))
        {
            ShowStatus("Dừng Gateway trước khi tìm đầu đọc.", false);
            return;
        }

        if (_adapters.SelectedItem is not AdapterChoice selected)
        {
            ShowStatus("Chọn adapter Wi-Fi của đầu đọc, hoặc nhập IP thủ công.", false);
            return;
        }

        if (!ReaderApPort.TryResolve(_port.Text, out var port, out var portError))
        {
            ShowStatus(portError ?? "Cổng không hợp lệ.", false);
            return;
        }

        var generation = Interlocked.Increment(ref _discoverGeneration);
        var probeCts = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _discoverCts, probeCts);
        try
        {
            previous?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
        ShowStatus("Đang thử một kết nối TCP tới gateway của adapter đã chọn…", true);
        try
        {
            var attempt = await ReaderApDiscovery.ProbeSelectedAsync(
                selected.Adapter,
                port,
                ReaderApProbe.DefaultTimeout,
                probeCts.Token);
            if (!StillCurrent(generation))
            {
                return;
            }

            if (attempt.NeedsManual)
            {
                ShowStatus(attempt.Candidate.Message, false);
                return;
            }

            var result = attempt.Result;
            if (!result.TcpOpen || result.Cancelled)
            {
                if (!result.Cancelled)
                {
                    ShowStatus(result.Message, false);
                }

                return;
            }

            _probeOk = null;
            _probedReaderId = null;
            _readerLink.Text = "Đầu đọc: " + ReaderDiscoveryGate.TcpOpenMessage;
            BindReaders();
            ShowStatus(ReaderDiscoveryGate.TcpOpenMessage, true);
            var confirm = MessageBox.Show(
                this,
                $"TCP kết nối được tới {attempt.Candidate.Gateway}:{port}, chưa xác minh thiết bị. Dùng địa chỉ này?",
                "Tìm đầu đọc",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            var apply = StillCurrent(generation);
            var decision = ReaderDiscoveryGate.Decide(
                _host.Text,
                attempt.Candidate.Gateway?.ToString() ?? "",
                result.TcpOpen,
                result.Cancelled,
                confirmed: confirm == DialogResult.Yes,
                apply);
            if (!apply)
            {
                _readerLink.Text = "Đầu đọc: Chưa kiểm tra";
                BindReaders();
                return;
            }

            if (!decision.UpdateHost)
            {
                ShowStatus("Giữ IP đang nhập. Thiết bị chưa được xác minh.", true);
                return;
            }

            _host.Text = decision.Host;
            ShowStatus("Đã điền IP. Bấm Lưu IP/cổng để ghi file. Thiết bị chưa được xác minh.", true);
        }
        finally
        {
            if (ReferenceEquals(Volatile.Read(ref _discoverCts), probeCts))
            {
                Interlocked.CompareExchange(ref _discoverCts, null, probeCts);
            }

            probeCts.Dispose();
        }
    }

    private void OnNetworkModeChanged()
    {
        if (_suppress > 0)
        {
            return;
        }

        InvalidateDiscovery();
        ApplyNetworkMode();
    }

    private void OnAdapterChanged()
    {
        if (_suppress > 0)
        {
            return;
        }

        InvalidateDiscovery();
        ShowAdapterDetail();
    }

    private void ApplyNetworkMode()
    {
        var accessPoint = _modeAp.Checked;
        _adapterLabel.Visible = accessPoint;
        _adapters.Visible = accessPoint;
        _refreshAdapters.Visible = accessPoint;
        _adapterDetail.Visible = accessPoint;
        _findReader.Visible = accessPoint;
        _apHint.Visible = accessPoint;
        if (!accessPoint)
        {
            InvalidateDiscovery();
        }

        ShowAdapterDetail();
        UpdateButtons();
    }

    private void ReloadAdapters()
    {
        var selectedId = (_adapters.SelectedItem as AdapterChoice)?.Adapter.Id;
        var adapters = NetworkAdapterCatalog.ListActive();
        AdapterChoice? match = null;
        _suppress++;
        try
        {
            _adapters.Items.Clear();
            foreach (var adapter in adapters)
            {
                var choice = new AdapterChoice(adapter);
                _adapters.Items.Add(choice);
                if (selectedId is not null && string.Equals(adapter.Id, selectedId, StringComparison.Ordinal))
                {
                    match = choice;
                }
            }

            if (match is not null)
            {
                _adapters.SelectedItem = match;
            }
        }
        finally
        {
            _suppress--;
        }

        if (selectedId is not null && match is null)
        {
            InvalidateDiscovery();
        }

        ShowAdapterDetail();
    }

    private void ShowAdapterDetail()
    {
        if (!_modeAp.Checked)
        {
            return;
        }

        _adapterDetail.Text = _adapters.SelectedItem is AdapterChoice choice
            ? NetworkAdapterCatalog.Describe(choice.Adapter)
            : "Chưa chọn adapter.";
    }

    private void InvalidateDiscovery()
    {
        Interlocked.Increment(ref _discoverGeneration);
        try
        {
            _discoverCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private bool StillCurrent(int generation) =>
        ReaderDiscoveryGate.ShouldApply(generation, Volatile.Read(ref _discoverGeneration), _discoveryClosed || IsDisposed);

    private sealed class AdapterChoice
    {
        public AdapterChoice(NetworkAdapterSnapshot adapter) => Adapter = adapter;

        public NetworkAdapterSnapshot Adapter { get; }

        public override string ToString() => NetworkAdapterCatalog.Describe(Adapter);
    }
}
