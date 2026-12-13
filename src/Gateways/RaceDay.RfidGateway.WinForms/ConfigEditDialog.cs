using System.Globalization;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.WinForms;

internal sealed record ConfigEditInput(string Host, string PortText);

internal sealed class ConfigEditDialog : Form
{
    private readonly TextBox _host = new() { Anchor = AnchorStyles.Left | AnchorStyles.Top };
    private readonly TextBox _port = new() { Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
    private readonly Label _error = new()
    {
        AutoSize = false,
        ForeColor = Color.FromArgb(157, 28, 28)
    };

    private ConfigEditDialog(GatewayConfigEditSession session)
    {
        Text = "Chỉnh sửa cấu hình";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(720, 360);

        var pathLabel = LabelAt("Đường dẫn", 16, 12, 688);
        var pathBox = ReadOnlyBox(session.Path, 16, 36, 688);
        var backend = LabelAt("RaceDay: " + OrganizerBackend.BaseUrl, 16, 76, 688);
        var readerLabel = LabelAt("ReaderId (chỉ đọc)", 16, 104, 688);
        var readerBox = ReadOnlyBox(
            string.IsNullOrWhiteSpace(session.ReaderId) ? "(chưa có)" : session.ReaderId,
            16,
            128,
            688);
        readerBox.TabStop = false;
        var pairedHere = OrganizerBackend.SameEnvironment(session.BaseUrl) && session.ServiceKeyConfigured;
        var keyText = pairedHere
            ? GatewayConfigEditor.DescribeServiceKey(true)
            : session.ServiceKeyConfigured
                ? "ServiceKey: khóa môi trường cũ, không gửi sang RaceDay"
                : GatewayConfigEditor.DescribeServiceKey(false);
        var key = LabelAt(keyText, 16, 168, 688);
        var hostLabel = LabelAt("IP/host đầu đọc", 16, 200, 430);
        var portLabel = LabelAt("Cổng TCP", 460, 200, 244);
        _host.Text = session.Host;
        _host.Bounds = new Rectangle(16, 224, 430, 28);
        _port.Text = session.PortText;
        _port.Bounds = new Rectangle(460, 224, 244, 28);
        _error.Bounds = new Rectangle(16, 264, 688, 40);

        var save = new Button { Text = "Lưu", Bounds = new Rectangle(516, 312, 88, 32) };
        var cancel = new Button
        {
            Text = "Hủy",
            DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(612, 312, 92, 32)
        };
        save.Click += (_, _) => SaveClicked();

        Controls.Add(pathLabel);
        Controls.Add(pathBox);
        Controls.Add(backend);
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
        if (!GatewayConfigRules.IsValidHost(_host.Text) || !GatewayConfigRules.TryParsePort(_port.Text, out var port))
        {
            _error.Text = "IP/host hoặc cổng TCP không hợp lệ.";
            return;
        }

        Input = new ConfigEditInput(_host.Text.Trim(), port.ToString(CultureInfo.InvariantCulture));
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
