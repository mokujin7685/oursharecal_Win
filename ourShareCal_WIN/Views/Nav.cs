using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>사용설명서 · 패치노트 · 인사말 (웹 guide.js / patchNotes.js → Assets/content.json, tools/gen-content.mjs)</summary>
public static class Guide
{
    public record Note(string Version, string Date, string Title, List<string> Added, List<string> Changed, List<string> Removed);
    public record GuideItem(string Id, string Title, List<string> Steps, string? Device);

    static JsonElement? content;
    static JsonElement Content
    {
        get
        {
            if (content == null)
            {
                var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/content.json")).Stream;
                content = JsonDocument.Parse(s).RootElement.Clone();
            }
            return content.Value;
        }
    }

    static List<string> Strs(JsonElement e, string name) =>
        e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];

    static bool ForPc(string text) => !System.Text.RegularExpressions.Regex.IsMatch(text, "^(휴대폰|Android)");

    public static List<Note> AllNotes => Content.GetProperty("patchNotes").EnumerateArray().Select(n => new Note(
        n.GetProperty("version").GetString()!, n.TryGetProperty("date", out var d) ? d.GetString() ?? "" : "", n.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "",
        Strs(n, "added"), Strs(n, "changed"), Strs(n, "removed"))).ToList();

    static Note Pc(Note n) => n with { Added = n.Added.Where(ForPc).ToList(), Changed = n.Changed.Where(ForPc).ToList(), Removed = n.Removed.Where(ForPc).ToList() };
    static bool HasItems(Note n) => n.Added.Count + n.Changed.Count + n.Removed.Count > 0;
    static int Count(Note n) => n.Added.Count + n.Changed.Count + n.Removed.Count;
    public static List<Note> Notes => AllNotes.Select(Pc).Where(HasItems).ToList();
    public static string LatestSeen { get { var n = AllNotes.FirstOrDefault(); return n == null ? "" : $"{n.Version}_{Count(n)}"; } }

    public static int PatchBadge
    {
        get
        {
            var all = AllNotes;
            var parts = (Session.S.PatchSeen ?? "").Split('_');
            var i = all.FindIndex(n => n.Version == parts[0]);
            if (i < 0) return Notes.Count;
            var pc = all.Select(Pc).ToList();
            return pc.Take(i).Count(HasItems) + (HasItems(pc[i]) && Count(all[i]).ToString() != (parts.Length > 1 ? parts[1] : "") ? 1 : 0);
        }
    }

    public static void MarkPatchSeen() { if (Session.S.PatchSeen != LatestSeen) _ = Session.SaveSettingsAsync(s => s.PatchSeen = LatestSeen); }

    public static List<GuideItem> Items => Content.GetProperty("guide").EnumerateArray().Select(g => new GuideItem(
        g.GetProperty("id").GetString()!, g.GetProperty("title").GetString()!, Strs(g, "steps"), g.TryGetProperty("device", out var dv) ? dv.GetString() : null)).ToList();

    public static string RandomGreeting()
    {
        var list = Strs(Content, "greetings");
        return list.Count == 0 ? "안녕하세요 {name}님" : list[Random.Shared.Next(list.Count)];
    }
}

/// <summary>화면 열기 (일정 · 할 일 · 날짜 · 설정)</summary>
public static class Nav
{
    public static void Changed() => Session.NotifyDataChanged();

    public static void NewEvent(string date, string? shiftGroup = null)
    {
        if (Session.Groups.Count == 0) { _ = Dialogs.Alert("캘린더가 없습니다", "설정 > 그룹 관리에서 캘린더를 먼저 만들어 주세요."); return; }
        EventSheet.Show(null, date);
    }

    public static void OpenEvent(CalEvent e, string date) => EventDetail.Show(e, date);
    public static void EditEvent(CalEvent e, string date) => EventSheet.Show(e, date);
    public static void NewTodo(string date) => TodoForm.Show(null, date);
    public static void EditTodo(TodoItem t) => TodoForm.Show(t, t.Date);
    public static void OpenDay(string date) => DayPeek.Show(date);
    public static void Settings(string? page = null) => SettingsModal.Show(page);
    public static void GoTo(string date) { MainWindow.Instance?.GoTo(date); }

