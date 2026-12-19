using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>
/// 할 일 표시 (웹 TodoMark): 꽃(꽃잎 5 + 가운데) 또는 별. 끝낸 비율만큼 부채꼴로 채운다.
/// </summary>
public class TodoMark : FrameworkElement
{
    readonly string icon;
    readonly int done, total;

    public TodoMark(string icon, int done, int total, double size)
    {
        this.icon = icon;
        this.done = done;
        this.total = total;
        Width = Height = size;
        IsHitTestVisible = false;
    }

    public static Color ColorOf(string icon) => Palette.C(icon == "star" ? "#F59E0B" : "#EC4899");

    protected override void OnRender(DrawingContext dc)
    {
        var s = Width / 24.0;
        dc.PushTransform(new ScaleTransform(s, s));
        var color = ColorOf(icon);
        var shape = Shape();
        var ratio = total == 0 ? 0 : (double)done / total;
        dc.DrawGeometry(Palette.B(Palette.WithAlpha(color, 0.22)), new Pen(Palette.B(Palette.WithAlpha(color, 0.55)), 1), shape);
        if (ratio > 0)
        {
            Geometry fill = ratio >= 1 ? shape : Geometry.Combine(shape, Pie(ratio), GeometryCombineMode.Intersect, null);
            dc.DrawGeometry(Palette.B(color), null, fill);
        }
        if (icon != "star")
            dc.DrawEllipse(Palette.B(ratio >= 1 ? Palette.C("#FDE68A") : ThemeManager.Current.Tile), null, new Point(12, 12), 3.4, 3.4);
        dc.Pop();
    }

    Geometry Shape()
    {
        if (icon == "star")
            return Geometry.Parse("M12 2.5l2.9 6.1 6.6.8-4.9 4.6 1.3 6.6L12 17.3l-5.9 3.3 1.3-6.6-4.9-4.6 6.6-.8z");
        var g = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (int i = 0; i < 5; i++)
        {
            var a = -Math.PI / 2 + i * 2 * Math.PI / 5;
            g.Children.Add(new EllipseGeometry(new Point(12 + 5.6 * Math.Cos(a), 12 + 5.6 * Math.Sin(a)), 4.6, 4.6));
        }
        g.Children.Add(new EllipseGeometry(new Point(12, 12), 3.4, 3.4));
        return g.GetOutlinedPathGeometry();
    }

    static Geometry Pie(double ratio)
    {
        var a = -Math.PI / 2 + ratio * 2 * Math.PI;
        var fig = new PathFigure { StartPoint = new Point(12, 12), IsClosed = true };
        fig.Segments.Add(new LineSegment(new Point(12, -2), true));
        fig.Segments.Add(new ArcSegment(new Point(12 + 14 * Math.Cos(a), 12 + 14 * Math.Sin(a)), new Size(14, 14), 0, ratio > 0.5, SweepDirection.Clockwise, true));
        return new PathGeometry([fig]);
    }
}

/// <summary>
/// 달력 (웹 CalendarGrid.js): 6주가 보이고 마우스 휠로 한 주씩 넘긴다.
///   칸 위쪽 = 날짜 숫자(오늘·고른 날 파스텔 동그라미) + 공휴일/음력, 그 아래 일정 막대, 넘치면 '+n'.
///   고른 날을 한 번 더 누르면 그날 일정 목록(DayOpened). 막대 = 일정 열기, 오른쪽 클릭 = Quick 메뉴.
/// </summary>
public class CalendarGrid : Grid
{
    const double HeaderH = 40, BarH = 16, BarGap = 1, MoreH = 12;
    static readonly string[] Names = ["일", "월", "화", "수", "목", "금", "토"];

    public DateTime Anchor { get; private set; }
    public string Selected { get; private set; } = DateUtil.Today;
    List<CalEvent> events = [];
    List<TodoItem> todos = [];
    readonly Grid weeks = new();
    readonly Grid head = new() { Height = 32 };
    int lanesFit = 3;

