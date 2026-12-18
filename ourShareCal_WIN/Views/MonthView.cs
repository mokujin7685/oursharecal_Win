using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>한 주에 놓인 일정 조각 (막대 한 줄)</summary>
public record WeekSegment(CalEvent Event, int StartCol, int EndCol, int Lane, bool ContinuesLeft, bool ContinuesRight);

public static class Lanes
{
    /// <summary>
    /// 한 주(weekStart ~ +6)의 일정을 줄(lane)에 배치한다.
    ///   먼저 시작하는 것, 길게 이어지는 것, 종일인 것 순으로 위 줄부터 빈 곳에 넣는다.
    /// </summary>
    public static List<WeekSegment> Layout(IEnumerable<CalEvent> events, DateTime weekStart)
    {
        var ws = DateUtil.Ymd(weekStart);
        var we = DateUtil.Ymd(weekStart.AddDays(6));
        var items = events
            .Where(e => string.CompareOrdinal(e.StartDate, we) <= 0 && string.CompareOrdinal(e.EndDate, ws) >= 0)
            .Select(e =>
            {
                var s = string.CompareOrdinal(e.StartDate, ws) < 0 ? ws : e.StartDate;
                var en = string.CompareOrdinal(e.EndDate, we) > 0 ? we : e.EndDate;
                return (e, start: DateUtil.DiffDays(ws, s), end: DateUtil.DiffDays(ws, en));
            })
            .OrderBy(x => x.start)
            .ThenByDescending(x => x.end - x.start)
            .ThenByDescending(x => x.e.AllDay)
            .ThenBy(x => x.e.StartTime ?? "", StringComparer.Ordinal)
            .ThenBy(x => x.e.Id);

        var laneEnds = new List<int>();
        var result = new List<WeekSegment>();
        foreach (var (e, start, end) in items)
        {
            int lane = laneEnds.FindIndex(last => last < start);
            if (lane < 0)
            {
                lane = laneEnds.Count;
                laneEnds.Add(end);
            }
            else laneEnds[lane] = end;
            result.Add(new WeekSegment(e, start, end, lane,
                string.CompareOrdinal(e.StartDate, ws) < 0, string.CompareOrdinal(e.EndDate, we) > 0));
        }
        return result;
    }
}

/// <summary>
/// 달력 (6주 × 7일). 일정은 날짜 칸 위에 막대로 이어 그린다.
///   클릭 = 날짜 고르기, 더블클릭 = 새 일정, 막대 클릭 = 일정 열기
/// </summary>
public class MonthView : Grid
{
    const double DayHeaderHeight = 24;
    const double LaneHeight = 20;

    public int Year { get; private set; } = DateTime.Today.Year;
    public int Month { get; private set; } = DateTime.Today.Month;
    public string SelectedDate { get; private set; } = DateUtil.Today;
    List<CalEvent> events = [];
    List<TodoItem> todos = [];

    public event Action<string>? DayClicked;
    public event Action<string>? DayDoubleClicked;
    public event Action<CalEvent>? EventClicked;

    public MonthView()
    {
        SizeChanged += (_, e) =>
        {
            if (Math.Abs(e.PreviousSize.Height - e.NewSize.Height) > 1) Render();
        };
        ThemeManager.Changed += Render;
    }

    public DateTime GridStart => DateUtil.MonthGridStart(Year, Month, Session.WeekStart);
    public DateTime GridEnd => GridStart.AddDays(41);

    public void SetMonth(int year, int month)
    {
        Year = year;
        Month = month;
    }

    public void SetData(List<CalEvent> ev, List<TodoItem> td)
    {
        events = ev;
        todos = td;
        Render();
    }

    public void Select(string ymd)
    {
        SelectedDate = ymd;
        Render();
    }

    public void Render()
    {
        Children.Clear();
        RowDefinitions.Clear();
        for (int i = 0; i < 6; i++) RowDefinitions.Add(new RowDefinition());

        double rowHeight = ActualHeight > 0 ? ActualHeight / 6 : 110;
        int maxLanes = Math.Max(1, (int)((rowHeight - DayHeaderHeight - 4) / LaneHeight));
        var p = ThemeManager.Current;
        var visible = Session.Visible(events).ToList();
        var todoByDate = todos.GroupBy(t => t.Date).ToDictionary(g => g.Key, g => g.ToList());

        var start = GridStart;
        for (int w = 0; w < 6; w++)
        {
            var weekStart = start.AddDays(w * 7);
            var week = new Grid();
            for (int c = 0; c < 7; c++) week.ColumnDefinitions.Add(new ColumnDefinition());
            week.RowDefinitions.Add(new RowDefinition { Height = new GridLength(DayHeaderHeight) });
            for (int l = 0; l < maxLanes; l++) week.RowDefinitions.Add(new RowDefinition { Height = new GridLength(LaneHeight) });
            week.RowDefinitions.Add(new RowDefinition());

            var segments = Lanes.Layout(visible, weekStart);
            var hidden = new int[7];
            foreach (var s in segments.Where(s => s.Lane >= maxLanes))
                for (int c = s.StartCol; c <= s.EndCol; c++) hidden[c]++;

            // 1) 날짜 칸 (배경·클릭)
            for (int c = 0; c < 7; c++)
            {
                var day = weekStart.AddDays(c);
                var ymd = DateUtil.Ymd(day);
                week.Children.Add(DayCell(day, ymd, c, maxLanes, p, todoByDate.GetValueOrDefault(ymd), hidden[c]));
            }

            // 2) 일정 막대
            foreach (var s in segments.Where(s => s.Lane < maxLanes))
            {
                var bar = Bar(s, p);
                SetRow(bar, s.Lane + 1);
                SetColumn(bar, s.StartCol);
                SetColumnSpan(bar, s.EndCol - s.StartCol + 1);
                week.Children.Add(bar);
            }

            SetRow(week, w);
            Children.Add(week);
        }
    }