    /// <summary>반복 일정 범위 고르기: one / future / all (취소 = null)</summary>
    public static Task<string?> AskScope(string title, string occurrenceDate)
    {
        var tcs = new TaskCompletionSource<string?>();
        Modal? m = null;
        var p = ThemeManager.Current;
        FrameworkElement Opt(string value, string label, string sub) =>
            K.Press(K.Col(2, K.Semi(label, 15), K.Muted(sub, 12.5)), () => { tcs.TrySetResult(value); m!.Close(); }, p.Muted, radius: 14, padding: new Thickness(16, 12, 16, 12)).M(0, 0, 0, 8);
        var body = K.Col(0,
            K.T(title, 17, p.Fg, FontWeights.Bold).M(0, 0, 0, 4),
            K.Muted($"{DateUtil.Korean(occurrenceDate)} 회차 · 어디까지 적용할까요?", 13.5, true).M(0, 0, 0, 16),
            Opt("one", "이 일정만", "이 날짜 회차만"),
            Opt("future", "이후 모든 일정", "이 날짜부터 뒤의 회차"),
            Opt("all", "모든 일정", "반복 일정 전체"),
            K.Button("취소", () => m!.Close(), "ghost").M(0, 4, 0, 0));
        m = Modal.Show(new Border { Child = body, Padding = new Thickness(24) }, 380);
        m.Closed += () => tcs.TrySetResult(null);
        return tcs.Task;
    }
}

/// <summary>연·월 고르기 (웹 MonthPicker)</summary>
public static class MonthPicker
{
    public static void Show(DateTime current, Action<int, int> pick)
    {
        var p = ThemeManager.Current;
        int year = current.Year;
        Modal? m = null;
        var host = new ContentControl();
        void Render()
        {
            var months = new UniformGrid { Columns = 4, Rows = 3 };
            for (int i = 1; i <= 12; i++)
            {
                var mo = i;
                var on = year == current.Year && mo == current.Month;
                var thisMonth = year == DateTime.Today.Year && mo == DateTime.Today.Month;
                var b = K.Press(K.T($"{mo}월", 15, on ? p.Blue.Fg : p.Fg, on || thisMonth ? FontWeights.Bold : FontWeights.Medium).Center(),
                    () => { m!.Close(); pick(year, mo); }, on ? p.Blue.Bg : null, radius: 12);
                b.Height = 48;
                b.Margin = new Thickness(3);
                if (thisMonth && !on) { b.BorderBrush = Palette.B(p.Blue.Sub); b.BorderThickness = new Thickness(1); }
                months.Children.Add(b);
            }
            host.Content = K.Col(12,
                K.Line(K.IconButton("ChevronLeft", () => { year--; Render(); }, "이전 해", 36, 18, bg: p.Muted),
                    K.T($"{year}년", 20, p.Fg, FontWeights.ExtraBold).Center(),
                    K.IconButton("ChevronRight", () => { year++; Render(); }, "다음 해", 36, 18, bg: p.Muted)),
                months,
                K.Button("이번 달로", () => { m!.Close(); pick(DateTime.Today.Year, DateTime.Today.Month); }, "pastel"));
        }
        Render();
        m = Modal.Show(new Border { Child = host, Padding = new Thickness(20) }, 340);
    }
}

/// <summary>
/// Quick (웹 QuickShiftBar, PC 는 달력 날짜 오른쪽 클릭): 내 시간대를 눌러 바로 등록 / 다시 누르면 빼기.
///   밤새는 시간대(끝 &lt; 시작)는 종료일이 다음 날. 등록할 캘린더는 고를 수 있다(기억).
/// </summary>
public static class QuickMenu
{
    static List<long>? quickGroups;

    public static void Show(string date, FrameworkElement anchor, List<CalEvent> events)
    {
        var p = ThemeManager.Current;
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.MousePoint, StaysOpen = false, AllowsTransparency = true };
        var col = new StackPanel();
        var me = Session.User?.Id;
        quickGroups ??= Session.Groups.Where(g => g.IsPersonal).Select(g => g.Id).DefaultIfEmpty(Session.Groups.FirstOrDefault()?.Id ?? 0).ToList();

