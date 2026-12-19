using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>
/// 오른쪽 패널 (웹 Panels.js PanelFrame): 탭 Summary · 대화 · 알림 + 접기. 접으면 56px 레일(아이콘만).
/// </summary>
public class SidePanel : Border
{
    readonly Border content = new();
    string day = DateUtil.Today;
    int unread;
    ChatView? chat;

    public SidePanel()
    {
        ChatStore.Changed += () => { if (IsLoaded) RenderTabs(); };
    }

    static AppSettings S => AppSettings.Current;
    Palette P => ThemeManager.Current;

    public void Rebuild()
    {
        Background = Palette.B(P.Tile);
        BorderBrush = Palette.B(P.Border);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(24);
        ClipToBounds = true;
        RenderTabs();
        RenderContent();
    }

    public void ShowDay(string d)
    {
        day = d;
        if (S.PanelTab == "summary" && !S.PanelCollapsed) RenderContent();
    }

    public void Refresh() { if (!S.PanelCollapsed) RenderContent(); }

    public void SetUnread(int n) { unread = n; RenderTabs(); }

    public void OpenRoom(long id)
    {
        if (S.PanelTab != "chat") SetTab("chat");
        chat?.Open(id);
    }

    void SetTab(string tab)
    {
        S.PanelTab = tab;
        if (S.PanelCollapsed) { S.PanelCollapsed = false; S.Save(); MainWindowRebuild(); return; }
        S.Save();
        RenderTabs();
        RenderContent();
    }

    static void MainWindowRebuild() => Session.NotifySettingsChanged();

    readonly DockPanel dock = new();
    readonly ContentControl tabsHost = new();

