using RaceDay.RfidGateway.Organizer;

namespace RaceDay.RfidGateway.WinForms;

/// <summary>Chọn giải đã có trên máy. Không gọi WebAPI.</summary>
internal sealed class OfflineExportEventDialog : Form
{
    private readonly ComboBox _events = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly List<OfflineExportChoice> _choices;

    public OfflineExportEventDialog(IReadOnlyList<OfflineExportChoice> choices, Guid preferredEventId)
    {
        _choices = choices.ToList();
        Text = "Xuất CSV lượt quét";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(560, 180);
        Font = new Font("Segoe UI", 10f);

        var note = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(520, 0),
            Text = "File chỉ gồm dữ liệu đã lưu trên máy này. Trong Excel, nhập từ CSV và đặt cột BIB là Text để giữ số 0 đầu, ví dụ 0021."
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12), RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Giải", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 8, 0) }, 0, 0);
        layout.Controls.Add(_events, 1, 0);
        layout.Controls.Add(note, 0, 1);
        layout.SetColumnSpan(note, 2);
        var export = new Button { Text = "Xuất", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Hủy", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.Add(export);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 2);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        AcceptButton = export;
        CancelButton = cancel;

        foreach (var choice in _choices)
        {
            _events.Items.Add(choice.Name);
        }

        var preferred = _choices.FindIndex(item => item.EventId == preferredEventId);
        _events.SelectedIndex = preferred >= 0 ? preferred : 0;
    }

    public OfflineExportChoice? Selection =>
        _events.SelectedIndex >= 0 && _events.SelectedIndex < _choices.Count
            ? _choices[_events.SelectedIndex]
            : null;
}
