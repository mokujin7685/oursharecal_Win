using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>사진 올리기 (POST /uploads, base64): 긴 변 1600px 로 줄여 JPEG</summary>
public static class Uploads
{
    public static string[]? PickImages(bool multi = true)
    {
        var dlg = new OpenFileDialog { Filter = "사진|*.jpg;*.jpeg;*.png;*.webp;*.gif;*.bmp", Multiselect = multi };
        return dlg.ShowDialog() == true ? dlg.FileNames : null;
    }

    public static byte[] Shrink(byte[] bytes, int max = 1600)
    {
        using var ms = new MemoryStream(bytes);
        var frame = BitmapFrame.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource src = frame;
        var scale = Math.Min(1.0, (double)max / Math.Max(frame.PixelWidth, frame.PixelHeight));
        if (scale < 1) src = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        var enc = new JpegBitmapEncoder { QualityLevel = 85 };
        enc.Frames.Add(BitmapFrame.Create(src));
        using var outMs = new MemoryStream();
        enc.Save(outMs);
        return outMs.ToArray();
    }

    public static async Task<string> Upload(string path, string kind)
    {
        var bytes = Shrink(await File.ReadAllBytesAsync(path), kind == "avatar" ? 512 : kind == "background" ? 2400 : 1600);
        var r = await ApiClient.Instance.PostJ("/uploads", new { kind, type = "image/jpeg", data = Convert.ToBase64String(bytes) });
        return r.GetProperty("url").GetString()!;
    }

    public static List<string> PhotosOf(CalEvent e) =>
        e.Photos is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x != "").ToList() : [];
}

/// <summary>사진 크게 보기 (웹 PhotoViewer): ← → 로 넘기기</summary>
public static class PhotoViewer
{
    public static void Show(List<Func<Task<BitmapSource?>>> photos, int index, Func<int, Task>? save = null)
    {
        if (photos.Count == 0) return;
        var img = new Image { Stretch = Stretch.Uniform };
        var counter = K.T("", 13, Colors.White);
        Modal? m = null;
        async Task Go(int i)
        {
            index = (i + photos.Count) % photos.Count;
            counter.Text = $"{index + 1} / {photos.Count}";
            img.Source = null;
            img.Source = await photos[index]();
        }
        var g = new Grid { Width = 900, Height = 640, Background = Brushes.Black };
        g.Children.Add(img);
        var bar = K.Line(K.IconButton("ChevronLeft", () => _ = Go(index - 1), "이전", 40, 22, Colors.White), counter.Center(),
            save != null ? K.IconButton("Download", () => _ = save(index), "저장", 40, 20, Colors.White) : null,
            K.IconButton("ChevronRight", () => _ = Go(index + 1), "다음", 40, 22, Colors.White),
            K.IconButton("X", () => m!.Close(), "닫기", 40, 20, Colors.White));
        bar.VerticalAlignment = VerticalAlignment.Top;
        bar.Margin = new Thickness(8);
        g.Children.Add(bar);
        g.Focusable = true;
        g.KeyDown += (_, e) => { if (e.Key == Key.Left) _ = Go(index - 1); else if (e.Key == Key.Right) _ = Go(index + 1); };
        m = Modal.Show(g, 900);
        m.Card.Background = Brushes.Black;
        m.Card.ClipToBounds = true;
        g.Loaded += (_, _) => g.Focus();
        _ = Go(index);
    }

    public static void ShowUrls(List<string> urls, int index) =>
        Show(urls.Select(u => (Func<Task<BitmapSource?>>)(() => Img.Load(u))).ToList(), index);
}