    void RenderTabs()
    {
        var p = P;
        var chatUnread = ChatStore.TotalUnread;
        (string id, string icon, string label, int badge)[] tabs = [("summary", "LayoutGrid", "Summary", 0), ("chat", "MessageCircle", "대화", chatUnread), ("noti", "Bell", "알림", unread)];
        var side = S.PanelSide;
        if (S.PanelCollapsed)
        {
            var col = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            col.Children.Add(K.IconButton(side == "left" ? "PanelLeftOpen" : "PanelRightOpen", Toggle, "패널 펼치기", 40, 18).Center().M(0, 0, 0, 10));
            foreach (var t in tabs)
            {
                var g = new Grid { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
                g.Children.Add(K.IconButton(t.icon, () => SetTab(t.id), t.label, 40, 18, S.PanelTab == t.id ? p.Blue.Sub : p.MutedFg, S.PanelTab == t.id ? p.Muted : null));
                if (t.badge > 0) { var b = K.Badge(t.badge); b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Top; b.IsHitTestVisible = false; g.Children.Add(b); }
                col.Children.Add(g);
            }
            tabsHost.Content = col;
        }
        else
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var t in tabs)
            {
                var on = S.PanelTab == t.id;
                var c = K.Press(K.Row(6, K.I(t.icon, 16, on ? p.Blue.Sub : p.MutedFg), K.T(t.label, 14, on ? p.Blue.Sub : p.MutedFg, on ? FontWeights.Bold : FontWeights.Medium), t.badge > 0 ? K.Badge(t.badge) : null),
                    () => SetTab(t.id), on ? p.Muted : null, radius: 12, padding: new Thickness(12, 8, 12, 8));
                c.Margin = new Thickness(0, 0, 4, 0);
                row.Children.Add(c);
            }
            var collapse = K.IconButton(side == "left" ? "PanelLeftClose" : "PanelRightClose", Toggle, "패널 접기", 36, 18);
            var line = K.Line(null, row, collapse);
            line.Margin = new Thickness(10, 10, 10, 6);
            tabsHost.Content = line;
        }
        if (Child != dock)
        {
            dock.Children.Clear();
            DockPanel.SetDock(tabsHost, Dock.Top);
            dock.Children.Add(tabsHost);
            dock.Children.Add(content);
            Child = dock;
        }
    }

    void Toggle()
    {
        S.PanelCollapsed = !S.PanelCollapsed;
        S.Save();
        MainWindowRebuild();
    }

    void RenderContent()
    {
        if (S.PanelCollapsed) { content.Child = null; ChatStore.OpenRoom(null); return; }
        FrameworkElement view = S.PanelTab switch
        {
            "chat" => chat ??= new ChatView(),
            "noti" => Notifications(),
            _ => new SummaryView(day, d => { day = d; }),
        };
        if (S.PanelTab != "chat") ChatStore.OpenRoom(null);
        else chat!.Activate();
        if (view.Parent is Decorator d0) d0.Child = null;
        content.Child = view.Enter(12);
    }

    // ------------------------------------------------------------ 알림

    FrameworkElement Notifications()
    {
        var p = P;
        var list = new StackPanel { Margin = new Thickness(14, 4, 14, 14) };
        async Task Load()
        {
            NotificationsResult r;
            try { r = await ApiClient.Instance.Notifications(); }
            catch (ApiException e) { list.Children.Clear(); list.Children.Add(K.Muted(e.Message, 13)); return; }
            list.Children.Clear();
            SetUnread(r.Unread + r.Invitations.Count);
            list.Children.Add(K.Line(null, K.T("알림", 20, p.Fg, FontWeights.Bold),
                K.Button("모두 읽음", () => _ = Act(() => ApiClient.Instance.ReadAllNotifications()), "ghost", "CircleCheck", 32, 13),
                K.Button("지우기", () => _ = Clear(), "ghost", "Trash2", 32, 13)).M(0, 4, 0, 12));
            foreach (var inv in r.Invitations)
            {
                var card = K.Box(K.Col(10,
                    K.Line(K.Dot(Palette.C(inv.GroupColor), 10).M(0, 0, 10, 0), K.Col(2, K.Semi($"'{inv.GroupName}' 그룹 초대", 14.5), K.Muted($"{inv.InviterName}님이 초대했습니다 · {DateUtil.Relative(inv.CreatedAt)}", 12.5, true)))
                    , Dialogs.Buttons(K.Button("거절", () => _ = Act(() => ApiClient.Instance.DeclineInvitation(inv.Id)), "outline", height: 36),
                        K.Button("수락", () => _ = Act(() => ApiClient.Instance.AcceptInvitation(inv.Id), true), "default", height: 36))), p.Blue.Bg, 16, new Thickness(14));
                list.Children.Add(card.M(0, 0, 0, 8));
            }
            if (r.Notifications.Count == 0 && r.Invitations.Count == 0)
                list.Children.Add(K.Col(8, K.I("BellOff", 32, p.MutedFg).Center(), K.Muted("알림이 없습니다.", 14).Center()).M(0, 60, 0, 0));
            foreach (var n in r.Notifications)
            {
                var row = K.Press(K.Line(n.IsUnread ? K.Dot(p.Primary, 7).M(0, 0, 8, 0) : new Border { Width = 15 },
                    K.Col(2, K.T(n.Title, 14, p.Fg, n.IsUnread ? FontWeights.SemiBold : FontWeights.Normal, wrap: true), string.IsNullOrEmpty(n.Body) ? null : K.Muted(n.Body, 12.5, true)),
                    K.T(n.When, 11.5, p.MutedFg).M(8, 0, 0, 0)), async () =>
                    {
                        if (n.IsUnread) await Act(() => ApiClient.Instance.ReadNotification(n.Id));
                        var m = Regex.Match(n.Url ?? "", @"date=(\d{4}-\d{2}-\d{2})");
                        if (m.Success) Nav.GoTo(m.Groups[1].Value);
                        var ev = Regex.Match(n.Url ?? "", @"event=(\d+)");
                        if (ev.Success) await OpenEventById(long.Parse(ev.Groups[1].Value), m.Success ? m.Groups[1].Value : DateUtil.Today);
                        if ((n.Type ?? "").StartsWith("chat")) SetTab("chat");
                    }, radius: 12, padding: new Thickness(10, 10, 10, 10));
                list.Children.Add(row);
            }
        }
        async Task Act(Func<Task> action, bool meta = false)
        {
            try
            {
                await action();
                if (meta) { await Session.RefreshMetaAsync(); Session.NotifySettingsChanged(); _ = ChatStore.RefreshRooms(); }
                await Load();
            }
            catch (ApiException ex) { Dialogs.Snack(ex.Message); }
        }
        async Task Clear()
        {
            if (await Dialogs.Confirm("알림 지우기", "알림을 모두 지울까요?", "지우기", true)) await Act(() => ApiClient.Instance.ClearNotifications());
        }
        _ = Load();
        return K.Scroll(list);
    }

    static async Task OpenEventById(long id, string date)
    {
        try
        {
            var r = await ApiClient.Instance.GetJ($"/events/{id}");
            var e = System.Text.Json.JsonSerializer.Deserialize<CalEvent>(r.GetProperty("event").GetRawText(), Json.Options);
            if (e != null) Nav.OpenEvent(e, date);
        }
        catch (Exception) { }
    }

    // ------------------------------------------------------------ 공용 줄

    /// <summary>일정 한 줄: 왼쪽 색 막대 + 시간 + 제목 (웹 today.js EventRow)</summary>
    public static FrameworkElement EventRow(CalEvent e, string day, Action open)
    {
        var p = ThemeManager.Current;
        var group = Palette.C(e.DisplayColor);
        var past = string.CompareOrdinal(e.EndDate, DateUtil.Today) < 0 || (e.EndDate == DateUtil.Today && !e.AllDay && e.EndTime != null && string.CompareOrdinal(e.EndTime, DateTime.Now.ToString("HH:mm")) < 0);
        FrameworkElement time = e.AllDay ? K.T("종일", 13, p.MutedFg, FontWeights.SemiBold) : K.Col(0, K.T(e.StartTime ?? "", 14, p.Fg, FontWeights.ExtraBold), e.EndTime != null ? K.T(e.EndTime, 11.5, p.MutedFg) : null);
        time.Width = 52;
        var multi = e.StartDate != e.EndDate ? K.Muted($"{DateUtil.Parse(e.StartDate):M/d} ~ {DateUtil.Parse(e.EndDate):M/d}", 11.5) : null;
        var inner = K.Line(time, K.Col(2, K.T(e.Label, 14.5, p.Fg, FontWeights.SemiBold, maxLines: 1), K.Row(6, K.Dot(Palette.C(e.GroupColor), 6), K.Muted(e.GroupName, 12), multi,
            string.IsNullOrEmpty(e.Location) ? null : K.Muted("· " + e.Location, 12))),
            e.IsRepeating ? K.I("Repeat", 14, p.MutedFg) : null);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new Border { Background = Palette.B(group) });
        var body = new Border { Child = inner, Padding = new Thickness(12, 10, 12, 10) };
        Grid.SetColumn(body, 1);
        row.Children.Add(body);
        var c = K.Press(row, open, Palette.WithAlpha(group, p.IsDark ? 0.18 : 0.12), radius: 16);
        c.ClipToBounds = true;
        c.Opacity = past ? 0.55 : 1;
        return c;
    }

    /// <summary>할 일 한 줄: 체크 꽃·별 + 제목</summary>
    public static FrameworkElement TodoRow(TodoItem t, Func<Task> changed, Action edit)
    {
        var p = ThemeManager.Current;
        var mark = K.Press(new TodoMark(t.Icon, t.Done ? 1 : 0, 1, 24).Center(), () => _ = Toggle(), radius: 14);
        mark.Width = mark.Height = 36;
        mark.ToolTip = t.Done ? "완료 취소" : "완료";
        var title = K.T(t.Title, 14.5, t.Done ? p.MutedFg : p.Fg, FontWeights.Medium, maxLines: 1);
        if (t.Done) title.TextDecorations = TextDecorations.Strikethrough;
        var line = K.Line(mark.M(0, 0, 6, 0), K.Press(K.Col(1, title, string.IsNullOrEmpty(t.Memo) ? null : K.Muted(t.Memo, 12)), edit, radius: 8, padding: new Thickness(4, 6, 4, 6)));
        return line.M(0, 0, 0, 2);

        async Task Toggle()
        {
            await Dialogs.Run(async () => { await ApiClient.Instance.SetTodoDone(t.Id, !t.Done); t.Done = !t.Done; await changed(); Nav.Changed(); });
        }
    }
}