    public event Action<string>? DaySelected;
    public event Action<string>? DayOpened;
    public event Action<string>? DayNew;
    public event Action<CalEvent, string>? EventClicked;
    public event Action<string, FrameworkElement>? DayRightClick;
    /// <summary>보이는 범위가 바뀜 → 데이터 다시 불러오기</summary>
    public event Action? RangeChanged;

    public CalendarGrid()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        Children.Add(head);
        SetRow(weeks, 1);
        Children.Add(weeks);
        ClipToBounds = true;
        Background = Brushes.Transparent;
        Anchor = DateUtil.MonthGridStart(DateTime.Today.Year, DateTime.Today.Month, Session.WeekStart);
        weeks.SizeChanged += (_, e) =>
        {
            var fit = Math.Max(1, (int)Math.Floor((e.NewSize.Height / 6 - HeaderH - MoreH) / (BarH + BarGap)));
            if (fit != lanesFit) { lanesFit = fit; Render(); }
        };
        PreviewMouseWheel += (_, e) =>
        {
            if (Modal.IsOpen) return;
            Scroll(e.Delta > 0 ? -1 : 1);
            e.Handled = true;
        };
    }

    /// <summary>지금 보이는 달 (세 번째 주 기준)</summary>
    public DateTime FocusMonth { get { var d = Anchor.AddDays(14); return new DateTime(d.Year, d.Month, 1); } }
    public string RangeFrom => DateUtil.Ymd(Anchor);
    public string RangeTo => DateUtil.Ymd(Anchor.AddDays(41));

    public void Scroll(int weeksBy)
    {
        Anchor = Anchor.AddDays(7 * weeksBy);
        Render();
        RangeChanged?.Invoke();
    }

    public void ShowMonth(int year, int month)
    {
        Anchor = DateUtil.MonthGridStart(year, month, Session.WeekStart);
        Render();
        RangeChanged?.Invoke();
    }

    public void MoveMonth(int delta)
    {
        var f = FocusMonth.AddMonths(delta);
        ShowMonth(f.Year, f.Month);
    }

    public void Select(string ymd, bool scrollIntoView = true)
    {
        Selected = ymd;
        if (scrollIntoView)
        {
            var d = DateUtil.Parse(ymd);
            if (d < Anchor || d > Anchor.AddDays(41)) { ShowMonth(d.Year, d.Month); return; }
        }
        Render();
    }

    public void SetData(List<CalEvent> ev, List<TodoItem> td)
    {
        events = ev;
        todos = td;
        Render();
    }

    public void Render()
    {
        var p = ThemeManager.Current;
        var weekStart = Session.WeekStart;
        // 요일 머리
        head.Children.Clear();
        head.ColumnDefinitions.Clear();
        for (int c = 0; c < 7; c++)
        {
            head.ColumnDefinitions.Add(new ColumnDefinition());
            var dow = (c + (weekStart == "mon" ? 1 : 0)) % 7;
            var t = K.T(Names[dow], 12, dow == 0 ? p.Sunday : dow == 6 ? p.Saturday : p.MutedFg, FontWeights.SemiBold).Center();
            SetColumn(t, c);
            head.Children.Add(t);
        }

        weeks.Children.Clear();
        weeks.RowDefinitions.Clear();
        var focus = FocusMonth;
        var visible = Session.Visible(events).ToList();
        for (int w = 0; w < 6; w++)
        {
            weeks.RowDefinitions.Add(new RowDefinition());
            var row = Week(Anchor.AddDays(7 * w), visible, focus, p);
            SetRow(row, w);
            weeks.Children.Add(row);
        }
    }

    Grid Week(DateTime start, List<CalEvent> visible, DateTime focus, Palette p)
    {
        var g = new Grid { ClipToBounds = true };
        for (int c = 0; c < 7; c++) g.ColumnDefinitions.Add(new ColumnDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderH) });
        for (int l = 0; l < lanesFit; l++) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarH + BarGap) });
        g.RowDefinitions.Add(new RowDefinition());
        // 위쪽 구분선
        var top = new Border { BorderBrush = Palette.B(p.Border), BorderThickness = new Thickness(0, 1, 0, 0), IsHitTestVisible = false };
        SetColumnSpan(top, 7);
        SetRowSpan(top, lanesFit + 2);

        var segs = Lanes.Layout(visible, start);
        var hidden = new int[7];
        foreach (var s in segs.Where(s => s.Lane >= lanesFit))
            for (int c = s.StartCol; c <= s.EndCol; c++) hidden[c]++;

        var today = DateUtil.Today;
        for (int c = 0; c < 7; c++)
        {
            var d = start.AddDays(c);
            var ymd = DateUtil.Ymd(d);
            g.Children.Add(Cell(d, ymd, c, d.Month != focus.Month, ymd == today, ymd == Selected, hidden[c], p));
        }
        g.Children.Add(top);

        foreach (var s in segs.Where(s => s.Lane < lanesFit))
        {
            var bar = Bar(s, p);
            SetColumn(bar, s.StartCol);
            SetColumnSpan(bar, s.EndCol - s.StartCol + 1);
            SetRow(bar, 1 + s.Lane);
            g.Children.Add(bar);
        }
        return g;
    }

    UIElement Cell(DateTime d, string ymd, int col, bool dim, bool isToday, bool selected, int hidden, Palette p)
    {
        var holiday = Holidays.NameOf(d);
        string? lunar = null;
        var every = Session.LunarEvery;
        if (every > 0 && holiday == null)
        {
            var lt = DateUtil.SolarToLunarText(d);
            if (lt != null && int.TryParse(lt.Split('.')[1], out var lday) && (every == 1 || lday == 1 || lday % every == 0)) lunar = lt;
        }
        var dow = (int)d.DayOfWeek;
        var numColor = isToday || selected ? p.Blue.Fg : holiday != null || dow == 0 ? p.Sunday : dow == 6 ? p.Saturday : p.Fg;
        var circle = new Border
        {
            MinWidth = 24,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(4, 0, 4, 0),
            Background = isToday || selected ? Palette.B(p.Blue.Bg) : Brushes.Transparent,
            BorderBrush = selected ? Palette.B(p.Blue.Sub) : null,
            BorderThickness = new Thickness(selected ? 2 : 0),
            Child = K.T(d.Day == 1 ? $"{d.Month}.1" : d.Day.ToString(), 13, numColor, FontWeights.SemiBold).Center(),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var numHost = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        numHost.Children.Add(circle);
        if (selected) numHost.Children.Add(Burst(p));

        var top = K.Col(0, numHost,
            K.T(holiday ?? lunar ?? "", 9, holiday != null ? p.Sunday : Palette.WithAlpha(p.MutedFg, 0.7)).Center());
        top.Margin = new Thickness(2, 4, 2, 0);
        top.Opacity = dim ? 0.35 : 1;

        var inner = new Grid();
        inner.Children.Add(top);
        // 할 일 표시 (오른쪽 위)
        var dayTodos = todos.Where(t => t.Date == ymd).ToList();
        if (dayTodos.Count > 0)
        {
            var marks = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 1, 0), Opacity = dim ? 0.35 : 1 };
            var size = Math.Clamp(ActualWidth / 7 * 0.32, 20, 38);
            size = Math.Min(size, 26);
            foreach (var grp in dayTodos.GroupBy(t => t.Icon == "star" ? "star" : "flower"))
                marks.Children.Add(new TodoMark(grp.Key, grp.Count(t => t.Done), grp.Count(), size));
            inner.Children.Add(marks);
        }
        if (hidden > 0)
        {
            var more = K.T($"+{hidden}", 9, p.MutedFg);
            more.VerticalAlignment = VerticalAlignment.Bottom;
            more.Margin = new Thickness(3, 0, 0, 1);
            inner.Children.Add(more);
        }

        var cell = new Clickable
        {
            Child = inner,
            Background = Brushes.Transparent,
            Hover = Palette.B(Palette.WithAlpha(p.Muted, 0.6)),
            Pressed = Palette.B(p.Muted),
        };
        cell.Click += () =>
        {
            if (Selected == ymd) DayOpened?.Invoke(ymd);
            else { Selected = ymd; Render(); DaySelected?.Invoke(ymd); }
        };
        cell.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { DayNew?.Invoke(ymd); e.Handled = true; } };
        cell.RightClick += () => DayRightClick?.Invoke(ymd, cell);
        SetColumn(cell, col);
        SetRowSpan(cell, lanesFit + 2);
        return cell;
    }

    /// <summary>고른 날: 숫자 왼쪽 위 강조선 세 줄 깜박임 (라이트 진한 빨강 / 다크 밝은 노랑)</summary>
    static UIElement Burst(Palette p)
    {
        // 웹 TapBurst 와 같은 세 줄 (viewBox 13×13), 크기는 22px 로 키움
        const double size = 22;
        var color = Palette.B(p.IsDark ? Palette.C("#FDE047") : Palette.C("#DC2626"));
        var c = new Canvas { Width = 13, Height = 13 };
        foreach (var (x1, y1, x2, y2, w) in new[] { (1.0, 7.5, 5.5, 9.0, 1.9), (3.0, 2.5, 7.0, 6.5, 2.0), (8.5, 1.0, 9.5, 5.5, 2.0) })
            c.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = color, StrokeThickness = w, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        var box = new Viewbox
        {
            Child = c,
            Width = size,
            Height = size,
            Margin = new Thickness(-size + 1, -5, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
        };
        var anim = new DoubleAnimation(1, 0.15, TimeSpan.FromMilliseconds(450)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        box.BeginAnimation(OpacityProperty, anim);
        return box;
    }

    FrameworkElement Bar(WeekSegment s, Palette p)
    {
        var e = s.Event;
        var style = Session.BarStyle;
        var group = Palette.C(e.GroupColor ?? "#A9C2F2");
        var past = string.CompareOrdinal(e.EndDate, DateUtil.Today) < 0;
        Color bg, fg;
        Thickness border = new(0);
        Color borderColor = group;
        if (past)
        {
            bg = Palette.C("#9CA3AF2E");
            fg = Palette.C("#9CA3AF");
            if (style == "line") { border = new Thickness(3, 0, 0, 0); borderColor = Palette.C("#9CA3AF"); }
        }
        else if (!string.IsNullOrEmpty(e.Color) || style == "fill")
        {
            bg = !string.IsNullOrEmpty(e.Color) ? Palette.C(e.Color) : group;
            fg = Palette.ReadableOn(bg);
        }
        else if (style == "soft")
        {
            bg = Palette.WithAlpha(group, p.IsDark ? 0x66 / 255.0 : 0x40 / 255.0);
            fg = p.Fg;
        }
        else
        {
            bg = Palette.WithAlpha(group, p.IsDark ? 0x47 / 255.0 : 0x22 / 255.0);
            fg = p.Fg;
            border = new Thickness(3, 0, 0, 0);
        }
        var label = e.Label;
        if (Session.BarTime && !e.AllDay && !string.IsNullOrEmpty(e.StartTime))
            label = $"{Short(e.StartTime)}{(string.IsNullOrEmpty(e.EndTime) ? "" : "~" + Short(e.EndTime))} {label}";
        var text = K.T(label, 10, fg, FontWeights.Medium);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Clickable
        {
            Child = text,
            Height = BarH,
            Background = Palette.B(bg),
            Hover = Palette.B(Palette.Mix(bg, p.Fg, 0.08)),
            BorderBrush = Palette.B(borderColor),
            BorderThickness = border,
            CornerRadius = new CornerRadius(s.ContinuesLeft ? 0 : 3, s.ContinuesRight ? 0 : 3, s.ContinuesRight ? 0 : 3, s.ContinuesLeft ? 0 : 3),
            Padding = new Thickness(4, 0, 3, 0),
            Margin = new Thickness(s.ContinuesLeft ? 0 : 2, 0, s.ContinuesRight ? 0 : 2, BarGap),
            ToolTip = $"{e.Label}\n{(e.AllDay ? "종일" : e.TimeText)} · {e.GroupName}",
        };
        bar.Click += () => EventClicked?.Invoke(e, e.StartDate);
        bar.RightClick += () => EventClicked?.Invoke(e, e.StartDate);
        return bar;
    }

    static string Short(string? t) => string.IsNullOrEmpty(t) ? "" : t.StartsWith('0') && t.Length == 5 ? t[1..] : t;
}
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