/// <summary>장소 검색 (서버 /places/search → 카카오 로컬)</summary>
public static class PlaceSearch
{
    public static void Show(string query, Action<JsonElement> pick)
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var input = K.Input("장소 이름 · 주소", query);
        var list = new StackPanel();
        var status = K.Muted("", 13).Center();
        async Task Run()
        {
            list.Children.Clear();
            if (input.Text.Trim().Length == 0) return;
            status.Text = "찾는 중…";
            try
            {
                var r = await ApiClient.Instance.GetJ($"/places/search?q={ApiClient.Esc(input.Text.Trim())}&page=1");
                status.Text = "";
                foreach (var pl in r.GetProperty("places").EnumerateArray())
                {
                    var place = pl.Clone();
                    var addr = place.TryGetProperty("roadAddress", out var ra) && ra.GetString() is { Length: > 0 } s ? s : place.GetProperty("address").GetString();
                    var cat = place.TryGetProperty("category", out var c) ? c.GetString() : null;
                    list.Children.Add(K.Press(K.Line(K.I("MapPin", 18, p.Primary).M(0, 0, 12, 0),
                        K.Col(2, K.Semi(place.GetProperty("name").GetString(), 14), K.Muted(addr, 12.5), string.IsNullOrEmpty(cat) ? null : K.T(cat, 11.5, p.MutedFg))),
                        () => { m!.Close(); pick(place); }, radius: 12, padding: new Thickness(12, 10, 12, 10)));
                }
                if (list.Children.Count == 0) status.Text = "찾은 장소가 없습니다.";
            }
            catch (ApiException e) { status.Text = e.Message; }
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = Run(); };
        var body = new DockPanel { Height = 460 };
        var top = K.Line(null, input, K.Button("검색", () => _ = Run(), "default", "Search", 40).M(8, 0, 0, 0));
        DockPanel.SetDock(top, Dock.Top);
        body.Children.Add(top);
        body.Children.Add(K.Scroll(K.Col(4, status.M(0, 12, 0, 0), list)).M(0, 10, 0, 0));
        m = Modal.Show(Modal.Frame("장소 검색", body, () => m!.Close(), scroll: false), 520);
        input.Loaded += (_, _) => { input.Focus(); if (query != "") _ = Run(); };
    }

    public static string NameOf(JsonElement? place) => place is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";

    public static void OpenMap(JsonElement place, bool route = false)
    {
        var name = NameOf(place);
        var lat = place.GetProperty("lat").GetDouble();
        var lng = place.GetProperty("lng").GetDouble();
        var id = place.TryGetProperty("id", out var i) ? i.ToString() : null;
        var url = route ? $"https://map.kakao.com/link/to/{Uri.EscapeDataString(name)},{lat},{lng}"
            : !string.IsNullOrEmpty(id) ? $"https://place.map.kakao.com/{id}" : $"https://map.kakao.com/link/map/{Uri.EscapeDataString(name)},{lat},{lng}";
        Shell.Open(url);
    }
}

/// <summary>
/// 일정 등록·수정 (웹 EventSheet): iOS 설정처럼 묶인 칸들.
///   그룹(새 일정은 여러 개) · 제목 · 시간대 · 종일/시작/종료 · 반복 · 리마인드 · 장소(검색) · 색 · 사진 · 메모
/// </summary>
public static class EventSheet
{
    public static readonly string[] GroupColors =
    [
        "#F4A6B8", "#F7B5A0", "#F9CB8F", "#F6E08E", "#BFE3A5", "#9FDCC4",
        "#9ED6E8", "#A9C2F2", "#C3B5F0", "#E2B3E8", "#D9C4A9", "#C5CBD3",
    ];

    static readonly (string? type, string label, string? unit)[] RepeatOptions =
    [
        (null, "안 함", null), ("daily", "매일", "일"), ("weekly", "매주", "주"),
        ("monthly", "매월", "개월"), ("yearly", "매년", "년"), ("lunarYearly", "음력 매년", null),
    ];

    static readonly int?[] RemindOptions = [null, 0, 5, 10, 15, 30, 60, 120, 1440];

    public static string RemindLabel(int? minutes, bool allDay) => minutes switch
    {
        null => "없음",
        0 when allDay => "당일 오전 9시",
        1440 when allDay => "전날 오전 9시",
        0 => "시작 시각",
        1440 => "1일 전",
        >= 60 => $"{minutes / 60}시간 전",
        _ => $"{minutes}분 전",
    };

    static IEnumerable<string> TimeSlots()
    {
        for (int h = 0; h < 24; h++)
            for (int m = 0; m < 60; m += 30) yield return $"{h:00}:{m:00}";
    }

    public static void Show(CalEvent? e, string date)
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var editing = e != null;
        var occurrence = e is { IsOccurrence: true } ? e.StartDate : null;
        var canRemind = e == null || e.CreatedBy == Session.User?.Id;