/// <summary>Summary (웹 app/(tabs)/today.js): 일간·주간·월간 + 날짜 넘기기 · 일정 · 다가오는 일정 · To-Do</summary>
public class SummaryView : DockPanel
{
    string day;
    readonly Action<string> onDay;
    readonly StackPanel body = new() { Margin = new Thickness(14, 0, 14, 16) };
    readonly ContentControl header = new();
    int seq;

    public SummaryView(string day, Action<string> onDay)
    {
        this.day = day;
        this.onDay = onDay;
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(K.Scroll(body));
        Render();
        _ = Load();
    }

    static string Mode => AppSettings.Current.SummaryRange;

    (string from, string to) Range()
    {
        var d = DateUtil.Parse(day);
        return Mode switch
        {
            "week" => (DateUtil.Ymd(DateUtil.WeekStartOf(d, Session.WeekStart)), DateUtil.Ymd(DateUtil.WeekStartOf(d, Session.WeekStart).AddDays(6))),
            "month" => (DateUtil.Ymd(new DateTime(d.Year, d.Month, 1)), DateUtil.Ymd(new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1))),
            _ => (day, day),
        };
    }

    string Step(int dir)
    {
        var d = DateUtil.Parse(day);
        return DateUtil.Ymd(Mode switch { "week" => d.AddDays(7 * dir), "month" => d.AddMonths(dir), _ => d.AddDays(dir) });
    }

    string Label()
    {
        var (f, t) = Range();
        var d = DateUtil.Parse(day);
        return Mode switch
        {
            "week" => $"{DateUtil.Parse(f):M월 d일} ~ {DateUtil.Parse(t):M월 d일}",
            "month" => $"{d.Year}년 {d.Month}월",
            _ => DateUtil.Korean(day) + (day == DateUtil.Today ? " · 오늘" : ""),
        };
    }

    void Go(string d) { day = d; onDay(d); Render(); _ = Load(); }

    void Render()
    {
        var p = ThemeManager.Current;
        var holiday = Mode == "day" ? Holidays.NameOf(DateUtil.Parse(day)) : null;
        var sunday = holiday != null || (Mode == "day" && DateUtil.Parse(day).DayOfWeek == DayOfWeek.Sunday);
        var top = K.Line(null, K.T("Summary", 20, p.Fg, FontWeights.SemiBold),
            K.Segmented([("day", "일간"), ("week", "주간"), ("month", "월간")], Mode, v => { AppSettings.Current.SummaryRange = v; AppSettings.Current.Save(); Render(); _ = Load(); }, 30, 13));
        var nav = K.Line(null, K.Col(0, K.T(Label(), 14, sunday ? p.Sunday : p.Fg, FontWeights.Medium), holiday != null ? K.T(holiday, 11.5, p.Sunday) : null),
            day != DateUtil.Today ? K.Button("오늘", () => Go(DateUtil.Today), "outline", height: 30, fontSize: 12.5).M(0, 0, 4, 0) : null,
            K.IconButton("ChevronLeft", () => Go(Step(-1)), "이전", 32, 16),
            K.IconButton("ChevronRight", () => Go(Step(1)), "다음", 32, 16));
        var box = K.Box(K.Col(8, top, nav), p.Tile, 20, new Thickness(16, 12, 12, 8), p.Border);
        box.Margin = new Thickness(12, 4, 12, 10);
        header.Content = box;
    }

    async Task Load()
    {
        var my = ++seq;
        var (from, to) = Range();
        var upTo = DateUtil.AddDays(to, 30);
        var (ev, _) = await Session.LoadEventsAsync(from, upTo, $"sum-{from}-{upTo}");
        var (td, _) = await Session.LoadTodosAsync(from, to, $"sumt-{from}-{to}");
        if (my != seq) return;
        var p = ThemeManager.Current;
        body.Children.Clear();
        var visible = Session.Visible(ev).ToList();
        var inRange = visible.Where(e => string.CompareOrdinal(e.StartDate, to) <= 0 && string.CompareOrdinal(e.EndDate, from) >= 0)
            .OrderBy(e => string.CompareOrdinal(e.StartDate, from) < 0 ? from : e.StartDate, StringComparer.Ordinal).ThenByDescending(e => e.AllDay).ThenBy(e => e.StartTime ?? "", StringComparer.Ordinal).ToList();

        // 지금·다음 일정 (오늘 일간)
        if (Mode == "day" && day == DateUtil.Today)
        {
            var now = DateTime.Now.ToString("HH:mm");
            var next = inRange.FirstOrDefault(e => !e.AllDay && e.StartTime != null && (string.CompareOrdinal(e.EndTime ?? e.StartTime, now) >= 0));
            if (next != null)
            {
                var ongoing = string.CompareOrdinal(next.StartTime, now) <= 0;
                var t = p.Blue;
                var tile = K.Press(K.Col(4, K.Row(6, K.I(ongoing ? "Zap" : "Clock", 14, t.Sub), K.T(ongoing ? "지금 진행 중" : "다음 일정", 12.5, t.Sub, FontWeights.SemiBold)),
                    K.T(next.Label, 18, t.Fg, FontWeights.ExtraBold, maxLines: 1), K.T($"{next.TimeText} · {next.GroupName}", 13, t.Sub)),
                    () => Nav.OpenEvent(next, day), t.Bg, radius: 20, padding: new Thickness(16, 14, 16, 14));
                body.Children.Add(tile.M(0, 0, 0, 10));
            }
        }

        // 일정
        var evBox = new StackPanel();
        evBox.Children.Add(K.Line(null, K.T("일정", 16, p.Fg, FontWeights.Bold).M(0, 0, 0, 8), K.Muted($"{inRange.Count}건", 12.5),
            K.IconButton("Plus", () => Nav.NewEvent(day), "일정 추가", 30, 16).M(6, -6, 0, 0)));
        if (inRange.Count == 0) evBox.Children.Add(K.Muted(Mode == "day" ? "이날 일정이 없습니다." : "이 기간 일정이 없습니다.", 13.5).M(0, 4, 0, 10));
        string? lastDay = null;
        foreach (var e in inRange)
        {
            var d = string.CompareOrdinal(e.StartDate, from) < 0 ? from : e.StartDate;
            if (Mode != "day" && d != lastDay)
            {
                var dd = DateUtil.Parse(d);
                evBox.Children.Add(K.T(DateUtil.Korean(d), 12.5, Holidays.NameOf(dd) != null || dd.DayOfWeek == DayOfWeek.Sunday ? p.Sunday : p.MutedFg, FontWeights.SemiBold).M(4, 8, 0, 4));
                lastDay = d;
            }
            evBox.Children.Add(SidePanel.EventRow(e, d, () => Nav.OpenEvent(e, d)).M(0, 0, 0, 6));
        }
        // 다가오는 일정 (일간)
        if (Mode == "day")
        {
            var upcoming = visible.Where(e => string.CompareOrdinal(e.StartDate, to) > 0).OrderBy(e => e.StartDate, StringComparer.Ordinal).ThenBy(e => e.StartTime ?? "", StringComparer.Ordinal).Take(5).ToList();
            var hols = Enumerable.Range(1, 30).Select(i => DateUtil.Parse(day).AddDays(i)).Select(x => (x, Holidays.NameOf(x))).Where(x => x.Item2 != null).Take(2).ToList();
            if (upcoming.Count > 0 || hols.Count > 0)
            {
                evBox.Children.Add(K.T("다가오는 일정", 13, p.MutedFg, FontWeights.SemiBold).M(0, 12, 0, 6));
                var items = upcoming.Select(e => (date: e.StartDate, el: (FrameworkElement)Upcoming(e.StartDate, e.Label, e.GroupName ?? "", Palette.C(e.DisplayColor), () => Nav.OpenEvent(e, e.StartDate))))
                    .Concat(hols.Select(h => (date: DateUtil.Ymd(h.x), el: (FrameworkElement)Upcoming(DateUtil.Ymd(h.x), h.Item2!, "공휴일", p.Sunday, null))))
                    .OrderBy(x => x.date, StringComparer.Ordinal).Take(6);
                foreach (var (_, el) in items) evBox.Children.Add(el.M(0, 0, 0, 4));
            }
        }
        body.Children.Add(K.Tile(evBox, 20, new Thickness(16, 14, 16, 12)).M(0, 0, 0, 10));

        // To-Do
        var tdBox = new StackPanel();
        var done = td.Count(t => t.Done);
        tdBox.Children.Add(K.Line(new TodoMark(Session.TodoIcon, done, td.Count, 18).M(0, 0, 8, 6), K.T("To-Do", 16, p.Fg, FontWeights.Bold).M(0, 0, 0, 8), K.Muted($"{done}/{td.Count}", 12.5),
            K.IconButton("Plus", () => Nav.NewTodo(day), "할 일 추가", 30, 16).M(6, -6, 0, 0)));
        if (td.Count == 0) tdBox.Children.Add(K.Muted(Mode == "day" ? "이날 할 일이 없습니다." : "이 기간 할 일이 없습니다.", 13.5).M(0, 4, 0, 6));
        foreach (var grp in td.OrderBy(t => t.Date, StringComparer.Ordinal).GroupBy(t => t.Date))
        {
            if (Mode != "day") tdBox.Children.Add(K.T(DateUtil.Korean(grp.Key), 12.5, p.MutedFg, FontWeights.SemiBold).M(4, 6, 0, 2));
            foreach (var t in grp) tdBox.Children.Add(SidePanel.TodoRow(t, Load, () => Nav.EditTodo(t)));
        }
        body.Children.Add(K.Tile(tdBox, 20, new Thickness(16, 14, 16, 12)));
    }

    static FrameworkElement Upcoming(string date, string title, string meta, Color color, Action? open)
    {
        var p = ThemeManager.Current;
        var d = DateUtil.Parse(date);
        var inner = K.Line(K.Row(4, K.T($"{d.Month}.{d.Day}", 14, p.Fg, FontWeights.ExtraBold), K.T(DateUtil.Weekday(d), 11.5, p.MutedFg, FontWeights.SemiBold)).M(0, 0, 12, 0),
            K.T(title, 13.5, p.Fg, FontWeights.SemiBold, maxLines: 1), K.Muted(meta, 11.5).M(8, 0, 0, 0));
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new Border { Background = Palette.B(color) });
        var b = new Border { Child = inner, Padding = new Thickness(12, 8, 12, 8) };
        Grid.SetColumn(b, 1);
        row.Children.Add(b);
        var c = K.Press(row, open, p.Muted, radius: 14);
        c.ClipToBounds = true;
        return c;
    }
}
