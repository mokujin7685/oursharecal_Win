using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;
using ourShareCal_WIN.Views;

namespace ourShareCal_WIN.Widgets;

/// <summary>위젯 색 (Android 위젯 KIT 과 같은 값)</summary>
public record WidgetPalette(Color Bg, Color Text, Color Muted, Color Primary, Color Line, Color Today, Color Sunday, Color Saturday, Color Dim, Color Ok, Color Chip)
{
    public static readonly WidgetPalette Light = new(Palette.C("#FFFFFF"), Palette.C("#111827"), Palette.C("#6B7280"), Palette.C("#4F7CFF"), Palette.C("#EEF0F4"),
        Palette.C("#1A4F7CFF"), Palette.C("#DC2626"), Palette.C("#2563EB"), Palette.C("#C4C7CE"), Palette.C("#059669"), Palette.C("#F3F4F6"));
    public static readonly WidgetPalette Dark = new(Palette.C("#1C1C1E"), Palette.C("#F5F5F5"), Palette.C("#A3A3A3"), Palette.C("#7DA7FF"), Palette.C("#1FFFFFFF"),
        Palette.C("#267DA7FF"), Palette.C("#FF7B7B"), Palette.C("#7DA7FF"), Palette.C("#5C5C5C"), Palette.C("#34D399"), Palette.C("#2C2C2E"));

    public static WidgetPalette Of(string setting)
    {
        var scheme = setting is "light" or "dark" ? setting : ThemeManager.Current.Name;
        return scheme == "dark" ? Dark : Light;
    }
}

public record WidgetKind(string Name, string Title, string Description, double Width, double Height, bool Pager, Func<WidgetContent> Create);

public static class WidgetKinds
{
    public static readonly WidgetKind[] All =
    [
        new("Today", "오늘 한눈에", "오늘 날짜와 오늘 일정, 남은 할 일", 300, 260, false, () => new TodayWidget()),
        new("Agenda", "다가오는 일정", "오늘부터 2주 동안의 일정 목록", 320, 420, false, () => new AgendaWidget()),
        new("Todo", "할 일 체크", "오늘 할 일 (눌러서 완료)", 300, 300, false, () => new TodoWidget()),
        new("Week", "주간 일정", "한 주 7일 일정 (‹ › 로 이동)", 660, 230, true, () => new WeekWidget()),
        new("Month", "달력", "한 달 달력과 일정 표시 (‹ › 로 이동)", 360, 360, true, () => new MonthWidget()),
    ];

    public static WidgetKind Of(string name) => All.FirstOrDefault(k => k.Name == name) ?? All[0];
}

/// <summary>위젯 내용. LoadAsync 로 데이터를 받고 Build 로 그린다.</summary>
public abstract class WidgetContent
{
    protected WidgetConfig Config = null!;
    protected WidgetPalette C = WidgetPalette.Light;
    public bool Stale { get; protected set; }

    /// <summary>머리글 제목 (주·달 위젯은 보고 있는 기간)</summary>
    public virtual string Header => "";

    public void Init(WidgetConfig config) => Config = config;

    public abstract Task LoadAsync();
    public abstract UIElement Build(WidgetPalette palette);

    // ---- 그리기 도우미 ----
    protected TextBlock T(string text, double size = 13, Color? color = null, FontWeight? weight = null) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = Palette.B(color ?? C.Text),
        FontWeight = weight ?? FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    protected static Border Dot(string? color, double size = 8) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = Palette.B(color),
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 6, 0),
    };

    protected TextBlock Note(string text) => new()
    {
        Text = text,
        FontSize = 12.5,
        Foreground = Palette.B(C.Muted),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 6, 2, 0),
    };

    /// <summary>누르면 앱에서 그날 열기</summary>
    protected static T OpenDay<T>(T el, string ymd) where T : FrameworkElement
    {
        el.Cursor = Cursors.Hand;
        el.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            App.Current.ShowMain(ymd);
        };
        return el;
    }

    protected UIElement EventLine(CalEvent e, bool showDate = false)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Background = Brushes.Transparent };
        var dot = Dot(e.DisplayColor);
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
        var time = T(showDate ? "" : e.AllDay ? "종일" : e.StartTime ?? "", 11.5, C.Muted);
        time.Width = 40;
        if (!showDate)
        {
            DockPanel.SetDock(time, Dock.Left);
            row.Children.Add(time);
        }
        row.Children.Add(T(e.Label, 13));
        row.ToolTip = $"{e.Label}\n{e.TimeText} · {e.GroupName}{(string.IsNullOrEmpty(e.Location) ? "" : "\n📍 " + e.Location)}";
        return OpenDay(row, string.CompareOrdinal(e.StartDate, DateUtil.Today) < 0 ? DateUtil.Today : e.StartDate);
    }
}