        // ---- 상태
        var selected = new HashSet<long>();
        if (e != null) selected.Add(e.GroupId);
        else if ((Session.Groups.FirstOrDefault(g => g.IsPersonal) ?? Session.Groups.FirstOrDefault()) is { } fg) selected.Add(fg.Id);
        string? color = e?.Color;
        long? shiftId = e?.ShiftId;
        JsonElement? place = e?.Place is { ValueKind: JsonValueKind.Object } pl ? pl.Clone() : null;
        var photos = e != null ? Uploads.PhotosOf(e) : [];
        var now = DateTime.Now;
        var defStart = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);

        // ---- 입력 칸
        var title = K.Input("제목", e?.Title ?? "", maxLength: 100);
        title.FontSize = 17;
        title.FontWeight = FontWeights.SemiBold;
        var startDate = new DatePicker { SelectedDate = DateUtil.Parse(e?.StartDate ?? date), Width = 150 };
        var endDate = new DatePicker { SelectedDate = DateUtil.Parse(e?.EndDate ?? date), Width = 150 };
        ComboBox TimeBox(string v)
        {
            var c = new ComboBox { IsEditable = true, Width = 100, Text = v, MaxDropDownHeight = 300 };
            foreach (var t in TimeSlots()) c.Items.Add(t);
            c.Text = v;
            return c;
        }
        var startTime = TimeBox(e?.StartTime ?? defStart.ToString("HH:mm"));
        var endTime = TimeBox(e?.EndTime ?? defStart.AddHours(1).ToString("HH:mm"));
        var allDay = e?.AllDay ?? true;
        var repeatIdx = Math.Max(0, Array.FindIndex(RepeatOptions, o => o.type == e?.RepeatType));
        var interval = K.Input("1", (e?.RepeatInterval ?? 1).ToString(), maxLength: 2);
        interval.Width = 56;
        var until = new DatePicker { SelectedDate = e?.RepeatUntil != null ? DateUtil.Parse(e.RepeatUntil) : null, Width = 150 };
        var remindIdx = Math.Max(0, Array.IndexOf(RemindOptions, e?.RemindMinutes));
        var location = K.Input("장소", e?.Location ?? "", maxLength: 200);
        var memo = K.Input("메모", e?.Memo ?? "", true, 2000);
        var error = K.T("", 13, p.Destructive, wrap: true);
        error.Visibility = Visibility.Collapsed;
        startDate.SelectedDateChanged += (_, _) =>
        {
            if (startDate.SelectedDate is { } s && endDate.SelectedDate is { } en && en < s) endDate.SelectedDate = s;
        };

        var host = new StackPanel();
        void Render()
        {
            host.Children.Clear();
            // 그룹
            var groups = new WrapPanel();
            foreach (var g in Session.Groups)
            {
                var on = selected.Contains(g.Id);
                var chip = K.Press(K.Row(6, K.Dot(Palette.C(g.Color), 9), K.T(g.Name, 13.5, on ? p.Fg : p.MutedFg, on ? FontWeights.SemiBold : FontWeights.Normal), on ? K.I("Check", 14, p.Primary, 3) : null),
                    () =>
                    {
                        if (editing) { selected.Clear(); selected.Add(g.Id); }
                        else if (!selected.Remove(g.Id)) selected.Add(g.Id);
                        Render();
                    }, on ? p.Blue.Bg : p.Muted, radius: 10, padding: new Thickness(10, 6, 10, 6));
                chip.Margin = new Thickness(0, 0, 6, 6);
                groups.Children.Add(chip);
            }
            host.Children.Add(Section("그룹", groups));
            host.Children.Add(title.M(0, 0, 0, 12));

            // 시간대
            if (Session.Shifts.Count > 0)
            {
                var shifts = new WrapPanel();
                foreach (var s in Session.Shifts)
                {
                    var on = shiftId == s.Id;
                    var chip = K.Press(K.T($"{s.Icon} {s.Name}".Trim(), 13.5, on ? p.Green.Fg : p.Fg, FontWeights.Medium), () =>
                    {
                        if (on) shiftId = null;
                        else
                        {
                            shiftId = s.Id;
                            if (title.Text.Trim() == "") title.Text = s.Name;
                            if (s.StartTime != null)
                            {
                                allDay = false;
                                startTime.Text = s.StartTime;
                                endTime.Text = s.EndTime ?? s.StartTime;
                                if (s.EndTime != null && string.CompareOrdinal(s.EndTime, s.StartTime) < 0 && startDate.SelectedDate is { } sd) endDate.SelectedDate = sd.AddDays(1);
                            }
                            else allDay = true;
                        }
                        Render();
                    }, on ? p.Green.Bg : p.Muted, radius: 10, padding: new Thickness(10, 6, 10, 6));
                    chip.Margin = new Thickness(0, 0, 6, 6);
                    shifts.Children.Add(chip);
                }
                host.Children.Add(Section("시간대", shifts));
            }

            // 날짜·시간
            var rows = new List<UIElement>
            {
                Row("종일", K.Switch(allDay, v => { allDay = v; Render(); })),
                Row("시작", K.Row(8, startDate, allDay ? null : startTime)),
                Row("종료", K.Row(8, endDate, allDay ? null : endTime)),
            };
            host.Children.Add(K.Group(rows.ToArray()).M(0, 0, 0, 12));

            // 반복·리마인드
            var repeat = new ComboBox { Width = 150 };
            foreach (var o in RepeatOptions) repeat.Items.Add(o.label);
            repeat.SelectedIndex = repeatIdx;
            repeat.SelectionChanged += (_, _) => { repeatIdx = repeat.SelectedIndex; Render(); };
            var opt = RepeatOptions[repeatIdx];
            var rrows = new List<UIElement> { Row("반복", repeat) };
            if (opt.type != null)
            {
                if (opt.unit != null) rrows.Add(Row("간격", K.Row(8, interval, K.Muted($"{opt.unit}마다", 14))));
                rrows.Add(Row("반복 종료일 (선택)", until));
            }
            if (canRemind)
            {
                var remind = new ComboBox { Width = 150 };
                foreach (var r in RemindOptions) remind.Items.Add(RemindLabel(r, allDay));
                remind.SelectedIndex = remindIdx;
                remind.SelectionChanged += (_, _) => remindIdx = remind.SelectedIndex;
                rrows.Add(Row("리마인드", remind));
            }
            host.Children.Add(K.Group(rrows.ToArray()).M(0, 0, 0, 12));

            // 장소
            var placeName = PlaceSearch.NameOf(place);
            host.Children.Add(Section("장소", K.Col(6,
                K.Line(null, location, K.IconButton("Search", () => PlaceSearch.Show(location.Text.Trim(), pl =>
                {
                    place = pl;
                    location.Text = pl.GetProperty("name").GetString();
                    Render();
                }), "장소 검색", 40, 18, bg: p.Muted).M(8, 0, 0, 0)),
                place != null && placeName == location.Text.Trim() ? K.Row(4, K.I("MapPin", 13, p.Primary), K.Muted("지도 위치가 연결되어 있습니다", 12)) : null)));

            // 색
            var colors = new WrapPanel();
            foreach (var c in GroupColors.Prepend(null).Concat(Session.ColorPresets.Where(x => !GroupColors.Contains(x, StringComparer.OrdinalIgnoreCase))))
            {
                var on = string.Equals(c, color, StringComparison.OrdinalIgnoreCase);
                var sw = new Clickable
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Margin = new Thickness(0, 0, 6, 6),
                    Background = c == null ? Palette.B(p.Tile) : Palette.B(c),
                    BorderBrush = Palette.B(on ? p.Fg : p.Border),
                    BorderThickness = new Thickness(on ? 2.5 : 1),
                    Child = c == null ? K.T("그룹", 9, p.MutedFg).Center() : on ? K.I("Check", 14, Palette.ReadableOn(Palette.C(c)), 3).Center() : null,
                    ToolTip = c == null ? "그룹 색 그대로" : c,
                };
                sw.Click += () => { color = c; Render(); };
                colors.Children.Add(sw);
            }
            host.Children.Add(Section("색상", colors));

            // 사진
            var ph = new WrapPanel();
            for (int i = 0; i < photos.Count; i++)
            {
                var idx = i;
                var cell = new Grid { Margin = new Thickness(0, 0, 8, 8) };
                var cover = Img.Cover(photos[i], 72, 72, 12);
                cover.Cursor = Cursors.Hand;
                cover.MouseLeftButtonUp += (_, _) => PhotoViewer.ShowUrls(photos, idx);
                cell.Children.Add(cover);
                var x = K.IconButton("X", () => { photos.RemoveAt(idx); Render(); }, "빼기", 22, 12, Colors.White, Color.FromArgb(0xAA, 0, 0, 0), 11);
                x.HorizontalAlignment = HorizontalAlignment.Right;
                x.VerticalAlignment = VerticalAlignment.Top;
                x.Margin = new Thickness(0, 3, 3, 0);
                cell.Children.Add(x);
                ph.Children.Add(cell);
            }
            if (photos.Count < 10)
            {
                var add = K.Press(K.Col(2, K.I("ImagePlus", 20, p.MutedFg).Center(), K.T($"{photos.Count}/10", 11, p.MutedFg).Center()).Center(), () => _ = AddPhotos(), p.Muted, radius: 12);
                add.Width = add.Height = 72;
                ph.Children.Add(add);
            }
            host.Children.Add(Section("사진", ph));
            host.Children.Add(Section("메모", memo));
            if (e != null)
                host.Children.Add(K.Muted($"{e.GroupName} · 등록: {e.CreatedByName}", 12).M(0, 4, 0, 0));
        }

        async Task AddPhotos()
        {
            var files = Uploads.PickImages();
            if (files == null) return;
            foreach (var f in files.Take(10 - photos.Count))
            {
                try { photos.Add(await Uploads.Upload(f, "event")); Render(); }
                catch (Exception ex) { Dialogs.Snack(ex is ApiException a ? a.Message : "사진을 올리지 못했습니다."); }
            }
        }

        FrameworkElement Row(string label, UIElement right) =>
            new Border { Child = K.Line(null, K.T(label, 15, p.Fg).M(0, 0, 12, 0), right), Padding = new Thickness(16, 8, 12, 8), MinHeight = 48 };

        FrameworkElement Section(string label, UIElement content) => K.Col(6, K.T(label, 13, p.MutedFg, FontWeights.SemiBold).M(4, 0, 0, 0), content).M(0, 0, 0, 14);

        async Task Save()
        {
            error.Visibility = Visibility.Collapsed;
            string Fail(string msg) { error.Text = msg; error.Visibility = Visibility.Visible; return msg; }
            var t = title.Text.Trim();
            if (t.Length == 0 && shiftId == null) { Fail("제목을 입력해 주세요."); return; }
            if (selected.Count == 0) { Fail("그룹을 하나 이상 골라 주세요."); return; }
            if (startDate.SelectedDate is not { } sd || endDate.SelectedDate is not { } ed) { Fail("날짜를 골라 주세요."); return; }
            if (ed < sd) { Fail("종료일은 시작일보다 빠를 수 없습니다."); return; }
            string? st = null, et = null;
            if (!allDay)
            {
                st = DateUtil.NormalizeTime(startTime.Text);
                et = DateUtil.NormalizeTime(endTime.Text);
                if (st == null || et == null) { Fail("시간을 HH:mm 형식으로 입력해 주세요. (예: 09:30)"); return; }
                if (sd == ed && string.CompareOrdinal(et, st) < 0) { Fail("종료 시간은 시작 시간보다 빠를 수 없습니다."); return; }
            }
            var opt = RepeatOptions[repeatIdx];
            int iv = 1;
            if (opt.unit != null && (!int.TryParse(interval.Text, out iv) || iv is < 1 or > 99)) { Fail("반복 간격은 1~99 사이로 입력해 주세요."); return; }

            string? scope = null;
            if (occurrence != null)
            {
                scope = await Nav.AskScope("반복 일정 수정", occurrence);
                if (scope == null) return;
            }
            var formStart = DateUtil.Ymd(sd);
            var formEnd = DateUtil.Ymd(ed);
            var start = scope == "all" && e?.SeriesStartDate != null ? DateUtil.AddDays(e.SeriesStartDate, DateUtil.DiffDays(occurrence!, formStart)) : formStart;
            var end = DateUtil.AddDays(start, DateUtil.DiffDays(formStart, formEnd));
            var repeat = scope == "one" ? null : opt.type;
            var loc = location.Text.Trim();
            var payload = new Dictionary<string, object?>
            {
                ["title"] = t,
                ["memo"] = memo.Text,
                ["location"] = loc,
                ["color"] = color,
                ["shiftId"] = shiftId,
                ["startDate"] = start,
                ["endDate"] = end,
                ["allDay"] = allDay,
                ["startTime"] = st,
                ["endTime"] = et,
                ["repeatType"] = repeat,
                ["repeatInterval"] = repeat != null && opt.unit != null ? iv : 1,
                ["repeatUntil"] = repeat != null && until.SelectedDate is { } u ? DateUtil.Ymd(u) : null,
                ["photos"] = photos,
                ["place"] = loc.Length > 0 && place != null && PlaceSearch.NameOf(place) == loc ? place : null,
            };
            if (editing) payload["groupId"] = selected.First();
            else payload["groupIds"] = selected.ToList();
            if (scope is "one" or "future") { payload["scope"] = scope; payload["occurrenceDate"] = occurrence; }
            if (canRemind) payload["remindMinutes"] = RemindOptions[remindIdx];
            try
            {
                if (editing) await ApiClient.Instance.UpdateEvent(e!.Id, payload);
                else await ApiClient.Instance.CreateEvent(payload);
                m!.Close();
                Nav.Changed();
                Dialogs.Snack(editing ? "일정을 저장했습니다." : "일정을 등록했습니다.");
            }
            catch (ApiException ex) { Fail(ex.Message); }
        }

        Render();
        var footer = K.Col(8, error, Dialogs.Buttons(K.Button("취소", () => m!.Close(), "outline"), K.Button(editing ? "저장" : "일정 등록", () => _ = Save())));
        m = Modal.Show(Modal.Frame(editing ? "일정 수정" : "일정 등록", host, () => m!.Close(), footer), 560, false, 820);
        title.Loaded += (_, _) => { title.Focus(); title.SelectAll(); };
    }
}

