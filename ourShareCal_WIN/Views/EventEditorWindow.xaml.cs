using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>일정 만들기 / 고치기 / 지우기 (웹 EventSheet.js 와 같은 규칙)</summary>
public partial class EventEditorWindow : Window
{
    public static readonly string[] GroupColors =
    [
        "#F4A6B8", "#F7B5A0", "#F9CB8F", "#F6E08E", "#BFE3A5", "#9FDCC4",
        "#9ED6E8", "#A9C2F2", "#C3B5F0", "#E2B3E8", "#D9C4A9", "#C5CBD3",
    ];

    static readonly (string? type, string label, string? unit)[] RepeatOptions =
    [
        (null, "안 함", null), ("daily", "매일", "일마다"), ("weekly", "매주", "주마다"),
        ("monthly", "매월", "개월마다"), ("yearly", "매년", "년마다"), ("lunarYearly", "음력 매년", null),
    ];

    static readonly int?[] RemindOptions = [null, 0, 5, 10, 15, 30, 60, 120, 1440];

    readonly CalEvent? original;
    readonly string? occurrenceDate;
    readonly bool canRemind;
    string? color;

    bool Editing => original != null;

    public EventEditorWindow(CalEvent? e, string date)
    {
        InitializeComponent();
        original = e;
        occurrenceDate = e is { IsOccurrence: true } ? e.StartDate : null;
        canRemind = e == null || e.CreatedBy == Session.User?.Id;

        foreach (var t in TimeSlots()) { StartTimeBox.Items.Add(t); EndTimeBox.Items.Add(t); }
        foreach (var o in RepeatOptions) RepeatCombo.Items.Add(o.label);
        foreach (var m in RemindOptions) RemindCombo.Items.Add(RemindLabel(m, false));

        if (e == null)
        {
            Title = "새 일정";
            // 새 일정: 여러 캘린더에 한 번에 넣을 수 있다
            var first = Session.Groups.FirstOrDefault();
            foreach (var g in Session.Groups)
                GroupChecks.Children.Add(new CheckBox { Content = GroupLabel(g), Tag = g, IsChecked = g == first, Margin = new Thickness(0, 0, 12, 4) });
            StartDatePicker.SelectedDate = EndDatePicker.SelectedDate = DateUtil.Parse(date);
            AllDayCheck.IsChecked = true;
            var now = DateTime.Now;
            var start = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);
            StartTimeBox.Text = start.ToString("HH:mm");
            EndTimeBox.Text = start.AddHours(1).ToString("HH:mm");
            RepeatCombo.SelectedIndex = 0;
            RemindCombo.SelectedIndex = 0;
            color = null;
        }
        else
        {
            Title = "일정 수정";
            GroupChecks.Visibility = Visibility.Collapsed;
            GroupCombo.Visibility = Visibility.Visible;
            var groups = Session.Groups.ToList();
            if (groups.All(g => g.Id != e.GroupId)) groups.Add(new Group { Id = e.GroupId, Name = e.GroupName ?? "?" });
            GroupCombo.ItemsSource = groups;
            GroupCombo.SelectedItem = groups.First(g => g.Id == e.GroupId);

            TitleBox.Text = e.Title;
            StartDatePicker.SelectedDate = DateUtil.Parse(e.StartDate);
            EndDatePicker.SelectedDate = DateUtil.Parse(e.EndDate);
            AllDayCheck.IsChecked = e.AllDay;
            StartTimeBox.Text = e.StartTime ?? "09:00";
            EndTimeBox.Text = e.EndTime ?? "10:00";
            RepeatCombo.SelectedIndex = Math.Max(0, Array.FindIndex(RepeatOptions, o => o.type == e.RepeatType));
            IntervalBox.Text = e.RepeatInterval.ToString();
            UntilPicker.SelectedDate = e.RepeatUntil != null ? DateUtil.Parse(e.RepeatUntil) : null;
            RemindCombo.SelectedIndex = Math.Max(0, Array.IndexOf(RemindOptions, e.RemindMinutes));
            LocationBox.Text = e.Location ?? "";
            MemoBox.Text = e.Memo ?? "";
            color = e.Color;
            DeleteButton.Visibility = Visibility.Visible;
            MetaText.Text = $"{e.GroupName} · 등록: {e.CreatedByName}{(e.ShiftName != null ? $" · 시간대 {e.ShiftIcon} {e.ShiftName}" : "")}";
            MetaText.Visibility = Visibility.Visible;
        }

