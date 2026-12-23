using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>
/// 자체 점검 (OURSHARECAL_DEBUG_OPEN=selftest): 화면을 열고 다시 짜는 길을 차례로 눌러 보고,
/// 예외가 나면 data\selftest.log 에 적는다. 서버에 저장하는 버튼(등록·저장·삭제 등)은 누르지 않는다.
/// </summary>
public partial class MainWindow
{
    static readonly string[] Deny = ["등록", "저장", "삭제", "취소", "로그아웃", "나가기", "탈퇴", "보내기", "초대", "가져오기", "내보내기", "만들기", "변경", "수정", "복사", "읽음", "/10", "보기"];
    static readonly string[] DenyTip = ["닫기", "장소 검색", "빼기", "저장", "삭제"];

    async Task SelfTest()
    {
        var log = Path.Combine(AppInfo.DataDir, "selftest.log");
        File.WriteAllText(log, $"[{DateTime.Now:HH:mm:ss}] 자체 점검 시작\n");
        int fails = 0, steps = 0;
        async Task Step(string name, Func<Task> act)
        {
            steps++;
            try { await act(); UpdateLayout(); await Task.Delay(250); File.AppendAllText(log, $"ok   {name}\n"); }
            catch (Exception e) { fails++; File.AppendAllText(log, $"FAIL {name}\n{e}\n\n"); }
        }
        Task Do(Action a) { a(); return Task.CompletedTask; }
        void CloseAll() { while (Modal.CloseTop()) { } }

        await Task.Delay(2500);

        await Step("글꼴 Pretendard 확인", () => Do(() =>
        {
            foreach (var w in new[] { FontWeights.Normal, FontWeights.Medium, FontWeights.SemiBold, FontWeights.Bold, FontWeights.ExtraBold })
            {
                if (!new Typeface(K.Font, FontStyles.Normal, w, FontStretches.Normal).TryGetGlyphTypeface(out var g) || !g.FontUri.ToString().Contains("pretendard", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"{w}: Pretendard 가 아님 ({g?.FontUri})");
                if (!g.CharacterToGlyphMap.ContainsKey('한')) throw new Exception($"{w}: 한글 글자 없음");
                File.AppendAllText(log, $"     {w} → {Path.GetFileName(g.FontUri.LocalPath)}{g.FontUri.Fragment}\n");
            }
        }));

        var theme = AppSettings.Current.Theme;
        await Step("테마 바꾸기 1", () => Do(ThemeManager.Toggle));
        await Step("테마 바꾸기 2", () => Do(ThemeManager.Toggle));
        await Step("테마 되돌리기", () => Do(() => ThemeManager.SetMode(theme ?? "system")));

        var collapsed = AppSettings.Current.PanelCollapsed;
        for (int i = 0; i < 4; i++)
            await Step($"패널 접기/펴기 {i}", () => Do(() => { AppSettings.Current.PanelCollapsed = !AppSettings.Current.PanelCollapsed; Session.NotifySettingsChanged(); }));
        AppSettings.Current.PanelCollapsed = collapsed;

        var tab = AppSettings.Current.PanelTab;
        foreach (var t in new[] { "summary", "chat", "noti", "chat", "summary", "noti" })
            await Step($"패널 탭 {t}", () => Do(() => { AppSettings.Current.PanelTab = t; panel?.Rebuild(); }));
        await Step("패널 접은 채 탭 바꾸기", () => Do(() => { AppSettings.Current.PanelCollapsed = true; Session.NotifySettingsChanged(); AppSettings.Current.PanelTab = "chat"; panel?.Rebuild(); AppSettings.Current.PanelCollapsed = false; Session.NotifySettingsChanged(); }));
        AppSettings.Current.PanelCollapsed = collapsed;

        if (ChatStore.Rooms.FirstOrDefault() is { } room)
        {
            await Step("대화방 열기", () => Do(() => panel?.OpenRoom(room.Id)));
            await Task.Delay(1500);
            await Step("대화 탭 다시 짜기 (방 연 채)", () => Do(() => { AppSettings.Current.PanelTab = "summary"; panel?.Rebuild(); AppSettings.Current.PanelTab = "chat"; panel?.Rebuild(); }));
            await Step("대화방 다시 열기", () => Do(() => panel?.OpenRoom(room.Id)));
        }
        AppSettings.Current.PanelTab = tab;
        panel?.Rebuild();

        foreach (var pg in new[] { "account", "security", "calendar", "display", "notifications", "widgets", "groups", "shifts", "ics", "guide", "patch", "about", "account" })
            await Step($"설정 {pg}", () => Do(() => Nav.Settings(pg)));
        await Step("설정 닫고 다시 열기", () => Do(() => { CloseAll(); Nav.Settings("display"); }));
        await Step("설정 두 번째 닫고 다시 열기", () => Do(() => { CloseAll(); Nav.Settings("account"); }));
        CloseAll();

        await Step("새 일정 열기", () => Do(() => Nav.NewEvent(grid.Selected)));
        await ClickAll("새 일정", Step);
        CloseAll();
        if (events.FirstOrDefault() is { } ev)
        {
            await Step("일정 보기", () => Do(() => Nav.OpenEvent(ev, ev.StartDate)));
            await Task.Delay(1000);
            CloseAll();
            await Step("일정 수정 화면", () => Do(() => Nav.EditEvent(ev, ev.StartDate)));
            await ClickAll("일정 수정", Step);
            CloseAll();
        }
        await Step("할 일 화면", () => Do(() => Nav.NewTodo(grid.Selected)));
        await ClickAll("할 일", Step);
        CloseAll();
        await Step("그룹 만들기 화면", () => Do(() => GroupModals.Create(() => { })));
        await ClickAll("그룹 만들기", Step);
        CloseAll();
        if (Session.Groups.FirstOrDefault(g => !g.IsPersonal) is { } grp)
        {
            await Step("그룹 관리 화면", () => Do(() => GroupModals.Manage(grp, () => { })));
            await Task.Delay(1000);
            CloseAll();
        }
        await Step("설정 파일에 위치 없는 위젯 저장", () => Do(() =>
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new AppSettings { Widgets = { new WidgetConfig() } }, Json.Pretty);
            var back = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json, Json.Pretty)!;
            if (!double.IsNaN(back.Widgets[0].Left)) throw new Exception("NaN 이 안 돌아옴");
        }));
        await Step("달력 배경: 이 PC 만 올리기 → 저장 → 서버 값 확인 → 되돌리기 → 사진 삭제 확인", BackgroundRoundTrip);
        await Step("하루 보기", () => Do(() => Nav.OpenDay(grid.Selected)));
        await Task.Delay(800);
        CloseAll();
        await Step("달 고르기", () => Do(() => MonthPicker.Show(grid.FocusMonth, (y, m) => grid.ShowMonth(y, m))));
        CloseAll();
        await Step("검색", () => Do(SearchDialog.Show));
        CloseAll();
        await Step("다음 달 / 이전 달", () => Do(() => { grid.MoveMonth(1); grid.MoveMonth(-1); }));
        await Step("오늘로", () => Do(() => GoTo(DateUtil.Today)));
        await Step("모두 새로 고침", ReloadAll);
        await Step("모두 새로 고침 2", ReloadAll);

        File.AppendAllText(log, $"[{DateTime.Now:HH:mm:ss}] 끝: {steps}단계, 실패 {fails}\n");
        Application.Current.Shutdown();
    }

    /// <summary>
    /// 달력 배경 왕복 확인. 이 PC 의 기기별 배경(calendarBgBy.pc)만 쓰고, 끝나면 원래 값으로 되돌린다
    /// (다른 기기·공통 배경은 건드리지 않음). 되돌린 뒤 서버가 안 쓰는 사진을 지웠는지도 본다.
    /// </summary>
    static async Task BackgroundRoundTrip()
    {
        var before = Session.S.CalendarBgBy is { } d ? new Dictionary<string, object?>(d.Select(kv => new KeyValuePair<string, object?>(kv.Key, kv.Value))) : [];
        // 작은 그라데이션 JPEG
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) dc.DrawRectangle(new LinearGradientBrush(Colors.SkyBlue, Colors.Pink, 45), null, new Rect(0, 0, 160, 100));
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(160, 100, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(v);
        var enc = new System.Windows.Media.Imaging.JpegBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        var path = Path.Combine(Path.GetTempPath(), "oursharecal-bgtest.jpg");
        using (var f = File.Create(path)) enc.Save(f);
        var url = await Uploads.Upload(path, "background");
        File.Delete(path);
        try
        {
            var with = new Dictionary<string, object?>(before) { [Session.BgDevice] = new { url, dim = 0.3 } };
            await Session.SaveSettingsPatchAsync(new() { ["calendarBgBy"] = with });
            if (Session.Background?.Url != url || Session.Background.Dim != 0.3) throw new Exception($"서버 값이 다름: {Session.Background?.Url} {Session.Background?.Dim}");
            if (!Session.BgIsOwn) throw new Exception("이 PC 만 배경으로 안 잡힘");
        }
        finally
        {
            await Session.SaveSettingsPatchAsync(new() { ["calendarBgBy"] = before });
        }
        await Task.Delay(1500);
        try { await ApiClient.Instance.GetBytesAsync(url); throw new Exception("되돌린 뒤에도 사진이 남아 있음"); }
        catch (ApiException) { }
    }

    /// <summary>맨 위 모달 안의 누를 수 있는 것(칩·스위치·색 등)을 하나씩 누르고, 콤보 상자 값을 바꿔 본다</summary>
    async Task ClickAll(string where, Func<string, Func<Task>, Task> step)
    {
        for (int i = 0; i < 60; i++)
        {
            var top = Modal.Host?.Children.OfType<Grid>().LastOrDefault();
            if (top == null) return;
            var list = Find<Clickable>(top).Where(Safe).ToList();
            if (i >= list.Count) break;
            var c = list[i];
            await step($"{where}: 누르기 #{i} '{TextOf(c)}'", () => { c.PerformClick(); return Task.CompletedTask; });
            // 누른 뒤 새 모달(장소 검색 등)이 떴으면 닫는다
            while (Modal.Host?.Children.OfType<Grid>().LastOrDefault() is { } now && now != top) Modal.CloseTop();
        }
        for (int round = 0; round < 2; round++)
        {
            var top = Modal.Host?.Children.OfType<Grid>().LastOrDefault();
            if (top == null) return;
            foreach (var (cb, idx) in Find<ComboBox>(top).Where(x => !x.IsEditable).Select((x, n) => (x, n)).ToList())
                for (int k = cb.Items.Count - 1; k >= 0; k--)
                {
                    var kk = k;
                    await step($"{where}: 선택 #{idx} → {cb.Items[kk]}", () => { cb.SelectedIndex = kk; return Task.CompletedTask; });
                }
        }
    }

    static bool Safe(Clickable c)
    {
        var text = TextOf(c);
        if (Deny.Any(text.Contains)) return false;
        if (c.ToolTip is string tip && DenyTip.Any(tip.Contains)) return false;
        return c.IsVisible && c.IsEnabled;
    }

    static string TextOf(DependencyObject d) => string.Join(" ", Find<TextBlock>(d).Select(t => t.Text)).Trim();

    static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var ch = VisualTreeHelper.GetChild(root, i);
            if (ch is T t) yield return t;
            foreach (var x in Find<T>(ch)) yield return x;
        }
    }
}
