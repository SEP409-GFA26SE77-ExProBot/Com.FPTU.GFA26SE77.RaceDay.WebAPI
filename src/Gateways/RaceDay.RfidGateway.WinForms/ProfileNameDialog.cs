namespace RaceDay.RfidGateway.WinForms;

internal static class ProfileNameDialog
{
    public static string? Ask(IWin32Window owner)
    {
        using var form = new Form
        {
            Text = "Tạo cấu hình",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(480, 156),
            Font = new Font("Segoe UI", 10f)
        };
        var label = new Label
        {
            AutoSize = false,
            Bounds = new Rectangle(16, 12, 448, 48),
            Text = "Tên file, ví dụ checkpoint-nuoc-3km. Ứng dụng thêm .json nếu thiếu đuôi."
        };
        var box = new TextBox { Bounds = new Rectangle(16, 64, 448, 28) };
        var ok = new Button { Text = "Tạo", DialogResult = DialogResult.OK, Bounds = new Rectangle(280, 108, 84, 32) };
        var cancel = new Button { Text = "Hủy", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(372, 108, 92, 32) };
        form.Controls.Add(label);
        form.Controls.Add(box);
        form.Controls.Add(ok);
        form.Controls.Add(cancel);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
    }
}
