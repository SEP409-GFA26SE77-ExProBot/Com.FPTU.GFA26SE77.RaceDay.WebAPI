using RaceDay.RfidGateway.Organizer;

namespace RaceDay.RfidGateway.WinForms;

internal sealed class OfflineAssignDialog : Form
{
    private readonly ComboBox _events = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _distances = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _profiles = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ListView _bibs = new() { View = View.Details, FullRowSelect = true, GridLines = true, Dock = DockStyle.Fill };
    private readonly Label _banner = new() { AutoSize = true, MaximumSize = new Size(720, 0) };

    public OfflineAssignDialog(OfflineCatalogSnapshot snapshot, IReadOnlyList<(string Path, string Label)> profiles)
    {
        Text = "Gán EPC từ danh sách đã lưu";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(760, 520);
        Font = new Font("Segoe UI", 10f);
        _bibs.Columns.Add("BIB", 120);
        _bibs.Columns.Add("Họ tên", 360);
        _banner.Text = "Đang chọn dữ liệu trên máy. Thao tác này không gọi WebAPI và không bật quét checkpoint.";
        foreach (var profile in profiles)
        {
            _profiles.Items.Add(new ProfileChoice(profile.Path, profile.Label));
        }

        if (_profiles.Items.Count > 0)
        {
            _profiles.SelectedIndex = 0;
        }

        foreach (var item in snapshot.Events)
        {
            _events.Items.Add(item);
        }

        _events.DisplayMember = "Label";
        _distances.DisplayMember = "Name";
        _events.SelectedIndexChanged += (_, _) => BindDistances();
        _distances.SelectedIndexChanged += (_, _) => ShowBibs();
        if (_events.Items.Count > 0)
        {
            _events.SelectedIndex = 0;
        }

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < 5; row++)
        {
            layout.RowStyles.Add(new RowStyle(row == 3 ? SizeType.Percent : SizeType.AutoSize, row == 3 ? 100 : 0));
        }

        layout.Controls.Add(Label("Giải"), 0, 0);
        layout.Controls.Add(_events, 1, 0);
        layout.Controls.Add(Label("Cự ly"), 0, 1);
        layout.Controls.Add(_distances, 1, 1);
        layout.Controls.Add(Label("Profile đầu đọc"), 0, 2);
        layout.Controls.Add(_profiles, 1, 2);
        layout.Controls.Add(_bibs, 0, 3);
        layout.SetColumnSpan(_bibs, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        var ok = new Button { Text = "Dùng BIB này", AutoSize = true };
        var cancel = new Button { Text = "Đóng", AutoSize = true, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            if (Selection is null)
            {
                _banner.Text = "Chọn giải, cự ly, BIB và profile đầu đọc trên máy.";
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        var bottom = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill };
        bottom.Controls.Add(_banner);
        bottom.Controls.Add(buttons);
        layout.Controls.Add(bottom, 0, 4);
        layout.SetColumnSpan(bottom, 2);
        Controls.Add(layout);
        CancelButton = cancel;
    }

    public OfflineAssignPick? Selection
    {
        get
        {
            if (_events.SelectedItem is not SavedEventEntry race
                || _distances.SelectedItem is not SavedDistanceEntry distance
                || _bibs.SelectedItems.Count == 0
                || _bibs.SelectedItems[0].Tag is not OfflineBibRegistration row
                || _profiles.SelectedItem is not ProfileChoice profile)
            {
                return null;
            }

            return new OfflineAssignPick(
                race.OrganizerId,
                race.EventId,
                race.Name,
                distance.DistanceId,
                distance.Name,
                row.RegistrationId,
                row.BibNumber,
                row.FullName,
                profile.Path);
        }
    }

    private void BindDistances()
    {
        _distances.Items.Clear();
        _bibs.Items.Clear();
        if (_events.SelectedItem is not SavedEventEntry race)
        {
            return;
        }

        foreach (var distance in race.Distances)
        {
            _distances.Items.Add(distance);
        }

        if (_distances.Items.Count > 0)
        {
            _distances.SelectedIndex = 0;
        }
    }

    private void ShowBibs()
    {
        _bibs.Items.Clear();
        if (_distances.SelectedItem is not SavedDistanceEntry distance)
        {
            return;
        }

        foreach (var row in distance.Registrations)
        {
            var item = new ListViewItem(row.BibNumber);
            item.SubItems.Add(row.FullName);
            item.Tag = row;
            _bibs.Items.Add(item);
        }
    }

    private static Label Label(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

    private sealed class ProfileChoice(string path, string label)
    {
        public string Path { get; } = path;
        public override string ToString() => label;
    }
}