/// <summary>일정 상세 (웹 EventDetail): 정보 · 장소 · 사진 · 댓글 + 수정·복사·삭제</summary>
public static class EventDetail
{
    public static void Show(CalEvent e, string date)
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var group = Palette.C(e.GroupColor ?? "#A9C2F2");
        var body = new StackPanel();
        var when = e.StartDate == e.EndDate ? DateUtil.Korean(e.StartDate) : $"{DateUtil.Korean(e.StartDate)} ~ {DateUtil.Korean(e.EndDate)}";
        var head = K.Line(new Border { Width = 6, CornerRadius = new CornerRadius(3), Background = Palette.B(e.DisplayColor), Margin = new Thickness(0, 0, 14, 0) },
            K.Col(4, K.T(e.Label, 22, p.Fg, FontWeights.ExtraBold, wrap: true),
                K.Row(6, K.Dot(group, 8), K.Muted(e.GroupName ?? "", 13))));
        body.Children.Add(head.M(0, 0, 0, 16));

        var rows = new List<UIElement>
        {
            Info("Clock", when, e.AllDay ? "종일" : e.TimeText),
        };
        if (e.IsRepeating) rows.Add(Info("Repeat", RepeatText(e), e.RepeatUntil != null ? $"{DateUtil.Korean(e.RepeatUntil)}까지" : null));
        if (e.RemindMinutes != null) rows.Add(Info("Bell", "리마인드 " + EventSheet.RemindLabel(e.RemindMinutes, e.AllDay), null));
        if (!string.IsNullOrEmpty(e.Location))
        {
            var hasPlace = e.Place is { ValueKind: JsonValueKind.Object };
            rows.Add(Info("MapPin", e.Location!, hasPlace && e.Place!.Value.TryGetProperty("roadAddress", out var ra) ? ra.GetString() : null,
                hasPlace ? K.Row(6, K.Button("카카오맵", () => PlaceSearch.OpenMap(e.Place!.Value), "muted", "ExternalLink", 32, 12.5), K.Button("길찾기", () => PlaceSearch.OpenMap(e.Place!.Value, true), "pastel", null, 32, 12.5)) : null));
        }
        rows.Add(Info("User", $"등록: {e.CreatedByName}", null, K2.Avatar(e.CreatedByAvatar, e.CreatedByName, 24)));
        body.Children.Add(K.Group(rows.ToArray()).M(0, 0, 0, 14));

