using RaceDay.RfidGateway.Organizer;

namespace RaceDay.RfidGateway.WinForms;

/// <summary>
/// Chỉ đọc file dưới offline\. Không giữ token và không gọi WebAPI.
/// </summary>
internal sealed class SavedBibListDialog : Form
{
    private readonly ComboBox _events = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _distances = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ListView _bibs = new()
    {
        View = View.Details,
        FullRowSelect = true,
        GridLines = true,
        Dock = DockStyle.Fill
    };
    private readonly Label _banner = new() { AutoSize = true, MaximumSize = new Size(760, 0) };
    private readonly Label _epc = new() { AutoSize = true, MaximumSize = new Size(760, 0), Text = "Chưa có thông tin EPC trên máy này." };
    private readonly Label _issues = new() { AutoSize = true, MaximumSize = new Size(760, 0) };

    public SavedBibListDialog(OfflineCatalogSnapshot snapshot)
    {
        Text = "Danh sách BIB đã lưu trên máy";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(640, 420);
        ClientSize = new Size(760, 520);
        Font = new Font("Segoe UI", 10f);

        _bibs.Columns.Add("BIB", 120);
        _bibs.Columns.Add("Họ tên", 360);
        _bibs.Columns.Add("Trạng thái", 140);
        _banner.Text = snapshot.Events.Count == 0
            ? snapshot.Message
            : "Chọn giải và cự ly đã lưu trên máy này.";
        var path = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(760, 0),
            Text = "Thư mục: " + snapshot.EnvironmentDirectory
        };
        if (snapshot.UnreadablePaths.Count > 0)
        {
            _issues.Text = "Một số file không được tính là bản tải thành công:" + Environment.NewLine
                + string.Join(Environment.NewLine, snapshot.UnreadablePaths.Take(6));
        }

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12), RowCount = 6 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(Mk("Giải"), 0, 0);
        layout.Controls.Add(_events, 1, 0);
        layout.Controls.Add(Mk("Cự ly"), 0, 1);
        layout.Controls.Add(_distances, 1, 1);
        layout.Controls.Add(_banner, 0, 2);
        layout.SetColumnSpan(_banner, 2);
        layout.Controls.Add(_bibs, 0, 3);
        layout.SetColumnSpan(_bibs, 2);
        var notes = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill };
        notes.Controls.Add(_epc);
        notes.Controls.Add(path);
        if (snapshot.UnreadablePaths.Count > 0)
        {
            notes.Controls.Add(_issues);
        }

        layout.Controls.Add(notes, 0, 4);
        layout.SetColumnSpan(notes, 2);
        var close = new Button { Text = "Đóng", AutoSize = true, DialogResult = DialogResult.OK };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.Add(close);
        layout.Controls.Add(buttons, 0, 5);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        AcceptButton = close;
        CancelButton = close;

        foreach (var item in snapshot.Events)
        {
            _events.Items.Add(item);
        }

        _events.DisplayMember = "Label";
        _distances.DisplayMember = "Name";
        _events.SelectedIndexChanged += (_, _) => BindDistances();
        _distances.SelectedIndexChanged += (_, _) => ShowDistance();
        if (_events.Items.Count > 0)
        {
            _events.SelectedIndex = 0;
        }
        else
        {
            _events.Enabled = false;
            _distances.Enabled = false;
            _epc.Text = "Chưa có thông tin EPC trên máy này.";
        }
    }

    private void BindDistances()
    {
        _distances.Items.Clear();
        _bibs.Items.Clear();
        if (_events.SelectedItem is not SavedEventEntry entry)
        {
            return;
        }

        foreach (var distance in entry.Distances)
        {
            _distances.Items.Add(distance);
        }

        if (_distances.Items.Count > 0)
        {
            _distances.SelectedIndex = 0;
        }
    }

    private void ShowDistance()
    {
        _bibs.Items.Clear();
        if (_distances.SelectedItem is not SavedDistanceEntry distance)
        {
            _banner.Text = "Chọn cự ly đã lưu trên máy này.";
            return;
        }

        foreach (var row in distance.Registrations)
        {
            var item = new ListViewItem(row.BibNumber);
            item.SubItems.Add(row.FullName);
            item.SubItems.Add(row.Status);
            _bibs.Items.Add(item);
        }

        var lead = distance.BibCount == 0
            ? "Đã tải thành công 0 BIB"
            : $"{distance.BibCount} BIB";
        _banner.Text = $"Đây là dữ liệu trên máy này. {lead}. Tải lúc {OfflineBibClock.FormatVietnam(distance.DownloadedAtUtc)}. Mở danh sách này không đăng nhập và không gọi API.";
        _epc.Text = "Chưa có thông tin EPC trên máy này.";
    }

    private static Label Mk(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 8, 8, 0)
    };
}
