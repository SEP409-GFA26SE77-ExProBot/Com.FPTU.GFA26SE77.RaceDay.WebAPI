namespace RaceDay.RfidGateway.WinForms;

public sealed partial class OrganizerMainForm
{
    private Control BuildLogin()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 6,
            Padding = new Padding(12, 8, 12, 4)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        grid.Controls.Add(Mk("URL đăng nhập"), 0, 0);
        grid.Controls.Add(_baseUrl, 1, 0);
        grid.SetColumnSpan(_baseUrl, 3);
        grid.Controls.Add(_probeApi, 4, 0);
        grid.Controls.Add(_raceDay, 5, 0);
        grid.Controls.Add(Mk("Tài khoản"), 0, 1);
        grid.Controls.Add(_username, 1, 1);
        grid.Controls.Add(Mk("Mật khẩu"), 2, 1);
        grid.Controls.Add(_password, 3, 1);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        buttons.Controls.Add(_login);
        buttons.Controls.Add(_logout);
        buttons.Controls.Add(_setOfflinePin);
        grid.Controls.Add(buttons, 4, 1);
        grid.SetColumnSpan(buttons, 2);
        grid.Controls.Add(_session, 1, 2);
        grid.SetColumnSpan(_session, 5);
        return grid;
    }

    private TabPage BuildPlacePage()
    {
        var page = new TabPage("Vị trí và đầu đọc");
        var split = HorizontalSplit();
        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(8), AutoScroll = true };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        AddRow(form, 0, "Giải", _events);
        AddRow(form, 1, "Cự ly", _distances);
        var bibActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill };
        bibActions.Controls.Add(_downloadBibs);
        bibActions.Controls.Add(_cancelDownload);
        bibActions.Controls.Add(_openSavedBibs);
        form.Controls.Add(bibActions, 1, 2);
        form.SetColumnSpan(bibActions, 3);
        form.Controls.Add(_savedRoster, 1, 3);
        form.SetColumnSpan(_savedRoster, 3);
        AddRow(form, 4, "Checkpoint", _checkpoints);
        AddRow(form, 5, "File cấu hình", _profiles);
        var fileButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        fileButtons.Controls.Add(_browse);
        fileButtons.Controls.Add(_createProfile);
        fileButtons.Controls.Add(_editProfile);
        form.Controls.Add(fileButtons, 3, 5);
        form.Controls.Add(Mk("Mạng"), 0, 6);
        var mode = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        mode.Controls.Add(_modeAp);
        mode.Controls.Add(_modeSta);
        form.Controls.Add(mode, 1, 6);
        form.SetColumnSpan(mode, 3);
        form.Controls.Add(_adapterLabel, 0, 7);
        form.Controls.Add(_adapters, 1, 7);
        form.SetColumnSpan(_adapters, 2);
        form.Controls.Add(_refreshAdapters, 3, 7);
        form.Controls.Add(_adapterDetail, 1, 8);
        form.SetColumnSpan(_adapterDetail, 3);
        AddRow(form, 9, "IP đầu đọc", _host, span: 1);
        var endpoint = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        endpoint.Controls.Add(_findReader);
        endpoint.Controls.Add(Mk("Cổng"));
        endpoint.Controls.Add(_port);
        form.Controls.Add(endpoint, 2, 9);
        form.SetColumnSpan(endpoint, 2);
        form.Controls.Add(_apHint, 0, 10);
        form.SetColumnSpan(_apHint, 4);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        actions.Controls.Add(_probeReader);
        actions.Controls.Add(_saveHost);
        actions.Controls.Add(_pair);
        actions.Controls.Add(_reissue);
        actions.Controls.Add(_revoke);
        form.Controls.Add(actions, 0, 11);
        form.SetColumnSpan(actions, 4);
        var links = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        links.Controls.Add(_readerLink);
        links.Controls.Add(_keyState);
        form.Controls.Add(links, 0, 12);
        form.SetColumnSpan(links, 4);
        form.Controls.Add(_gatewayUrl, 0, 13);
        form.SetColumnSpan(_gatewayUrl, 4);
        split.Panel1.Controls.Add(form);
        split.Panel2.Controls.Add(_readers);
        page.Controls.Add(split);
        return page;
    }

    private TabPage BuildAssignPage()
    {
        var page = new TabPage("Gán EPC");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(Mk("BIB"), 0, 0);
        layout.Controls.Add(_bibs, 1, 0);
        layout.Controls.Add(_pickOfflineBib, 1, 1);
        layout.Controls.Add(_assignBanner, 1, 2);
        layout.Controls.Add(Mk("Đầu đọc"), 0, 3);
        layout.Controls.Add(_assignReaders, 1, 3);
        layout.Controls.Add(_assignGateway, 1, 4);
        layout.Controls.Add(_readStatus, 1, 5);
        layout.Controls.Add(_epc, 1, 6);
        var actions = new FlowLayoutPanel { AutoSize = true };
        actions.Controls.Add(_read);
        actions.Controls.Add(_confirm);
        actions.Controls.Add(_cancelRead);
        actions.Controls.Add(_retry);
        actions.Controls.Add(_syncAssignments);
        layout.Controls.Add(actions, 1, 7);
        layout.Controls.Add(_hint, 1, 8);
        page.Controls.Add(layout);
        return page;
    }

    private TabPage BuildGatewayPage()
    {
        var page = new TabPage("Gateway và timeline");
        var split = HorizontalSplit();
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(8), WrapContents = true };
        actions.Controls.Add(_startGateway);
        actions.Controls.Add(_stopGateway);
        actions.Controls.Add(_startScan);
        actions.Controls.Add(_reloadTimeline);
        actions.Controls.Add(_exportScans);
        actions.Controls.Add(_gatewayState);
        top.Controls.Add(actions, 0, 0);
        top.Controls.Add(_timingBoard, 0, 1);
        top.Controls.Add(_log, 0, 2);
        split.Panel1.Controls.Add(top);
        split.Panel2.Controls.Add(_timeline);
        page.Controls.Add(split);
        return page;
    }

    private static void AddRow(TableLayoutPanel grid, int row, string label, Control editor, int span = -1)
    {
        grid.Controls.Add(Mk(label), 0, row);
        grid.Controls.Add(editor, 1, row);
        var columns = span >= 0 ? span : label == "File cấu hình" ? 1 : 3;
        grid.SetColumnSpan(editor, columns);
    }

    private static SplitContainer HorizontalSplit()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            Panel1MinSize = 80,
            Panel2MinSize = 80
        };
        split.HandleCreated += (_, _) =>
        {
            var limit = split.Height - split.Panel2MinSize - split.SplitterWidth;
            if (limit <= split.Panel1MinSize)
            {
                return;
            }

            split.SplitterDistance = Math.Min(280, limit);
        };
        return split;
    }

    private static Label Mk(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 8, 8, 0)
    };
}