        var photos = Uploads.PhotosOf(e);
        if (photos.Count > 0)
        {
            var wrap = new WrapPanel();
            for (int i = 0; i < photos.Count; i++)
            {
                var idx = i;
                var c = Img.Cover(photos[i], 96, 96, 14);
                c.Margin = new Thickness(0, 0, 8, 8);
                c.Cursor = Cursors.Hand;
                c.MouseLeftButtonUp += (_, _) => PhotoViewer.ShowUrls(photos, idx);
                wrap.Children.Add(c);
            }
            body.Children.Add(wrap.M(0, 0, 0, 8));
        }
        if (!string.IsNullOrWhiteSpace(e.Memo))
            body.Children.Add(K.Box(K.T(e.Memo, 14, p.Fg, wrap: true), p.Muted, 14, new Thickness(14, 12, 14, 12)).M(0, 0, 0, 14));

        body.Children.Add(Comments(e));

        var footer = K.Line(K.Button("삭제", () => _ = Delete(), "dangerSoft", "Trash2", 40), new Border(),
            K.Button("복사", () => Copy(e), "muted", "Copy", 40).M(0, 0, 8, 0),
            K.Button("수정", () => { m!.Close(); Nav.EditEvent(e, date); }, "default", "Pencil", 40));
        m = Modal.Show(Modal.Frame("일정", body, () => m!.Close(), footer), 520, true, 820);

