using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;
using ourShareCal_WIN.Widgets;

namespace ourShareCal_WIN.Views;

public partial class MainWindow : Window
{
    public static readonly RoutedCommand PrevCommand = new();
    public static readonly RoutedCommand NextCommand = new();
    public static readonly RoutedCommand TodayCommand = new();
    public static readonly RoutedCommand NewEventCommand = new();
    public static readonly RoutedCommand SearchCommand = new();
    public static readonly RoutedCommand RefreshCommand = new();

    List<CalEvent> events = [];
    List<TodoItem> todos = [];
    bool forceClose;
    static bool trayHintShown;
    int loadSeq;

    public MainWindow()
    {
        InitializeComponent();
        CommandBindings.Add(new CommandBinding(PrevCommand, (_, _) => Move(-1)));
        CommandBindings.Add(new CommandBinding(NextCommand, (_, _) => Move(1)));
        CommandBindings.Add(new CommandBinding(TodayCommand, (_, _) => GoTo(DateUtil.Today)));
        CommandBindings.Add(new CommandBinding(NewEventCommand, (_, _) => OpenEventEditor(null, Calendar.SelectedDate)));
        CommandBindings.Add(new CommandBinding(SearchCommand, (_, _) => OnSearch(this, new RoutedEventArgs())));
        CommandBindings.Add(new CommandBinding(RefreshCommand, async (_, _) => await ReloadAll()));

        RestorePlacement();
        Calendar.DayClicked += d => SelectDay(d);
        Calendar.DayDoubleClicked += d => OpenEventEditor(null, d);
        Calendar.EventClicked += e => OpenEventEditor(e, null);

        Session.DataChanged += OnDataChanged;
        ThemeManager.Changed += OnThemeChanged;
        Closed += (_, _) =>
        {
            Session.DataChanged -= OnDataChanged;
            ThemeManager.Changed -= OnThemeChanged;
        };

        Loaded += async (_, _) =>
        {
            FillHeader();
            await LoadMonth();
            await LoadNotifications();
        };
    }

    void OnDataChanged() => _ = LoadMonth();

    void OnThemeChanged()
    {
        FillHeader();
        RenderDay();
        _ = LoadNotifications();
    }

    // ------------------------------------------------------------ 창 닫기 = 트레이로

    public void ForceClose()
    {
        forceClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SavePlacement();
        if (!forceClose && AppSettings.Current.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            if (!trayHintShown) App.Current.Toast(AppInfo.DisplayName, "트레이에서 계속 실행됩니다. 위젯도 그대로 보입니다.");
            trayHintShown = true; // 실행마다 한 번만 안내
        }
        base.OnClosing(e);
    }