    UIElement DayCell(DateTime day, string ymd, int col, int maxLanes, Palette p, List<TodoItem>? dayTodos, int hiddenCount)
    {
        bool inMonth = day.Month == Month;
        bool isToday = ymd == DateUtil.Today;
        bool isSelected = ymd == SelectedDate;
        var holiday = Holidays.NameOf(day);

        var cell = new Border
        {
            BorderBrush = Palette.B(p.Border),
            BorderThickness = new Thickness(col == 0 ? 0 : 0.5, 0.5, 0, 0),
            Background = isSelected ? Palette.Alpha(p.Primary, 0.08) : Brushes.Transparent,
            Cursor = Cursors.Hand,
        };
        SetRowSpan(cell, maxLanes + 2);
        SetColumn(cell, col);
        cell.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) DayDoubleClicked?.Invoke(ymd);
            else DayClicked?.Invoke(ymd);
        };

        var dock = new DockPanel { LastChildFill = true, Margin = new Thickness(4, 2, 4, 2) };

        // 날짜 숫자 (오늘은 동그라미)
        var numColor = holiday != null || day.DayOfWeek == DayOfWeek.Sunday ? p.Sunday
            : day.DayOfWeek == DayOfWeek.Saturday ? p.Saturday : p.Text;
        var num = new TextBlock
        {
            Text = day.Day.ToString(),
            FontSize = 12.5,
            FontWeight = isToday ? FontWeights.Bold : FontWeights.SemiBold,
            Foreground = isToday ? Palette.B(p.PrimaryFg) : Palette.B(numColor),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var numHost = new Border
        {
            Width = 22,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = isToday ? Palette.B(p.Primary) : Brushes.Transparent,
            Child = num,
            Opacity = inMonth ? 1 : 0.4,
        };
        var header = new DockPanel { Height = DayHeaderHeight - 4 };
        DockPanel.SetDock(numHost, Dock.Left);
        header.Children.Add(numHost);

        // 할 일 개수 (남은 것)
        if (dayTodos is { Count: > 0 })
        {
            int left = dayTodos.Count(t => !t.Done);
            var t = new TextBlock
            {
                Text = left > 0 ? $"✿{left}" : "✓",
                FontSize = 10.5,
                Foreground = Palette.B(left > 0 ? p.Primary : p.Ok),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0),
                Opacity = inMonth ? 1 : 0.4,
                ToolTip = string.Join("\n", dayTodos.Select(x => (x.Done ? "✓ " : "· ") + x.Title)),
            };
            DockPanel.SetDock(t, Dock.Right);
            header.Children.Add(t);
        }

        var sub = holiday ?? (AppSettings.Current.ShowLunar && (day.Day == 1 || day.Day == 15) ? DateUtil.SolarToLunarText(day) : null);
        if (sub != null)
        {
            header.Children.Add(new TextBlock
            {
                Text = holiday ?? $"음 {sub}",
                FontSize = 10,
                Foreground = Palette.B(holiday != null ? p.Sunday : p.Faint),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(3, 0, 0, 0),
                Opacity = inMonth ? 1 : 0.5,
            });
        }

        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);

        if (hiddenCount > 0)
        {
            var more = new TextBlock
            {
                Text = $"+{hiddenCount}",
                FontSize = 10.5,
                Foreground = Palette.B(p.Sub),
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            dock.Children.Add(more);
        }
        else dock.Children.Add(new Border());

        cell.Child = dock;
        return cell;
    }

    FrameworkElement Bar(WeekSegment s, Palette p)
    {
        var e = s.Event;
        var color = Palette.C(e.DisplayColor);
        bool spans = e.AllDay || e.StartDate != e.EndDate;
        bool past = string.CompareOrdinal(e.EndDate, DateUtil.Today) < 0;

        FrameworkElement content;
        if (spans)
        {
            // 종일·여러 날: 색 막대
            content = new Border
            {
                Background = Palette.B(color),
                CornerRadius = new CornerRadius(s.ContinuesLeft ? 0 : 4, s.ContinuesRight ? 0 : 4, s.ContinuesRight ? 0 : 4, s.ContinuesLeft ? 0 : 4),
                Padding = new Thickness(5, 0, 5, 0),
                Child = new TextBlock
                {
                    Text = e.Label,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Palette.B(Palette.ReadableOn(color)),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
        }
        else
        {
            // 시간 일정: 점 + 시각 + 제목
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 0, 3, 0) };
            row.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = Palette.B(color), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = e.StartTime ?? "", FontSize = 10.5, Foreground = Palette.B(p.Sub), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = e.Label, FontSize = 11.5, Foreground = Palette.B(p.Text), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            content = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(4), Child = row };
        }

        content.Margin = new Thickness(s.ContinuesLeft ? 0 : 2, 1, s.ContinuesRight ? 0 : 2, 1);
        content.Cursor = Cursors.Hand;
        content.Opacity = past ? 0.55 : 1;
        content.ToolTip = $"{e.Label}\n{(e.StartDate == e.EndDate ? DateUtil.Korean(e.StartDate) : $"{DateUtil.Korean(e.StartDate)} ~ {DateUtil.Korean(e.EndDate)}")} {e.TimeText}\n{e.GroupName}";
        content.MouseLeftButtonDown += (_, ev) =>
        {
            ev.Handled = true;
            EventClicked?.Invoke(e);
        };
        return content;
    }
}