// ============================================================ 오늘 한눈에

public class TodayWidget : WidgetContent
{
    List<CalEvent> events = [];
    List<TodoItem> todos = [];

    public override async Task LoadAsync()
    {
        var today = DateUtil.Today;
        var (ev, s1) = await Session.LoadEventsAsync(today, today, "widget.today");
        var (td, s2) = await Session.LoadTodosAsync(today, today, "widget.today.todos");
        events = Session.Visible(ev).OrderByDescending(e => e.AllDay).ThenBy(e => e.StartTime ?? "", StringComparer.Ordinal).ToList();
        todos = td;
        Stale = s1 || s2;
    }

    public override UIElement Build(WidgetPalette c)
    {
        C = c;
        var now = DateTime.Today;
        var root = new DockPanel();
        var head = new StackPanel();
        var big = new StackPanel { Orientation = Orientation.Horizontal };
        var dayColor = Holidays.NameOf(now) != null || now.DayOfWeek == DayOfWeek.Sunday ? c.Sunday : now.DayOfWeek == DayOfWeek.Saturday ? c.Saturday : c.Text;
        big.Children.Add(T(now.Day.ToString(), 40, dayColor, FontWeights.Bold));
        var side = new StackPanel { Margin = new Thickness(10, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        side.Children.Add(T($"{now.Month}월 · {DateUtil.Weekday(now)}요일", 14, c.Text, FontWeights.SemiBold));
        side.Children.Add(T(Holidays.NameOf(now) ?? $"음력 {DateUtil.SolarToLunarText(now)}", 12, Holidays.NameOf(now) != null ? c.Sunday : c.Muted));
        big.Children.Add(side);
        head.Children.Add(OpenDay(big, DateUtil.Today));

        int left = todos.Count(t => !t.Done);
        if (todos.Count > 0)
            head.Children.Add(T(left > 0 ? $"✿ 남은 할 일 {left}개" : "✓ 오늘 할 일을 모두 끝냈어요", 12, left > 0 ? c.Primary : c.Ok, FontWeights.SemiBold));
        head.Children.Add(new Border { Height = 1, Background = Palette.B(c.Line), Margin = new Thickness(0, 8, 0, 6) });
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var list = new StackPanel();
        if (events.Count == 0) list.Children.Add(Note("오늘 일정이 없습니다."));
        foreach (var e in events) list.Children.Add(EventLine(e));
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden });
        return root;
    }
}

// ============================================================ 다가오는 일정 (2주)

public class AgendaWidget : WidgetContent
{
    List<CalEvent> events = [];
    public override string Header => "다가오는 일정";

    public override async Task LoadAsync()
    {
        var from = DateUtil.Today;
        var (ev, stale) = await Session.LoadEventsAsync(from, DateUtil.AddDays(from, 13), "widget.agenda");
        events = Session.Visible(ev).ToList();
        Stale = stale;
    }

    public override UIElement Build(WidgetPalette c)
    {
        C = c;
        var list = new StackPanel();
        var today = DateUtil.Today;
        // 여러 날 일정은 오늘 이전에 시작했으면 오늘 칸에
        var byDay = events
            .GroupBy(e => string.CompareOrdinal(e.StartDate, today) < 0 ? today : e.StartDate)
            .OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var g in byDay)
        {
            var d = DateUtil.Parse(g.Key);
            var label = g.Key == today ? $"오늘 · {DateUtil.Korean(d)}" : g.Key == DateUtil.AddDays(today, 1) ? $"내일 · {DateUtil.Korean(d)}" : DateUtil.Korean(d);
            var color = Holidays.NameOf(d) != null || d.DayOfWeek == DayOfWeek.Sunday ? c.Sunday : d.DayOfWeek == DayOfWeek.Saturday ? c.Saturday : c.Muted;
            var h = T(label, 12, color, FontWeights.SemiBold);
            h.Margin = new Thickness(0, list.Children.Count == 0 ? 0 : 8, 0, 2);
            list.Children.Add(OpenDay(h, g.Key));
            foreach (var e in g.OrderByDescending(e => e.AllDay).ThenBy(e => e.StartTime ?? "", StringComparer.Ordinal)) list.Children.Add(EventLine(e));
        }
        if (list.Children.Count == 0) list.Children.Add(Note("2주 동안 일정이 없습니다."));
        return new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    }
}

