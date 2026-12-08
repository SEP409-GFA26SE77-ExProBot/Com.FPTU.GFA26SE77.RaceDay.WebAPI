namespace RaceDay.RfidGateway.WinForms;

/// <summary>
/// Ô BIB online. Chỉ SelectionChangeCommitted và SelectedIndexChanged là thao tác chọn.
/// Đóng danh sách bằng Esc hoặc bấm ra ngoài không đi vào đây.
/// </summary>
internal static class AssignmentBibCombo
{
    public static void WireUserChoice(ComboBox bibs, Action chooseOnline)
    {
        bibs.SelectedIndexChanged += (_, _) => chooseOnline();
        bibs.SelectionChangeCommitted += (_, _) => chooseOnline();
    }
}