        void Render()
        {
            col.Children.Clear();
            var d = DateUtil.Parse(date);
            var hol = Holidays.NameOf(d);
            col.Children.Add(K.Line(null, K.Col(0, K.T(DateUtil.Korean(date), 16, p.Fg, FontWeights.Bold), hol != null ? K.T(hol, 12, p.Sunday) : null),
                K.IconButton("CalendarDays", () => { popup.IsOpen = false; Nav.OpenDay(date); }, "그날 일정 보기", 32, 16)).M(4, 0, 0, 10));

            col.Children.Add(K.Row(6, K.I("Zap", 14, p.Primary), K.T("Quick", 13, p.MutedFg, FontWeights.SemiBold)).M(4, 0, 0, 8));
            if (Session.Shifts.Count == 0)
                col.Children.Add(K.Muted("설정 > 시간대에서 근무 시간대를 만들면 여기서 한 번에 등록할 수 있어요.", 13, true).M(4, 0, 4, 10));
            var wrap = new WrapPanel();
            foreach (var s in Session.Shifts)
            {
                var existing = events.Where(e => e.ShiftId == s.Id && e.StartDate == date && e.CreatedBy == me).ToList();
                var on = existing.Count > 0;
                var chip = K.Press(K.Row(6, on ? K.I("Check", 14, p.Green.Fg, 3) : null, K.T($"{s.Icon} {s.Name}".Trim(), 14, on ? p.Green.Fg : p.Fg, FontWeights.SemiBold)),
                    () => _ = Toggle(s, existing), on ? p.Green.Bg : p.Muted, radius: 12, padding: new Thickness(12, 8, 12, 8));
                chip.ToolTip = s.StartTime != null ? $"{s.StartTime}~{s.EndTime}" : "종일";
                chip.Margin = new Thickness(0, 0, 6, 6);
                wrap.Children.Add(chip);
            }
            col.Children.Add(wrap);
            if (Session.Shifts.Count > 0)
            {
                var names = string.Join(", ", Session.Groups.Where(g => quickGroups!.Contains(g.Id)).Select(g => g.Name));
                col.Children.Add(K.Press(K.Row(6, K.I("Users", 14), K.Muted($"등록할 캘린더: {(names == "" ? "없음" : names)}", 12.5)), PickGroups, radius: 8, padding: new Thickness(4, 6, 4, 6)).M(0, 2, 0, 6));
            }
            col.Children.Add(K.Divider(6));
            var actions = new UniformGrid { Rows = 1 };
            actions.Children.Add(K.Button("일정 추가", () => { popup.IsOpen = false; Nav.NewEvent(date); }, "pastel", "CalendarPlus", 38, 13).M(0, 0, 4, 0));
            actions.Children.Add(K.Button("할 일 추가", () => { popup.IsOpen = false; Nav.NewTodo(date); }, "muted", "ListTodo", 38, 13).M(4, 0, 0, 0));
            col.Children.Add(actions);
        }

        async Task Toggle(Shift s, List<CalEvent> existing)
        {
            try
            {
                if (existing.Count > 0)
                {
                    foreach (var e in existing) await ApiClient.Instance.DeleteEvent(e.Id);
                    events.RemoveAll(existing.Contains);
                }
                else
                {
                    if (quickGroups!.Count == 0) { PickGroups(); return; }
                    var overnight = s.StartTime != null && s.EndTime != null && string.CompareOrdinal(s.EndTime, s.StartTime) < 0;
                    var allDay = s.StartTime == null;
                    await ApiClient.Instance.CreateEvent(new
                    {
                        groupIds = quickGroups,
                        title = s.Name,
                        shiftId = s.Id,
                        startDate = date,
                        endDate = overnight ? DateUtil.AddDays(date, 1) : date,
                        allDay,
                        startTime = allDay ? null : s.StartTime,
                        endTime = allDay ? null : s.EndTime,
                    });
                    events.Add(new CalEvent { ShiftId = s.Id, StartDate = date, EndDate = date, CreatedBy = me ?? 0 });
                    // 연달아 입력: 다음 날로
                    date = DateUtil.AddDays(date, 1);
                    MainWindow.Instance?.GoTo(date);
                }
                Nav.Changed();
                Render();
            }
            catch (ApiException e) { Dialogs.Snack(e.Message); }
        }

        void PickGroups()
        {
            popup.IsOpen = false;
            var sel = new HashSet<long>(quickGroups!);
            Modal? m = null;
            var list = new StackPanel();
            foreach (var g in Session.Groups)
            {
                var cb = new CheckBox { IsChecked = sel.Contains(g.Id), Content = K.Row(8, K.Dot(Palette.C(g.Color), 10), K.T(g.Name, 14)), Margin = new Thickness(0, 4, 0, 4) };
                cb.Click += (_, _) => { if (cb.IsChecked == true) sel.Add(g.Id); else sel.Remove(g.Id); };
                list.Children.Add(cb);
            }
            m = Modal.Show(Modal.Frame("Quick 등록 캘린더", list, () => m!.Close(),
                K.Button("저장", () => { quickGroups = sel.ToList(); m!.Close(); popup.IsOpen = true; })), 360);
        }