// ============================================================ 할 일 체크

public class TodoWidget : WidgetContent
{
    List<TodoItem> todos = [];
    public override string Header => $"오늘 할 일 {todos.Count(t => t.Done)}/{todos.Count}";

    public override async Task LoadAsync()
    {
        var today = DateUtil.Today;
        var (td, stale) = await Session.LoadTodosAsync(today, today, "widget.todo");
        todos = td;
        Stale = stale;
    }

    public override UIElement Build(WidgetPalette c)
    {
        C = c;
        var list = new StackPanel();
        if (todos.Count == 0) list.Children.Add(Note("오늘 할 일이 없습니다.\n앱에서 ＋ 할 일 로 추가하세요."));
        foreach (var t in todos)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var mark = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1.5),
                BorderBrush = Palette.B(t.Done ? c.Ok : c.Dim),
                Background = t.Done ? Palette.B(c.Ok) : Brushes.Transparent,
                Margin = new Thickness(0, 0, 8, 0),
                Child = t.Done ? new TextBlock { Text = "✓", FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
            };
            DockPanel.SetDock(mark, Dock.Left);
            row.Children.Add(mark);
            var title = T($"{t.IconGlyph} {t.Title}", 13.5, t.Done ? c.Muted : c.Text);
            if (t.Done) title.TextDecorations = TextDecorations.Strikethrough;
            row.Children.Add(title);
            row.ToolTip = t.Done ? "눌러서 완료 취소" : "눌러서 완료";
            row.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                try
                {
                    await ApiClient.Instance.SetTodoDone(t.Id, !t.Done);
                    Session.NotifyDataChanged();
                }
                catch (ApiException ex) { MessageBox.Show(ex.Message, AppInfo.DisplayName); }
            };
            list.Children.Add(row);
        }
        return new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    }
}

// ============================================================ 주간

public class WeekWidget : WidgetContent
{
    List<CalEvent> events = [];
    DateTime from;

    public override string Header => Config.Offset == 0 ? "이번 주" : $"{from.Month}월 {from.Day}일 주";

    public override async Task LoadAsync()
    {
        from = DateUtil.WeekStartOf(DateTime.Today, Session.WeekStart).AddDays(Config.Offset * 7);
        var (ev, stale) = await Session.LoadEventsAsync(DateUtil.Ymd(from), DateUtil.Ymd(from.AddDays(6)), $"widget.week.{DateUtil.Ymd(from)}");
        events = Session.Visible(ev).ToList();
        Stale = stale;
    }

    public override UIElement Build(WidgetPalette c)
    {
        C = c;
        var grid = new Grid();
        for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < 7; i++)
        {
            var d = from.AddDays(i);
            var ymd = DateUtil.Ymd(d);
            bool today = ymd == DateUtil.Today;
            var col = new DockPanel { Margin = new Thickness(2, 0, 2, 0) };
            var color = Holidays.NameOf(d) != null || d.DayOfWeek == DayOfWeek.Sunday ? c.Sunday : d.DayOfWeek == DayOfWeek.Saturday ? c.Saturday : c.Text;
            var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            head.Children.Add(T(DateUtil.Weekday(d), 11.5, c.Muted));
            head.Children.Add(T($" {d.Day}", 13, color, FontWeights.Bold));
            var headBox = new Border { Child = head, CornerRadius = new CornerRadius(8), Padding = new Thickness(0, 2, 0, 2), Background = today ? Palette.B(c.Today) : Brushes.Transparent, Margin = new Thickness(0, 0, 0, 4) };
            DockPanel.SetDock(headBox, Dock.Top);
            col.Children.Add(OpenDay(headBox, ymd));

            var list = new StackPanel();
            foreach (var e in events.Where(e => string.CompareOrdinal(e.StartDate, ymd) <= 0 && string.CompareOrdinal(e.EndDate, ymd) >= 0)
                         .OrderByDescending(e => e.AllDay).ThenBy(e => e.StartTime ?? "", StringComparer.Ordinal))
            {
                var color2 = Palette.C(e.DisplayColor);
                var chip = new Border
                {
                    Background = Palette.Alpha(color2, e.AllDay || e.StartDate != e.EndDate ? 1 : 0.25),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(4, 1, 4, 1),
                    Margin = new Thickness(0, 0, 0, 2),
                    Child = T((e.AllDay ? "" : e.StartTime + " ") + e.Label, 11, e.AllDay || e.StartDate != e.EndDate ? Palette.ReadableOn(color2) : c.Text),
                    ToolTip = $"{e.Label}\n{e.TimeText} · {e.GroupName}",
                };
                list.Children.Add(OpenDay(chip, ymd));
            }
            col.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden });
            Grid.SetColumn(col, i);
            grid.Children.Add(col);
        }
        return grid;
    }
}