        async Task Delete()
        {
            string scope = "all";
            if (e.IsOccurrence)
            {
                var s = await Nav.AskScope("반복 일정 삭제", e.StartDate);
                if (s == null) return;
                scope = s;
            }
            else if (!await Dialogs.Confirm("일정 삭제", $"'{e.Label}' 일정을 삭제할까요?", "삭제", true)) return;
            try
            {
                if (scope == "all") await ApiClient.Instance.DeleteEvent(e.Id);
                else await ApiClient.Instance.DeleteEvent(e.Id, false, scope, e.StartDate);
                m!.Close();
                Nav.Changed();
                Dialogs.Snack("일정을 삭제했습니다.");
            }
            catch (ApiException ex) { Dialogs.Snack(ex.Message); }
        }

        FrameworkElement Info(string icon, string text, string? sub, UIElement? right = null) =>
            new Border { Child = K.Line(K.I(icon, 18, p.MutedFg).M(0, 0, 12, 0), K.Col(2, K.T(text, 14.5, p.Fg, wrap: true), sub != null ? K.Muted(sub, 12.5) : null), right), Padding = new Thickness(16, 12, 16, 12) };
    }

    static string RepeatText(CalEvent e)
    {
        var n = e.RepeatInterval;
        return e.RepeatType switch
        {
            "daily" => n > 1 ? $"{n}일마다" : "매일",
            "weekly" => n > 1 ? $"{n}주마다" : "매주",
            "monthly" => n > 1 ? $"{n}개월마다" : "매월",
            "yearly" => n > 1 ? $"{n}년마다" : "매년",
            "lunarYearly" => "음력 매년",
            _ => "반복",
        };
    }

    /// <summary>다른 날짜로 복사 (POST /events/:id/copy {dates})</summary>
    static void Copy(CalEvent e)
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var dates = new SortedSet<string>();
        var cal = new System.Windows.Controls.Calendar { SelectionMode = CalendarSelectionMode.MultipleRange, DisplayDate = DateUtil.Parse(e.StartDate), HorizontalAlignment = HorizontalAlignment.Center };
        var info = K.Muted("복사할 날짜를 고르세요. (Ctrl 로 여러 날)", 13);
        cal.SelectedDatesChanged += (_, _) =>
        {
            dates.Clear();
            foreach (var d in cal.SelectedDates) dates.Add(DateUtil.Ymd(d));
            info.Text = dates.Count == 0 ? "복사할 날짜를 고르세요. (Ctrl 로 여러 날)" : $"{dates.Count}일 선택";
        };
        async Task Run()
        {
            if (dates.Count == 0) return;
            try
            {
                await ApiClient.Instance.PostJ($"/events/{e.Id}/copy", new { dates = dates.ToList() });
                m!.Close();
                Nav.Changed();
                Dialogs.Snack($"{dates.Count}일에 복사했습니다.");
            }
            catch (ApiException ex) { Dialogs.Snack(ex.Message); }
        }
        m = Modal.Show(Modal.Frame("일정 복사", K.Col(10, K.Semi(e.Label, 15), cal, info), () => m!.Close(), K.Button("복사", () => _ = Run())), 400);
    }

    static FrameworkElement Comments(CalEvent e)
    {
        var p = ThemeManager.Current;
        var list = new StackPanel();
        var input = K.Input("댓글 달기", maxLength: 1000);
        var count = K.T("", 13, p.MutedFg, FontWeights.SemiBold);
        async Task Load()
        {
            try
            {
                var r = await ApiClient.Instance.SendAsync<CommentsResult>(HttpMethod.Get, $"/events/{e.Id}/comments");
                list.Children.Clear();
                count.Text = r.Comments.Count > 0 ? r.Comments.Count.ToString() : "";
                foreach (var c in r.Comments) list.Children.Add(Row(c));
                if (r.Comments.Count == 0) list.Children.Add(K.Muted("첫 댓글을 남겨 보세요.", 13).M(0, 4, 0, 8));
            }
            catch (ApiException ex) { list.Children.Clear(); list.Children.Add(K.Muted(ex.Message, 13)); }
        }
        FrameworkElement Row(Comment c)
        {
            var mine = c.UserId == Session.User?.Id;
            var del = mine ? K.IconButton("Trash2", () => _ = Del(c), "삭제", 28, 14) : null;
            return K.Line(K2.Avatar(c.UserAvatar, c.UserName, 32).M(0, 0, 10, 0),
                K.Col(2, K.Row(6, K.Semi(c.UserName, 13.5), K.Muted(DateUtil.Relative(c.CreatedAt), 11.5)), K.T(c.Body, 14, p.Fg, wrap: true)), del).M(0, 0, 0, 12);
        }
        async Task Del(Comment c)
        {
            if (!await Dialogs.Confirm("댓글 삭제", "이 댓글을 삭제할까요?", "삭제", true)) return;
            await Dialogs.Run(async () => { await ApiClient.Instance.DeleteJ($"/events/{e.Id}/comments/{c.Id}"); await Load(); });
        }
        async Task Send()
        {
            var text = input.Text.Trim();
            if (text == "") return;
            await Dialogs.Run(async () => { await ApiClient.Instance.PostJ($"/events/{e.Id}/comments", new { body = text }); input.Text = ""; await Load(); });
        }
        input.KeyDown += (_, k) => { if (k.Key == Key.Enter) _ = Send(); };
        _ = Load();
        return K.Col(10,
            K.Row(6, K.I("MessageSquareText", 16), K.T("댓글", 15, p.Fg, FontWeights.Bold), count),
            list,
            K.Line(null, input, K.IconButton("SendHorizontal", () => _ = Send(), "보내기", 40, 18, p.PrimaryFg, p.Primary).M(8, 0, 0, 0)));
    }
}