        Render();
        popup.Child = new Border
        {
            Child = col,
            Width = 380,
            Padding = new Thickness(16),
            Background = Palette.B(p.Tile),
            BorderBrush = Palette.B(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Margin = new Thickness(12),
            Effect = K.Shadow(0.18, 30, 8),
        };
        popup.IsOpen = true;
    }
}

/// <summary>검색 (웹 SearchDialog): 제목·장소·메모로 일정 / 할 일</summary>
public static class SearchDialog
{
    public static void Show()
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var type = "event";
        string? cursor = null;
        var input = K.Input("제목 · 장소 · 메모 검색");
        var results = new StackPanel();
        var status = K.Muted("두 글자 이상 입력하세요.", 13).Center();
        Clickable more = null!;
        var seq = 0;
        more = K.Button("더 보기", () => _ = Run(false), "muted", height: 36);
        more.Visibility = Visibility.Collapsed;
        var tabs = new ContentControl();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => { timer.Stop(); _ = Run(true); };
        input.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };

        void Tabs() => tabs.Content = K.Segmented([("event", "일정"), ("todo", "할 일")], type, v => { type = v; Tabs(); _ = Run(true); }, 34, 14, true);

        async Task Run(bool reset)
        {
            var q = input.Text.Trim();
            var my = ++seq;
            if (reset) { results.Children.Clear(); cursor = null; }
            if (q.Length < 2) { status.Text = "두 글자 이상 입력하세요."; status.Visibility = Visibility.Visible; more.Visibility = Visibility.Collapsed; return; }
            status.Text = "찾는 중…";
            status.Visibility = Visibility.Visible;
            try
            {
                var r = await ApiClient.Instance.Search(q, type, cursor);
                if (my != seq) return;
                foreach (var it in r.Items) results.Children.Add(Row(it));
                cursor = r.NextCursor;
                more.Visibility = cursor != null ? Visibility.Visible : Visibility.Collapsed;
                status.Visibility = results.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                status.Text = "찾은 결과가 없습니다.";
            }
            catch (ApiException e) { if (my == seq) status.Text = e.Message; }
        }

        FrameworkElement Row(JsonElement it)
        {
            if (type == "todo")
            {
                var t = it.Deserialize<TodoItem>(Json.Options)!;
                return K.Press(K.Line(new TodoMark(t.Icon, t.Done ? 1 : 0, 1, 20).M(0, 0, 10, 0), K.Col(2, K.Semi(t.Title, 14), K.Muted(DateUtil.Korean(t.Date), 12))),
                    () => { m!.Close(); Nav.GoTo(t.Date); Nav.EditTodo(t); }, radius: 12, padding: new Thickness(12, 10, 12, 10));
            }
            var e = it.Deserialize<CalEvent>(Json.Options)!;
            var when = e.StartDate == e.EndDate ? DateUtil.Korean(e.StartDate) : $"{DateUtil.Korean(e.StartDate)} ~ {DateUtil.Korean(e.EndDate)}";
            var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = Palette.B(e.DisplayColor), Margin = new Thickness(0, 0, 12, 0) };
            return K.Press(K.Line(bar, K.Col(2, K.Semi(e.Label, 14), K.Muted($"{when} · {(e.AllDay ? "종일" : e.TimeText)}{(string.IsNullOrEmpty(e.Location) ? "" : " · " + e.Location)}", 12))),
                () => { m!.Close(); Nav.GoTo(e.StartDate); Nav.OpenEvent(e, e.StartDate); }, radius: 12, padding: new Thickness(12, 10, 12, 10));
        }

        Tabs();
        var body = new DockPanel { Height = 520 };
        var top = K.Col(10, input, tabs);
        DockPanel.SetDock(top, Dock.Top);
        body.Children.Add(top);
        body.Children.Add(K.Scroll(K.Col(4, status.M(0, 24, 0, 0), results, more)).M(0, 12, 0, 0));
        m = Modal.Show(Modal.Frame("검색", body, () => m!.Close(), scroll: false), 560);
        input.Loaded += (_, _) => input.Focus();
    }
}