// ============================================================ 달력

public class MonthWidget : WidgetContent
{
    List<CalEvent> events = [];
    int year, month;

    public override string Header => $"{year}년 {month}월";

    public override async Task LoadAsync()
    {
        var first = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(Config.Offset);
        year = first.Year;
        month = first.Month;
        var start = DateUtil.MonthGridStart(year, month, Session.WeekStart);
        var (ev, stale) = await Session.LoadEventsAsync(DateUtil.Ymd(start), DateUtil.Ymd(start.AddDays(41)), $"widget.month.{year}-{month:00}");
        events = Session.Visible(ev).ToList();
        Stale = stale;
    }

    public override UIElement Build(WidgetPalette c)
    {
        C = c;
        var start = DateUtil.MonthGridStart(year, month, Session.WeekStart);
        var root = new DockPanel();
        var heads = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 2) };
        for (int i = 0; i < 7; i++)
        {
            var d = start.AddDays(i);
            var t = T(DateUtil.Weekday(d), 11, d.DayOfWeek == DayOfWeek.Sunday ? c.Sunday : d.DayOfWeek == DayOfWeek.Saturday ? c.Saturday : c.Muted, FontWeights.SemiBold);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            heads.Children.Add(t);
        }
        DockPanel.SetDock(heads, Dock.Top);
        root.Children.Add(heads);

        var grid = new UniformGrid { Columns = 7, Rows = 6 };
        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            var ymd = DateUtil.Ymd(d);
            bool inMonth = d.Month == month;
            bool today = ymd == DateUtil.Today;
            var dayEvents = events.Where(e => string.CompareOrdinal(e.StartDate, ymd) <= 0 && string.CompareOrdinal(e.EndDate, ymd) >= 0).ToList();
            var color = Holidays.NameOf(d) != null || d.DayOfWeek == DayOfWeek.Sunday ? c.Sunday : d.DayOfWeek == DayOfWeek.Saturday ? c.Saturday : c.Text;

            var cell = new StackPanel { Opacity = inMonth ? 1 : 0.35 };
            var num = T(d.Day.ToString(), 12, today ? Colors.White : color, today ? FontWeights.Bold : FontWeights.SemiBold);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(new Border
            {
                Width = 22,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = today ? Palette.B(c.Primary) : Brushes.Transparent,
                Child = num,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            // 일정 색 점 (최대 3개)
            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 6, Margin = new Thickness(0, 1, 0, 0) };
            foreach (var e in dayEvents.Take(3))
            {
                var dot = Dot(e.DisplayColor, 5);
                dot.Margin = new Thickness(1, 0, 1, 0);
                dots.Children.Add(dot);
            }
            cell.Children.Add(dots);
            var host = new Border { Child = cell, Background = Brushes.Transparent, CornerRadius = new CornerRadius(6) };
            if (dayEvents.Count > 0) host.ToolTip = string.Join("\n", dayEvents.Select(e => $"{(e.AllDay ? "종일" : e.StartTime)} {e.Label}"));
            grid.Children.Add(OpenDay(host, ymd));
        }
        root.Children.Add(grid);
        return root;
    }
}