        RemindPanel.Visibility = canRemind ? Visibility.Visible : Visibility.Collapsed;
        RenderColors();
        UpdateTimeEnabled();
        UpdateRepeatUi();
        Loaded += (_, _) =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        };
    }

    static string GroupLabel(Group g) => g.IsPersonal ? $"{g.Name} (나)" : g.Name;

    static IEnumerable<string> TimeSlots()
    {
        for (int h = 0; h < 24; h++)
            for (int m = 0; m < 60; m += 30) yield return $"{h:00}:{m:00}";
    }

    static string RemindLabel(int? minutes, bool allDay) => minutes switch
    {
        null => "없음",
        0 when allDay => "당일 오전 9시",
        1440 when allDay => "전날 오전 9시",
        0 => "시작 시각",
        1440 => "1일 전",
        >= 60 => $"{minutes / 60}시간 전",
        _ => $"{minutes}분 전",
    };

    void RenderColors()
    {
        ColorPanel.Children.Clear();
        var p = ThemeManager.Current;
        foreach (var c in GroupColors.Prepend(null))
        {
            bool selected = string.Equals(c, color, StringComparison.OrdinalIgnoreCase);
            var swatch = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand,
                Background = c == null ? Brushes.Transparent : Palette.B(c),
                BorderBrush = Palette.B(selected ? p.Text : p.Border),
                BorderThickness = new Thickness(selected ? 2.5 : 1),
                ToolTip = c ?? "캘린더 색",
                Child = c == null ? new TextBlock { Text = "✕", FontSize = 11, Foreground = Palette.B(p.Sub), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
            };
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                color = c;
                RenderColors();
            };
            ColorPanel.Children.Add(swatch);
        }
        // 목록에 없는 색(웹에서 고른 색)도 보이게
        if (color != null && !GroupColors.Contains(color, StringComparer.OrdinalIgnoreCase))
            ColorPanel.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Palette.B(color), BorderBrush = Palette.B(p.Text), BorderThickness = new Thickness(2.5), ToolTip = color });
    }

    void OnAllDayChanged(object sender, RoutedEventArgs e) => UpdateTimeEnabled();

    void UpdateTimeEnabled()
    {
        bool timed = AllDayCheck.IsChecked != true;
        StartTimeBox.IsEnabled = EndTimeBox.IsEnabled = timed;
        // 종일이면 알림 문구가 달라진다
        int idx = RemindCombo.SelectedIndex;
        for (int i = 0; i < RemindOptions.Length; i++) RemindCombo.Items[i] = RemindLabel(RemindOptions[i], !timed);
        RemindCombo.SelectedIndex = idx;
    }

    void OnStartDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        // 시작일을 종료일 뒤로 옮기면 종료일도 같이
        if (StartDatePicker.SelectedDate is { } s && (EndDatePicker.SelectedDate is not { } en || en < s)) EndDatePicker.SelectedDate = s;
    }

    void OnRepeatChanged(object sender, SelectionChangedEventArgs e) => UpdateRepeatUi();

    void UpdateRepeatUi()
    {
        if (IntervalPanel == null || RepeatCombo.SelectedIndex < 0) return;
        var opt = RepeatOptions[RepeatCombo.SelectedIndex];
        IntervalPanel.Visibility = opt.unit != null ? Visibility.Visible : Visibility.Collapsed;
        IntervalUnit.Text = opt.unit ?? "";
        UntilPanel.Visibility = opt.type != null ? Visibility.Visible : Visibility.Collapsed;
    }

    void ShowError(string? message)
    {
        ErrorText.Text = message ?? "";
        ErrorText.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ------------------------------------------------------------ 저장

    async void OnSave(object sender, RoutedEventArgs e)
    {
        ShowError(null);
        var title = TitleBox.Text.Trim();
        if (title.Length == 0 && original?.ShiftId == null) { ShowError("제목을 입력해 주세요."); return; }
        if (StartDatePicker.SelectedDate is not { } sd || EndDatePicker.SelectedDate is not { } ed) { ShowError("날짜를 골라 주세요."); return; }
        if (ed < sd) { ShowError("종료일은 시작일보다 빠를 수 없습니다."); return; }
        bool allDay = AllDayCheck.IsChecked == true;
        string? st = null, et = null;
        if (!allDay)
        {
            st = DateUtil.NormalizeTime(StartTimeBox.Text);
            et = DateUtil.NormalizeTime(EndTimeBox.Text);
            if (st == null || et == null) { ShowError("시간을 HH:mm 형식으로 입력해 주세요. (예: 09:30)"); return; }
            if (sd == ed && string.CompareOrdinal(et, st) < 0) { ShowError("종료 시간은 시작 시간보다 빠를 수 없습니다."); return; }
        }
        var opt = RepeatOptions[Math.Max(0, RepeatCombo.SelectedIndex)];
        int interval = 1;
        if (opt.unit != null && (!int.TryParse(IntervalBox.Text, out interval) || interval is < 1 or > 99)) { ShowError("반복 간격은 1~99 사이로 입력해 주세요."); return; }

        List<long> groupIds;
        if (Editing) groupIds = [((Group)GroupCombo.SelectedItem).Id];
        else
        {
            groupIds = GroupChecks.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => ((Group)c.Tag).Id).ToList();
            if (groupIds.Count == 0) { ShowError("캘린더를 하나 이상 골라 주세요."); return; }
        }

        // 반복 일정의 한 회차를 고칠 때: 어디까지 적용할지
        string? scope = null;
        if (occurrenceDate != null)
        {
            scope = ChoiceDialog.Ask(this, "반복 일정 수정", $"{DateUtil.Korean(occurrenceDate)} 회차를 수정합니다. 어디까지 적용할까요?",
                ("one", "이 일정만"), ("future", "이후 모두"), ("all", "모든 일정"));
            if (scope == null) return;
        }

        var formStart = DateUtil.Ymd(sd);
        var formEnd = DateUtil.Ymd(ed);
        // 전체: 이 회차에서 옮긴 날 수만큼 첫 회차를 옮긴다
        var startDate = scope == "all" && original?.SeriesStartDate != null
            ? DateUtil.AddDays(original.SeriesStartDate, DateUtil.DiffDays(occurrenceDate!, formStart))
            : formStart;
        var endDate = DateUtil.AddDays(startDate, DateUtil.DiffDays(formStart, formEnd));
        var repeat = scope == "one" ? null : opt.type;
        var location = LocationBox.Text.Trim();

        var payload = new Dictionary<string, object?>
        {
            ["title"] = title,
            ["memo"] = MemoBox.Text,
            ["location"] = location,
            ["color"] = color,
            ["shiftId"] = original?.ShiftId,
            ["startDate"] = startDate,
            ["endDate"] = endDate,
            ["allDay"] = allDay,
            ["startTime"] = st,
            ["endTime"] = et,
            ["repeatType"] = repeat,
            ["repeatInterval"] = repeat != null && opt.unit != null ? interval : 1,
            ["repeatUntil"] = repeat != null && UntilPicker.SelectedDate is { } u ? DateUtil.Ymd(u) : null,
            // 장소 글자를 그대로 두면 지도 위치도 유지, 바꾸면 위치는 지운다 (장소 검색은 웹에서)
            ["place"] = location.Length > 0 && location == original?.Location ? original.Place : null,
        };
        if (Editing) payload["groupId"] = groupIds[0];
        else payload["groupIds"] = groupIds;
        if (scope is "one" or "future")
        {
            payload["scope"] = scope;
            payload["occurrenceDate"] = occurrenceDate;
        }
        if (canRemind) payload["remindMinutes"] = RemindOptions[Math.Max(0, RemindCombo.SelectedIndex)];

        SaveButton.IsEnabled = false;
        try
        {
            if (Editing) await ApiClient.Instance.UpdateEvent(original!.Id, payload);
            else await ApiClient.Instance.CreateEvent(payload);
            DialogResult = true;
        }
        catch (ApiException ex) { ShowError(ex.Message); }
        finally { SaveButton.IsEnabled = true; }
    }

    // ------------------------------------------------------------ 삭제

    async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (original == null) return;
        string? scope;
        if (occurrenceDate != null)
        {
            scope = ChoiceDialog.Ask(this, "반복 일정 삭제", $"{DateUtil.Korean(occurrenceDate)} 회차를 삭제합니다. 어디까지 적용할까요?",
                ("one", "이 일정만"), ("future", "이후 모두"), ("all", "모든 일정"));
            if (scope == null) return;
        }
        else
        {
            if (MessageBox.Show(this, $"'{original.Label}' 일정을 삭제할까요?", "일정 삭제", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            scope = "all";
        }

        try
        {
            if (scope == "all") await ApiClient.Instance.DeleteEvent(original.Id);
            else await ApiClient.Instance.DeleteEvent(original.Id, false, scope, occurrenceDate);
            DialogResult = true;
        }
        catch (ApiException ex) { ShowError(ex.Message); }
    }
}