/// <summary>그날 목록 (웹 DayPeek): 일정 · 할 일 + 추가 버튼</summary>
public static class DayPeek
{
    public static void Show(string date)
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var host = new StackPanel();
        async Task Load()
        {
            var (ev, _) = await Session.LoadEventsAsync(date, date, "day-" + date);
            var (td, _) = await Session.LoadTodosAsync(date, date, "dayt-" + date);
            host.Children.Clear();
            var events = Session.Visible(ev).OrderByDescending(x => x.AllDay).ThenBy(x => x.StartTime ?? "", StringComparer.Ordinal).ToList();
            host.Children.Add(K.T($"일정 {events.Count}", 13, p.MutedFg, FontWeights.SemiBold).M(4, 0, 0, 6));
            if (events.Count == 0) host.Children.Add(K.Muted("이날 일정이 없습니다.", 13.5).M(4, 0, 0, 12));
            foreach (var e in events) host.Children.Add(SidePanel.EventRow(e, date, () => { m!.Close(); Nav.OpenEvent(e, date); }).M(0, 0, 0, 6));
            host.Children.Add(K.T($"할 일 {td.Count(t => t.Done)}/{td.Count}", 13, p.MutedFg, FontWeights.SemiBold).M(4, 12, 0, 6));
            if (td.Count == 0) host.Children.Add(K.Muted("이날 할 일이 없습니다.", 13.5).M(4, 0, 0, 12));
            foreach (var t in td) host.Children.Add(SidePanel.TodoRow(t, async () => await Load(), () => { m!.Close(); Nav.EditTodo(t); }));
        }
        var d = DateUtil.Parse(date);
        var hol = Holidays.NameOf(d);
        var footer = Dialogs.Buttons(K.Button("할 일 추가", () => { m!.Close(); Nav.NewTodo(date); }, "muted", "ListTodo"), K.Button("일정 추가", () => { m!.Close(); Nav.NewEvent(date); }, "default", "Plus"));
        m = Modal.Show(Modal.Frame(DateUtil.Korean(date), host, () => m!.Close(), footer, hol ?? (DateUtil.SolarToLunarText(d) is { } l ? $"음력 {l}" : null)), 480);
        _ = Load();
    }
}

