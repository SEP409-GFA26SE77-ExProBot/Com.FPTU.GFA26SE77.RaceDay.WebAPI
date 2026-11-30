using System.Globalization;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.WinForms;

internal sealed record ConfigEditInput(string BaseUrl, string Host, string PortText, bool UrlChangeAccepted);

internal sealed class ConfigEditDialog : Form
{
    private readonly GatewayConfigEditSession _session;
    private readonly TextBox _url = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
    private readonly TextBox _host = new() { Anchor = AnchorStyles.Left | AnchorStyles.Top };
    private readonly TextBox _port = new() { Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
    private readonly Label _error = new()
    {
        AutoSize = false,
        ForeColor = Color.FromArgb(157, 28, 28)
    };

    private ConfigEditDialog(GatewayConfigEditSession session)
    {
        _session = session;
        Text = "Chỉnh sửa cấu hình";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(720, 420);

        var pathLabel = LabelAt("Đường dẫn", 16, 12, 688);
        var pathBox = ReadOnlyBox(session.Path, 16, 36, 688);
        var urlLabel = LabelAt("URL WebAPI của Gateway", 16, 76, 688);
        _url.Text = session.BaseUrl;
        _url.Bounds = new Rectangle(16, 100, 688, 28);
        var readerLabel = LabelAt("ReaderId (chỉ đọc)", 16, 140, 688);
        var readerBox = ReadOnlyBox(
            string.IsNullOrWhiteSpace(session.ReaderId) ? "(chưa có)" : session.ReaderId,
            16,
            164,
            688);
        readerBox.TabStop = false;
        var key = LabelAt(GatewayConfigEditor.DescribeServiceKey(session.ServiceKeyConfigured), 16, 204, 688);
        var hostLabel = LabelAt("IP/host đầu đọc", 16, 236, 430);
        var portLabel = LabelAt("Cổng TCP", 460, 236, 244);
        _host.Text = session.Host;
        _host.Bounds = new Rectangle(16, 260, 430, 28);
        _port.Text = session.PortText;
        _port.Bounds = new Rectangle(460, 260, 244, 28);
        _error.Bounds = new Rectangle(16, 300, 688, 64);

        var save = new Button { Text = "Lưu", Bounds = new Rectangle(516, 372, 88, 32) };
        var cancel = new Button
        {
            Text = "Hủy",
            DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(612, 372, 92, 32)
        };
        save.Click += (_, _) => SaveClicked();

        Controls.Add(pathLabel);
        Controls.Add(pathBox);
        Controls.Add(urlLabel);
        Controls.Add(_url);
        Controls.Add(readerLabel);
        Controls.Add(readerBox);
        Controls.Add(key);
        Controls.Add(hostLabel);
        Controls.Add(portLabel);
        Controls.Add(_host);
        Controls.Add(_port);
        Controls.Add(_error);
        Controls.Add(save);
        Controls.Add(cancel);
        AcceptButton = save;
        CancelButton = cancel;
    }

    public ConfigEditInput? Input { get; private set; }

    public static ConfigEditInput? Ask(IWin32Window owner, GatewayConfigEditSession session)
    {
        using var dialog = new ConfigEditDialog(session);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Input : null;
    }

    private void SaveClicked()
    {
        var check = GatewayConfigEditor.Check(_url.Text, _host.Text, _port.Text);
        if (!check.Ok)
        {
            _error.Text = check.Message;
            return;
        }

        var accepted = false;
        if (GatewayConfigEditor.UrlChanged(_session.BaseUrl, check.BaseUrl))
        {
            var answer = MessageBox.Show(
                this,
                GatewayConfigEditor.UrlChangeWarning(_session.BaseUrl, check.BaseUrl),
                "Đổi URL WebAPI của Gateway",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                _error.Text = "Chưa lưu. File cấu hình được giữ nguyên.";
                return;
            }

            accepted = true;
        }

        Input = new ConfigEditInput(
            check.BaseUrl,
            check.Host,
            check.Port.ToString(CultureInfo.InvariantCulture),
            accepted);
        DialogResult = DialogResult.OK;
        Close();
    }

    private static Label LabelAt(string text, int x, int y, int width) => new()
    {
        AutoSize = false,
        Text = text,
        Bounds = new Rectangle(x, y, width, 22)
    };

    private static TextBox ReadOnlyBox(string text, int x, int y, int width) => new()
    {
        ReadOnly = true,
        Text = text,
        Bounds = new Rectangle(x, y, width, 28),
        Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
    };
}