    void RestorePlacement()
    {
        var s = AppSettings.Current;
        if (s.WindowWidth is > 400 && s.WindowHeight is > 300)
        {
            Width = s.WindowWidth.Value;
            Height = s.WindowHeight.Value;
        }
        if (s.WindowLeft is { } l && s.WindowTop is { } t &&
            l > SystemParameters.VirtualScreenLeft - 50 && t > SystemParameters.VirtualScreenTop - 50 &&
            l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l;
            Top = t;
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    void SavePlacement()
    {
        var s = AppSettings.Current;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        s.WindowLeft = r.Left;
        s.WindowTop = r.Top;
        s.WindowWidth = r.Width;
        s.WindowHeight = r.Height;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        s.Save();
    }

    // ------------------------------------------------------------ 머리글·그룹

    void FillHeader()
    {
        var p = ThemeManager.Current;
        GreetingText.Text = $"{Session.User?.Name}님, 안녕하세요";
        EmailText.Text = Session.User?.Email;

        WeekdayHeader.Children.Clear();
        var first = Session.WeekStart == "mon" ? 1 : 0;
        string[] names = ["일", "월", "화", "수", "목", "금", "토"];
        for (int i = 0; i < 7; i++)
        {
            int d = (first + i) % 7;
            WeekdayHeader.Children.Add(new TextBlock
            {
                Text = names[d],
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Palette.B(d == 0 ? p.Sunday : d == 6 ? p.Saturday : p.Sub),
            });
        }

        GroupList.Children.Clear();
        foreach (var g in Session.Groups)
        {
            var hidden = AppSettings.Current.HiddenGroupIds.Contains(g.Id);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = Palette.B(g.Color), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = g.IsPersonal ? $"{g.Name} (나)" : $"{g.Name} · {g.MemberCount}명", Foreground = Palette.B(p.Text), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 140 });
            var cb = new CheckBox { IsChecked = !hidden, Content = row, Margin = new Thickness(0, 0, 0, 2), ToolTip = "끄면 달력과 위젯에서 이 캘린더를 숨깁니다" };
            cb.Click += (_, _) =>
            {
                var list = AppSettings.Current.HiddenGroupIds;
                list.Remove(g.Id);
                if (cb.IsChecked != true) list.Add(g.Id);
                AppSettings.Current.Save();
                Calendar.Render();
                RenderDay();
                WidgetManager.RefreshAll();
            };
            GroupList.Children.Add(cb);
        }
        var manage = new Button { Style = (Style)FindResource("Ghost"), Content = new TextBlock { Text = "그룹 관리·초대는 웹에서 ›", FontSize = 11.5, Foreground = Palette.B(p.Sub) }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        manage.Click += (_, _) => Shell.Open($"{ApiClient.WebUrl}/groups");
        GroupList.Children.Add(manage);
    }

    // ------------------------------------------------------------ 달

    public void GoTo(string ymd)
    {
        var d = DateUtil.Parse(ymd);
        bool changed = d.Year != Calendar.Year || d.Month != Calendar.Month;
        Calendar.SetMonth(d.Year, d.Month);
        Calendar.Select(ymd);
        if (changed) _ = LoadMonth();
        else RenderDay();
        RightTabs.SelectedIndex = 0;
    }

    void Move(int delta)
    {
        var first = new DateTime(Calendar.Year, Calendar.Month, 1).AddMonths(delta);
        Calendar.SetMonth(first.Year, first.Month);
        // 이번 달이면 오늘, 아니면 1일을 고른다
        Calendar.Select(first.Year == DateTime.Today.Year && first.Month == DateTime.Today.Month ? DateUtil.Today : DateUtil.Ymd(first));
        _ = LoadMonth();
    }

    async Task LoadMonth()
    {
        int seq = ++loadSeq;
        MonthTitle.Text = $"{Calendar.Year}년 {Calendar.Month}월";
        var from = DateUtil.Ymd(Calendar.GridStart);
        var to = DateUtil.Ymd(Calendar.GridEnd);
        var key = $"month.{Calendar.Year}-{Calendar.Month:00}";
        var evTask = Session.LoadEventsAsync(from, to, key);
        var tdTask = Session.LoadTodosAsync(from, to, key + ".todos");
        var (ev, stale) = await evTask;
        var (td, _) = await tdTask;
        if (seq != loadSeq) return; // 그 사이 다른 달로 이동
        events = ev;
        todos = td;
        StaleText.Visibility = stale ? Visibility.Visible : Visibility.Collapsed;
        Calendar.SetData(events, todos);
        RenderDay();
    }

    async Task ReloadAll()
    {
        await Session.RefreshMetaAsync();
        FillHeader();
        await LoadMonth();
        await LoadNotifications();
        WidgetManager.RefreshAll();
    }

    void SelectDay(string ymd)
    {
        var d = DateUtil.Parse(ymd);
        if (d.Month != Calendar.Month) GoTo(ymd);
        else
        {
            Calendar.Select(ymd);
            RenderDay();
        }
        RightTabs.SelectedIndex = 0;
    }

    // ------------------------------------------------------------ 하루 (오른쪽)

    void RenderDay()
    {
        var ymd = Calendar.SelectedDate;
        var d = DateUtil.Parse(ymd);
        var p = ThemeManager.Current;
        DayTitle.Text = DateUtil.Korean(d);
        var holiday = Holidays.NameOf(d);
        var lunar = DateUtil.SolarToLunarText(d);
        DaySub.Text = string.Join(" · ", new[] { holiday, lunar != null ? $"음력 {lunar}" : null, ymd == DateUtil.Today ? "오늘" : null }.Where(x => x != null));

        DayList.Children.Clear();
        var dayEvents = Session.Visible(events)
            .Where(e => string.CompareOrdinal(e.StartDate, ymd) <= 0 && string.CompareOrdinal(e.EndDate, ymd) >= 0)
            .OrderByDescending(e => e.AllDay).ThenBy(e => e.StartTime ?? "", StringComparer.Ordinal).ToList();
        var dayTodos = todos.Where(t => t.Date == ymd).ToList();

        DayList.Children.Add(SectionLabel($"일정 {dayEvents.Count}"));
        if (dayEvents.Count == 0) DayList.Children.Add(EmptyText("일정이 없습니다. 달력 칸을 두 번 눌러 추가하세요."));
        foreach (var e in dayEvents) DayList.Children.Add(EventRow(e, p));

        DayList.Children.Add(SectionLabel($"할 일 {dayTodos.Count(t => !t.Done)}/{dayTodos.Count}"));
        if (dayTodos.Count == 0) DayList.Children.Add(EmptyText("할 일이 없습니다."));
        foreach (var t in dayTodos) DayList.Children.Add(TodoRow(t, p));
    }

    static TextBlock SectionLabel(string text) => new()
    {
        Text = text,
        FontSize = 12,
        FontWeight = FontWeights.SemiBold,
        Foreground = Palette.B(ThemeManager.Current.Sub),
        Margin = new Thickness(0, 12, 0, 4),
    };

    static TextBlock EmptyText(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = Palette.B(ThemeManager.Current.Faint),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(8, 2, 0, 4),
    };

    UIElement EventRow(CalEvent e, Palette p)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = Palette.B(e.DisplayColor), Margin = new Thickness(0, 0, 10, 0) };
        grid.Children.Add(bar);