/// <summary>할 일 등록·수정 (웹 TodoFormDialog)</summary>
public static class TodoForm
{
    public static void Show(TodoItem? t, string date)
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var editing = t != null;
        var title = K.Input("할 일", t?.Title ?? "", maxLength: 100);
        var memo = K.Input("메모", t?.Memo ?? "", true, 1000);
        var day = new DatePicker { SelectedDate = DateUtil.Parse(t?.Date ?? date) };
        var icon = t?.Icon ?? Session.TodoIcon;
        var iconHost = new ContentControl();
        void Icons() => iconHost.Content = K.Segmented([("flower", "🌸 꽃"), ("star", "⭐ 별")], icon, v => { icon = v; Icons(); }, 34, 14, true);
        Icons();
        var error = K.T("", 13, p.Destructive, wrap: true);
        async Task Save()
        {
            if (title.Text.Trim() == "") { error.Text = "할 일을 입력해 주세요."; return; }
            if (day.SelectedDate is not { } d) { error.Text = "날짜를 골라 주세요."; return; }
            var payload = new { title = title.Text.Trim(), memo = memo.Text, date = DateUtil.Ymd(d), icon };
            try
            {
                if (editing) await ApiClient.Instance.UpdateTodo(t!.Id, payload);
                else await ApiClient.Instance.CreateTodo(payload);
                m!.Close();
                Nav.Changed();
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        }
        async Task Delete()
        {
            if (!await Dialogs.Confirm("할 일 삭제", $"'{t!.Title}' 할 일을 삭제할까요?", "삭제", true)) return;
            await Dialogs.Run(async () => { await ApiClient.Instance.DeleteTodo(t.Id); m!.Close(); Nav.Changed(); });
        }
        title.KeyDown += (_, k) => { if (k.Key == Key.Enter) _ = Save(); };
        var body = K.Col(14, title, K.Col(6, K.Label("날짜"), day), K.Col(6, K.Label("표시"), iconHost), memo, error);
        var footer = K.Line(editing ? K.Button("삭제", () => _ = Delete(), "dangerSoft", "Trash2") : null, new Border(),
            K.Button("취소", () => m!.Close(), "outline").M(0, 0, 8, 0), K.Button(editing ? "저장" : "할 일 등록", () => _ = Save()));
        m = Modal.Show(Modal.Frame(editing ? "할 일 수정" : "할 일 등록", body, () => m!.Close(), footer), 440);
        title.Loaded += (_, _) => title.Focus();
    }
}
