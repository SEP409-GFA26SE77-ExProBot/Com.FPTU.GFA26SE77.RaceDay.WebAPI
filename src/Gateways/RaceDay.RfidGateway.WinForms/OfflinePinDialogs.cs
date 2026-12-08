namespace RaceDay.RfidGateway.WinForms;

internal sealed class OfflinePinSetupDialog : Form
{
    private readonly TextBox _pin = new() { UseSystemPasswordChar = true, Width = 220 };
    private readonly TextBox _confirm = new() { UseSystemPasswordChar = true, Width = 220 };

    public OfflinePinSetupDialog()
    {
        Text = "Thiết lập PIN offline";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(460, 200);
        Font = new Font("Segoe UI", 10f);
        var note = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            Text = "PIN chỉ dùng để xuất CSV trên máy này sau khi mở lại app. Không thay mật khẩu RaceDay."
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12), RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.Controls.Add(note, 0, 0);
        layout.SetColumnSpan(note, 2);
        layout.Controls.Add(Label("PIN"), 0, 1);
        layout.Controls.Add(_pin, 1, 1);
        layout.Controls.Add(Label("Xác nhận"), 0, 2);
        layout.Controls.Add(_confirm, 1, 2);
        var save = new Button { Text = "Lưu", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Hủy", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 3);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
    }

    public string Pin => _pin.Text;

    public string ConfirmPin => _confirm.Text;

    private static Label Label(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 8, 8, 0)
    };
}

internal sealed class OfflinePinEntryDialog : Form
{
    private readonly TextBox _pin = new() { UseSystemPasswordChar = true, Dock = DockStyle.Fill };

    public OfflinePinEntryDialog()
    {
        Text = "Mở khóa CSV";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(420, 150);
        Font = new Font("Segoe UI", 10f);
        var note = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(380, 0),
            Text = "Nhập PIN offline. Chức năng này không kết nối RaceDay."
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12), RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.Controls.Add(note, 0, 0);
        layout.SetColumnSpan(note, 2);
        layout.Controls.Add(new Label { Text = "PIN", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        layout.Controls.Add(_pin, 1, 1);
        var open = new Button { Text = "Mở khóa", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Hủy", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.Add(open);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 2);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        AcceptButton = open;
        CancelButton = cancel;
    }

    public string Pin => _pin.Text;
}
