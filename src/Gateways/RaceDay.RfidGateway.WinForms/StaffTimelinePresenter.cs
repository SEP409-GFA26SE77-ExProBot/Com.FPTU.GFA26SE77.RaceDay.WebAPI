using RaceDay.RfidGateway.Staff;

namespace RaceDay.RfidGateway.WinForms;

internal static class StaffTimelinePresenter
{
    public static string SourceLabel(StaffTimelineRow row)
        => row.Simulated ? "Mô phỏng" : row.SourceType ?? "";

    public static void Fill(ListView view, IReadOnlyList<StaffTimelineRow> rows)
    {
        view.BeginUpdate();
        view.Items.Clear();
        foreach (var row in rows)
        {
            var item = new ListViewItem(row.OccurredAtUtc.ToString("u"));
            item.SubItems.Add(row.BibNumber ?? "");
            item.SubItems.Add(SourceLabel(row));
            view.Items.Add(item);
        }

        view.EndUpdate();
    }
}