        var info = new StackPanel();
        Grid.SetColumn(info, 1);
        info.Children.Add(new TextBlock { Text = e.Label, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Palette.B(p.Text), TextWrapping = TextWrapping.Wrap });
        var when = e.StartDate == e.EndDate ? e.TimeText : $"{DateUtil.Korean(e.StartDate)} ~ {DateUtil.Korean(e.EndDate)} {(e.AllDay ? "" : e.TimeText)}";
        var meta = $"{when} · {e.GroupName}{(e.IsRepeating ? " · 반복" : "")}";
        info.Children.Add(new TextBlock { Text = meta, FontSize = 12, Foreground = Palette.B(p.Sub), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        if (!string.IsNullOrWhiteSpace(e.Location))
            info.Children.Add(new TextBlock { Text = "📍 " + e.Location, FontSize = 12, Foreground = Palette.B(p.Sub), TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrWhiteSpace(e.Memo))
            info.Children.Add(new TextBlock { Text = e.Memo, FontSize = 12, Foreground = Palette.B(p.Faint), TextWrapping = TextWrapping.Wrap, MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis });
        grid.Children.Add(info);

        var btn = new Button { Style = (Style)FindResource("RowButton"), Content = grid, Margin = new Thickness(0, 0, 0, 2) };
        btn.Click += (_, _) => OpenEventEditor(e, null);
        return btn;
    }

    UIElement TodoRow(TodoItem t, Palette p)
    {
        var dock = new DockPanel();
        var check = new CheckBox { IsChecked = t.Done, VerticalAlignment = VerticalAlignment.Center, ToolTip = "완료" };
        check.Click += async (_, _) =>
        {
            try
            {
                await ApiClient.Instance.SetTodoDone(t.Id, check.IsChecked == true);
                t.Done = check.IsChecked == true;
                Session.NotifyDataChanged();
            }
            catch (ApiException ex)
            {
                check.IsChecked = t.Done;
                MessageBox.Show(ex.Message, AppInfo.DisplayName);
            }
        };
        DockPanel.SetDock(check, Dock.Left);
        dock.Children.Add(check);
        var title = new TextBlock
        {
            Text = $"{t.IconGlyph} {t.Title}",
            FontSize = 14,
            Foreground = Palette.B(t.Done ? p.Faint : p.Text),
            TextDecorations = t.Done ? TextDecorations.Strikethrough : null,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var btn = new Button { Style = (Style)FindResource("RowButton"), Content = title, Padding = new Thickness(0) };
        btn.Click += (_, _) => OpenTodoEditor(t, null);
        dock.Children.Add(btn);
        return new Border { Child = dock, Margin = new Thickness(4, 0, 0, 2) };
    }

    // ------------------------------------------------------------ 알림

    public void SetUnread(int count) => NotiTab.Header = count > 0 ? $"알림 ({count})" : "알림";

    async Task LoadNotifications()
    {
        NotificationsResult r;
        try { r = await ApiClient.Instance.Notifications(); }
        catch (ApiException) { return; }
        var p = ThemeManager.Current;
        SetUnread(r.Unread + r.Invitations.Count);
        NotiList.Children.Clear();

        foreach (var inv in r.Invitations)
        {
            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            box.Children.Add(new TextBlock { Text = $"'{inv.GroupName}' 그룹 초대", FontWeight = FontWeights.SemiBold, Foreground = Palette.B(p.Text) });
            box.Children.Add(new TextBlock { Text = $"{inv.InviterName}님이 초대했습니다 · {DateUtil.Relative(inv.CreatedAt)}", FontSize = 12, Foreground = Palette.B(p.Sub) });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var accept = new Button { Content = "수락", Style = (Style)FindResource("AccentButtonStyle"), Margin = new Thickness(0, 0, 6, 0) };
            var decline = new Button { Content = "거절" };
            accept.Click += async (_, _) => await Act(() => ApiClient.Instance.AcceptInvitation(inv.Id), meta: true);
            decline.Click += async (_, _) => await Act(() => ApiClient.Instance.DeclineInvitation(inv.Id));
            buttons.Children.Add(accept);
            buttons.Children.Add(decline);
            box.Children.Add(buttons);
            NotiList.Children.Add(new Border { Child = box, Background = Palette.B(p.Chip), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 8) });
        }

        if (r.Notifications.Count == 0 && r.Invitations.Count == 0) NotiList.Children.Add(EmptyText("알림이 없습니다."));
        foreach (var n in r.Notifications)
        {
            var box = new StackPanel();
            var head = new DockPanel();
            if (n.IsUnread)
            {
                var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Palette.B(p.Primary), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(dot, Dock.Left);
                head.Children.Add(dot);
            }
            var when = new TextBlock { Text = n.When, FontSize = 11, Foreground = Palette.B(p.Faint), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(when, Dock.Right);
            head.Children.Add(when);
            head.Children.Add(new TextBlock { Text = n.Title, FontWeight = n.IsUnread ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Palette.B(p.Text), TextTrimming = TextTrimming.CharacterEllipsis });
            box.Children.Add(head);
            if (!string.IsNullOrEmpty(n.Body))
                box.Children.Add(new TextBlock { Text = n.Body, FontSize = 12, Foreground = Palette.B(p.Sub), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var btn = new Button { Style = (Style)FindResource("RowButton"), Content = box, Margin = new Thickness(0, 0, 0, 2) };
            btn.Click += async (_, _) =>
            {
                if (n.IsUnread) await Act(() => ApiClient.Instance.ReadNotification(n.Id));
                // 알림 주소에 날짜가 있으면 그날로 (/main?date=YYYY-MM-DD)
                var m = System.Text.RegularExpressions.Regex.Match(n.Url ?? "", @"date=(\d{4}-\d{2}-\d{2})");
                if (m.Success) GoTo(m.Groups[1].Value);
            };
            NotiList.Children.Add(btn);
        }
    }

    async Task Act(Func<Task> action, bool meta = false)
    {
        try
        {
            await action();
            if (meta)
            {
                await Session.RefreshMetaAsync();
                FillHeader();
                Session.NotifyDataChanged();
            }
            await LoadNotifications();
        }
        catch (ApiException ex) { MessageBox.Show(ex.Message, AppInfo.DisplayName); }
    }

    async void OnReadAll(object sender, RoutedEventArgs e) => await Act(() => ApiClient.Instance.ReadAllNotifications());

    async void OnClearNotifications(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("알림을 모두 지울까요?", AppInfo.DisplayName, MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            await Act(() => ApiClient.Instance.ClearNotifications());
    }

    // ------------------------------------------------------------ 편집 창

    void OpenEventEditor(CalEvent? e, string? date)
    {
        if (Session.Groups.Count == 0)
        {
            MessageBox.Show("일정을 넣을 캘린더(그룹)가 없습니다.", AppInfo.DisplayName);
            return;
        }
        var w = new EventEditorWindow(e, date ?? Calendar.SelectedDate) { Owner = this };
        if (w.ShowDialog() == true) Session.NotifyDataChanged();
    }

    void OpenTodoEditor(TodoItem? t, string? date)
    {
        var w = new TodoEditorWindow(t, date ?? Calendar.SelectedDate) { Owner = this };
        if (w.ShowDialog() == true) Session.NotifyDataChanged();
    }

    void OnNewEvent(object sender, RoutedEventArgs e) => OpenEventEditor(null, Calendar.SelectedDate);
    void OnNewTodo(object sender, RoutedEventArgs e) => OpenTodoEditor(null, Calendar.SelectedDate);
    void OnNewEventForDay(object sender, RoutedEventArgs e) => OpenEventEditor(null, Calendar.SelectedDate);
    void OnNewTodoForDay(object sender, RoutedEventArgs e) => OpenTodoEditor(null, Calendar.SelectedDate);
    void OnPrev(object sender, RoutedEventArgs e) => Move(-1);
    void OnNext(object sender, RoutedEventArgs e) => Move(1);
    void OnToday(object sender, RoutedEventArgs e) => GoTo(DateUtil.Today);
    async void OnRefresh(object sender, RoutedEventArgs e) => await ReloadAll();
    void OnOpenWeb(object sender, RoutedEventArgs e) => Shell.Open($"{ApiClient.WebUrl}/main");

    void OnSearch(object sender, RoutedEventArgs e)
    {
        var w = new SearchWindow { Owner = this };
        w.Picked += GoTo;
        w.Show();
    }

    void OnSettings(object sender, RoutedEventArgs e)
    {
        var w = new SettingsWindow { Owner = this };
        w.ShowDialog();
        FillHeader();
        _ = LoadMonth();
    }

    void OnWidgetMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = WidgetButton };
        foreach (var kind in WidgetKinds.All)
        {
            var item = new MenuItem { Header = $"{kind.Title} 추가", ToolTip = kind.Description };
            item.Click += (_, _) => WidgetManager.Add(kind.Name);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var toggle = new MenuItem { Header = "위젯 모두 보이기/숨기기" };
        toggle.Click += (_, _) => WidgetManager.ToggleAll();
        menu.Items.Add(toggle);
        menu.IsOpen = true;
    }
}
