using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;
using ourShareCal_WIN.Widgets;

namespace ourShareCal_WIN.Views;

/// <summary>
/// 설정 (웹 SettingsModal + app/prefs/*): 왼쪽 메뉴, 오른쪽 내용.
/// </summary>
public static class SettingsModal
{
    static Palette P => ThemeManager.Current;
    static Modal? modal;
    static string page = "home";
    static readonly ContentControl right = new();
    static readonly ContentControl left = new();

    public static void Show(string? start = null)
    {
        modal?.Close();
        page = start ?? "account";
        var g = new Grid { Height = 680 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        K.Free(left);
        K.Free(right);
        var leftBox = new Border { Child = left, Background = Palette.B(P.Surface), CornerRadius = new CornerRadius(24, 0, 0, 24), BorderBrush = Palette.B(P.Border), BorderThickness = new Thickness(0, 0, 1, 0) };
        g.Children.Add(leftBox);
        Grid.SetColumn(right, 1);
        g.Children.Add(right);
        modal = Modal.Show(g, 980, true, 720);
        modal.Closed += () => { modal = null; K.Free(left); K.Free(right); };
        Render();
    }

    static void Go(string p) { page = p; Render(); }

    static void Render()
    {
        RenderMenu();
        FrameworkElement body = page switch
        {
            "account" => Account(),
            "security" => Security(),
            "calendar" => CalendarPage(),
            "display" => Display(),
            "notifications" => Notifications(),
            "groups" => Groups(),
            "shifts" => Shifts(),
            "widgets" => WidgetsPage(),
            "guide" => GuidePage(),
            "patch" => PatchNotes(),
            "about" => About(),
            "admin" => Admin(),
            "ics" => Ics(),
            _ => Account(),
        };
        var titles = new Dictionary<string, string>
        {
            ["account"] = "계정", ["security"] = "2단계 인증", ["calendar"] = "캘린더", ["display"] = "화면", ["notifications"] = "알림", ["groups"] = "그룹 관리",
            ["shifts"] = "시간대 별명", ["widgets"] = "바탕화면 위젯", ["guide"] = "사용설명서", ["patch"] = "패치노트", ["about"] = "정보", ["admin"] = "회원 관리", ["ics"] = "일정 가져오기 (ICS)",
        };
        var dock = new DockPanel();
        var head = K.Line(null, K.T(titles.GetValueOrDefault(page, "설정"), 22, P.Fg, FontWeights.Bold), K.IconButton("X", () => modal?.Close(), "닫기", 36, 18));
        head.Margin = new Thickness(28, 22, 18, 12);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        dock.Children.Add(K.Scroll(new Border { Child = K.Free(body), Padding = new Thickness(28, 0, 28, 28) }));
        right.Content = dock.Enter(10);
    }

    static void RenderMenu()
    {
        var u = Session.User;
        var col = new StackPanel { Margin = new Thickness(12, 20, 12, 12) };
        col.Children.Add(K.T("설정", 22, P.Fg, FontWeights.Bold).M(12, 0, 0, 14));
        void Item(string id, string icon, string label, int badge = 0, UIElement? lead = null)
        {
            var on = page == id;
            var c = K.Press(K.Line(lead ?? K.I(icon, 18, on ? P.Blue.Sub : P.MutedFg).M(0, 0, 12, 0), K.T(label, 14.5, on ? P.Fg : P.Fg, on ? FontWeights.SemiBold : FontWeights.Medium, maxLines: 1), badge > 0 ? K.Badge(badge) : null),
                () => Go(id), on ? P.Tile : null, radius: 12, padding: new Thickness(12, 10, 12, 10));
            if (on) c.Effect = K.Shadow(0.06, 8, 1);
            c.Margin = new Thickness(0, 0, 0, 2);
            col.Children.Add(c);
        }
        Item("account", "UserRound", u?.Name ?? "계정", 0, K2.Avatar(u?.AvatarUrl, u?.Name, 28).M(0, 0, 10, 0));
        Item("security", "ShieldCheck", "2단계 인증");
        col.Children.Add(K.Divider(6));
        Item("calendar", "CalendarCog", "캘린더");
        Item("display", "MonitorCog", "화면");
        Item("notifications", "BellRing", "알림 · 시작");
        Item("widgets", "LayoutGrid", "바탕화면 위젯");
        Item("groups", "Users", "그룹 관리");
        Item("shifts", "CalendarClock", "시간대 별명");
        Item("ics", "FileUp", "일정 가져오기");
        col.Children.Add(K.Divider(6));
        Item("guide", "BookOpen", "사용설명서");
        Item("patch", "Megaphone", "패치노트", Guide.PatchBadge);
        Item("about", "Info", "정보");
        if (u?.IsAdmin == true) Item("admin", "UserCheck", "회원 관리");
        var dock = new DockPanel();
        var logout = K.Press(K.Row(10, K.I("LogOut", 18, P.Destructive), K.T("로그아웃", 14.5, P.Destructive, FontWeights.Medium)), async () =>
        {
            if (!await Dialogs.Confirm("로그아웃", "이 PC 에서 로그아웃할까요?", "로그아웃", true)) return;
            modal?.Close();
            await App.Current.LogoutAsync();
        }, radius: 12, padding: new Thickness(12, 10, 12, 10));
        logout.Margin = new Thickness(12, 0, 12, 16);
        DockPanel.SetDock(logout, Dock.Bottom);
        dock.Children.Add(logout);
        dock.Children.Add(K.Scroll(col));
        left.Content = dock;
    }

    static FrameworkElement Section(string? title, params UIElement?[] rows) =>
        K.Col(8, title != null ? K.T(title, 13, P.MutedFg, FontWeights.SemiBold).M(4, 0, 0, 0) : null, K.Group(rows)).M(0, 0, 0, 20);

    static FrameworkElement Choice<TV>(string title, string? sub, IEnumerable<(TV, string)> options, TV value, Action<TV> set) =>
        new Border
        {
            Padding = new Thickness(16, 12, 16, 12),
            Child = K.Col(10, K.Col(2, K.Semi(title, 15), sub != null ? K.Muted(sub, 12.5, true) : null), K.Segmented(options, value, v => { set(v); Render(); }, 34, 13.5, true)),
        };

    // ------------------------------------------------------------ 계정

    static FrameworkElement Account()
    {
        var u = Session.User!;
        var avatar = K2.Avatar(u.AvatarUrl, u.Name, 88);
        var top = K.Col(10, avatar.Center(), K.T(u.Name, 20, P.Fg, FontWeights.Bold).Center(), K.Muted(u.Email, 13.5).Center(),
            K.Row(8, K.Button("사진 바꾸기", () => _ = ChangeAvatar(), "muted", "Camera", 36, 13), string.IsNullOrEmpty(u.AvatarUrl) ? null : K.Button("사진 지우기", () => _ = SetAvatar(null), "ghost", null, 36, 13)).Center());
        var kakaoRow = K.ListRow("Link", "카카오 연결", u.KakaoLinked ? "카카오로도 로그인할 수 있습니다" : "연결하면 카카오로 로그인할 수 있습니다",
            right: u.KakaoLinked ? K.Button("연결 해제", () => _ = Unlink(), "outline", height: 32, fontSize: 13) : K.Button("연결", () => _ = Link(), "pastel", height: 32, fontSize: 13));
        return K.Col(0, top.M(0, 0, 0, 24),
            Section("내 정보",
                K.ListRow("UserPen", "이름", null, u.Name, () => _ = ChangeName()),
                K.ListRow("Mail", "이메일", null, u.Email, chevron: false),
                kakaoRow),
            Section("비밀번호", K.ListRow("KeyRound", "비밀번호 변경", "현재 비밀번호를 확인한 뒤 바꿉니다", onClick: ChangePassword)));
    }

    static async Task ChangeAvatar()
    {
        var f = Uploads.PickImages(false);
        if (f == null) return;
        await Dialogs.Run(async () => await SetAvatar(await Uploads.Upload(f[0], "avatar")), "사진을 바꾸지 못했습니다");
    }

    static async Task SetAvatar(string? url)
    {
        await Dialogs.Run(async () =>
        {
            await ApiClient.Instance.PutJ("/auth/me/avatar", new { url });
            await Session.RefreshMeAsync();
            Render();
        });
    }

    static async Task ChangeName()
    {
        var name = await Dialogs.Prompt("이름 변경", "그룹 멤버에게 보이는 이름입니다.", Session.User!.Name, "이름", "변경", 30);
        if (string.IsNullOrWhiteSpace(name)) return;
        await Dialogs.Run(async () => { await ApiClient.Instance.PutJ("/auth/me/name", new { name = name.Trim() }); await Session.RefreshMeAsync(); Render(); Dialogs.Snack("이름을 바꿨습니다."); });
    }

    static async Task Link()
    {
        await Dialogs.Run(async () =>
        {
            var r = await ApiClient.Instance.PostJ("/auth/kakao/link", new { platform = "app" });
            var res = await Kakao.OpenAsync(r.GetProperty("url").GetString()!, Application.Current.MainWindow);
            var msg = Kakao.Message(res);
            if (msg != null) Dialogs.Snack(msg);
            await Session.RefreshMeAsync();
            Render();
        });
    }

    static async Task Unlink()
    {
        if (!await Dialogs.Confirm("카카오 연결 해제", "카카오로 로그인할 수 없게 됩니다. 해제할까요?", "해제", true)) return;
        await Dialogs.Run(async () => { await ApiClient.Instance.DeleteJ("/auth/kakao/link"); await Session.RefreshMeAsync(); Render(); });
    }

    static void ChangePassword()
    {
        Modal? m = null;
        var (cg, cur) = K.Password("현재 비밀번호");
        var (ng, nw) = K.Password("새 비밀번호 (8자 이상)");
        var (kg, nw2) = K.Password("새 비밀번호 확인");
        var err = K.T("", 13, P.Destructive, wrap: true);
        async Task Save()
        {
            if (nw.Password.Length < 8) { err.Text = "새 비밀번호는 8자 이상이어야 합니다."; return; }
            if (nw.Password != nw2.Password) { err.Text = "새 비밀번호가 서로 다릅니다."; return; }
            try
            {
                await ApiClient.Instance.PostJ("/auth/password/change", new { currentPassword = cur.Password, newPassword = nw.Password });
                m!.Close();
                Dialogs.Snack("비밀번호를 바꿨습니다.");
            }
            catch (ApiException e) { err.Text = e.Message; }
        }
        m = Modal.Show(Modal.Frame("비밀번호 변경", K.Col(12, cg, ng, kg, err), () => m!.Close(), K.Button("변경", () => _ = Save())), 420);
    }

    // ------------------------------------------------------------ 2단계 인증

    static FrameworkElement Security()
    {
        var host = new StackPanel();
        host.Children.Add(K.Muted("불러오는 중…", 13));
        _ = Load();
        return host;

        async Task Load()
        {
            try
            {
                var r = await ApiClient.Instance.GetJ("/auth/mfa");
                var on = r.GetProperty("enabled").GetBoolean();
                host.Children.Clear();
                host.Children.Add(K.Box(K.Line(K.I(on ? "ShieldCheck" : "ShieldOff", 28, on ? P.Green.Fg : P.MutedFg).M(0, 0, 14, 0),
                    K.Col(2, K.T(on ? "2단계 인증 사용 중" : "2단계 인증 꺼짐", 16, P.Fg, FontWeights.SemiBold),
                        K.Muted(on ? $"로그인할 때 OTP 앱 코드를 한 번 더 확인합니다. 남은 복구 코드 {r.GetProperty("recoveryLeft").GetInt32()}개" : "켜면 비밀번호가 새어도 OTP 앱 코드 없이는 로그인할 수 없습니다.", 13, true))),
                    on ? P.Green.Bg : P.Muted, 16, new Thickness(18)).M(0, 0, 0, 16));
                if (on)
                    host.Children.Add(Section(null,
                        K.ListRow("RefreshCw", "복구 코드 새로 만들기", "예전 복구 코드는 더 쓸 수 없게 됩니다", onClick: () => _ = NewCodes()),
                        K.ListRow("ShieldOff", "2단계 인증 끄기", null, onClick: () => _ = Disable(), titleColor: P.Destructive)));
                else host.Children.Add(K.Button("2단계 인증 켜기", () => _ = Setup(), "default", "ShieldCheck"));
            }
            catch (ApiException e) { host.Children.Clear(); host.Children.Add(K.Muted(e.Message, 13)); }
        }

        async Task Setup()
        {
            var (pg, pw) = K.Password("비밀번호");
            var tcs = new TaskCompletionSource<bool>();
            Modal? m = null;
            m = Modal.Show(Modal.Frame("2단계 인증 켜기", K.Col(10, K.Muted("본인 확인을 위해 비밀번호를 입력하세요.", 13.5, true), pg), () => m!.Close(), K.Button("다음", () => { tcs.TrySetResult(true); m!.Close(); })), 420);
            m.Closed += () => tcs.TrySetResult(false);
            if (!await tcs.Task) return;
            JsonElement r;
            try { r = await ApiClient.Instance.PostJ("/auth/mfa/setup", new { password = pw.Password }); }
            catch (ApiException e) { Dialogs.Snack(e.Message); return; }
            var secret = r.GetProperty("secret").GetString()!;
            var code = K.Input("6자리 코드", maxLength: 6);
            var err = K.T("", 13, P.Destructive);
            Modal? m2 = null;
            async Task Enable()
            {
                try
                {
                    var res = await ApiClient.Instance.PostJ("/auth/mfa/enable", new { code = code.Text.Trim() });
                    m2!.Close();
                    ShowCodes(res.GetProperty("recoveryCodes").EnumerateArray().Select(x => x.GetString()!).ToList());
                    Render();
                }
                catch (ApiException e) { err.Text = e.Message; }
            }
            var keyBox = K.Input("", Regex.Replace(secret, ".{4}", "$0 ").Trim());
            keyBox.IsReadOnly = true;
            keyBox.FontSize = 16;
            m2 = Modal.Show(Modal.Frame("OTP 앱에 추가", K.Col(12,
                K.T("1. Google Authenticator 같은 OTP 앱에서 '설정 키 입력'으로 아래 키를 넣으세요.", 14, P.Fg, wrap: true),
                K.Line(null, keyBox, K.IconButton("Copy", () => { Clipboard.SetText(secret); Dialogs.Snack("복사했습니다."); }, "복사", 40, 18, bg: P.Muted).M(8, 0, 0, 0)),
                K.T("2. OTP 앱에 나온 6자리 코드를 입력하세요.", 14, P.Fg, wrap: true), code, err),
                () => m2!.Close(), K.Button("켜기", () => _ = Enable())), 460);
        }

        void ShowCodes(List<string> codes)
        {
            Modal? m = null;
            var text = string.Join("\n", codes);
            var box = K.Input("", text, true);
            box.IsReadOnly = true;
            box.FontFamily = new FontFamily("Consolas");
            box.FontSize = 15;
            m = Modal.Show(Modal.Frame("복구 코드", K.Col(12, K.Muted("OTP 앱을 잃어버렸을 때 한 번씩 쓸 수 있는 코드입니다. 안전한 곳에 저장해 두세요.", 13.5, true), box,
                K.Button("복사", () => { Clipboard.SetText(text); Dialogs.Snack("복사했습니다."); }, "muted", "Copy")), () => m!.Close(), K.Button("저장했습니다", () => m!.Close())), 420, false);
        }

        async Task NewCodes()
        {
            var code = await Dialogs.Prompt("복구 코드 새로 만들기", "OTP 앱의 6자리 코드를 입력하세요.", "", "6자리 코드", "만들기", 6);
            if (string.IsNullOrWhiteSpace(code)) return;
            try { var r = await ApiClient.Instance.PostJ("/auth/mfa/recovery-codes", new { code = code.Trim() }); ShowCodes(r.GetProperty("recoveryCodes").EnumerateArray().Select(x => x.GetString()!).ToList()); Render(); }
            catch (ApiException e) { Dialogs.Snack(e.Message); }
        }

        async Task Disable()
        {
            Modal? m = null;
            var (pg, pw) = K.Password("비밀번호");
            var code = K.Input("OTP 코드 또는 복구 코드");
            var err = K.T("", 13, P.Destructive);
            async Task Run()
            {
                try { await ApiClient.Instance.PostJ("/auth/mfa/disable", new { password = pw.Password, code = code.Text.Trim() }); m!.Close(); Render(); Dialogs.Snack("2단계 인증을 껐습니다."); }
                catch (ApiException e) { err.Text = e.Message; }
            }
            m = Modal.Show(Modal.Frame("2단계 인증 끄기", K.Col(12, pg, code, err), () => m!.Close(), K.Button("끄기", () => _ = Run(), "danger")), 420);
            await Task.CompletedTask;
        }
    }

    // ------------------------------------------------------------ 캘린더

    static FrameworkElement CalendarPage()
    {
        var s = Session.S;
        void Save(Action<UserUiSettings> a) => _ = Session.SaveSettingsAsync(a);
        return K.Col(0,
            Section("달력",
                Choice("한 주의 시작", null, [("sun", "일요일"), ("mon", "월요일")], Session.WeekStart, v => { AppSettings.Current.WeekStart = v; AppSettings.Current.Save(); Save(x => x.WeekStart = v); }),
                Choice("음력 표시", "달력 날짜 아래 작은 음력 날짜", [(1, "매일"), (5, "5일마다"), (10, "10일마다"), (0, "안 함")], Session.LunarEvery, v => Save(x => x.LunarEvery = v)),
                Choice("일정 막대 모양", null, [("line", "왼쪽 선"), ("fill", "색 채움"), ("soft", "연한 배경")], Session.BarStyle, v => Save(x => x.BarStyle = v)),
                K.ListRow("Clock", "막대에 시간 표시", "예: 9:00~10:00 회의", right: K.Switch(Session.BarTime, v => Save(x => x.BarTime = v)))),
            Section("할 일",
                Choice("할 일 표시", "달력 칸 오른쪽 위, 끝낸 만큼 차오릅니다", [("flower", "🌸 꽃"), ("star", "⭐ 별")], Session.TodoIcon, v => Save(x => x.TodoIcon = v))),
            Section("색 프리셋", ColorPresets()));
    }

    static FrameworkElement ColorPresets()
    {
        var list = Session.ColorPresets.ToList();
        var wrap = new WrapPanel();
        foreach (var c in list)
        {
            var sw = K.Press(null, async () =>
            {
                if (await Dialogs.Confirm("색 지우기", c, "지우기", true)) { list.Remove(c); await Session.SaveSettingsAsync(x => x.ColorPresets = list); Render(); }
            }, Palette.C(c), radius: 14);
            sw.Width = sw.Height = 28;
            sw.Margin = new Thickness(0, 0, 8, 8);
            sw.ToolTip = c + " (눌러서 지우기)";
            wrap.Children.Add(sw);
        }
        if (list.Count < 16)
            wrap.Children.Add(K.Button("색 추가", async () =>
            {
                var hex = await Dialogs.Prompt("색 추가", "#RRGGBB 형식 (예: #F4A6B8)", "#", "#RRGGBB", "추가", 7);
                if (hex == null || !Regex.IsMatch(hex.Trim(), "^#[0-9a-fA-F]{6}$")) return;
                list.Add(hex.Trim().ToUpperInvariant());
                await Session.SaveSettingsAsync(x => x.ColorPresets = list);
                Render();
            }, "muted", "Plus", 30, 12.5));
        return new Border { Padding = new Thickness(16, 14, 16, 8), Child = K.Col(8, K.Muted("일정 색 고르기에 더해 쓸 색 (최대 16개)", 12.5), wrap) };
    }

    // ------------------------------------------------------------ 화면

    static FrameworkElement Display()
    {
        var a = AppSettings.Current;
        void SaveLocal() { a.Save(); Session.NotifySettingsChanged(); }
        var scale = Session.S.FontScalePc ?? 1;
        return K.Col(0,
            Section("테마",
                Choice("화면 모드", "시간: 저녁 7시~아침 7시는 다크", [("system", "시스템"), ("time", "시간"), ("light", "라이트"), ("dark", "다크")], a.Theme, ThemeManager.SetMode)),
            Section("글자 · 패널",
                Choice("글자 크기", "이 PC 화면 전체 크기", [(0.9, "작게"), (1.0, "보통"), (1.15, "크게"), (1.3, "아주 크게")], Math.Round(scale, 2), v => _ = Session.SaveSettingsAsync(x => x.FontScalePc = v)),
                Choice("대화 글자 크기", null, [(13.0, "13"), (15.0, "15"), (17.0, "17"), (19.0, "19")], a.ChatFont, v => { a.ChatFont = v; SaveLocal(); }),
                Choice("패널 위치", "Summary · 대화 · 알림 패널", [("left", "왼쪽"), ("right", "오른쪽")], a.PanelSide, v => { a.PanelSide = v; SaveLocal(); }),
                K.ListRow("PanelsLeftRight", "패널 기본 너비", "패널 가장자리를 끌어서도 바꿀 수 있습니다", right: K.Button("기본 너비", () => { a.PanelWidth = 420; a.PanelCollapsed = false; SaveLocal(); }, "outline", height: 32, fontSize: 13)),
                K.ListRow("PanelTop", "인사 칸 머리 색", "인사 칸을 따뜻한 종이색으로", right: K.Switch(a.GreetingHeader, v => { a.GreetingHeader = v; SaveLocal(); }))),
            CalendarBgSection());
    }

    /// <summary>
    /// 달력 배경 (계정에 저장 → 웹 · 휴대폰 앱 · Windows 앱, 웹 app/prefs/display.js 와 같음)
    ///   모든 기기 같게: calendarBg 를 바꾼다 / 이 PC 만: calendarBgBy.pc 를 바꾼다 (false = 이 PC 만 배경 없음)
    /// </summary>
    static FrameworkElement CalendarBgSection()
    {
        var bg = Session.Background;
        var own = Session.BgIsOwn;
        var by = Session.S.CalendarBgBy is { } d ? new Dictionary<string, object?>(d.Select(kv => new KeyValuePair<string, object?>(kv.Key, kv.Value))) : [];
        async Task Run(Func<Task> f)
        {
            try { await f(); }
            catch (ApiException e) { await Dialogs.Alert("배경을 바꾸지 못했습니다", e.Message); }
            catch (IOException e) { await Dialogs.Alert("사진을 읽지 못했습니다", e.Message); }
            Render();
        }
        // 지금 범위에 배경 넣기 (null = 없음)
        Task Put(CalendarBg? next)
        {
            object? v = next == null ? null : new { url = next.Url, dim = next.Dim };
            if (!own) return Session.SaveSettingsPatchAsync(new() { ["calendarBg"] = v });
            by[Session.BgDevice] = v ?? false;
            return Session.SaveSettingsPatchAsync(new() { ["calendarBgBy"] = by });
        }
        Task Scope(bool device)
        {
            if (device) by[Session.BgDevice] = bg == null ? false : new { url = bg.Url, dim = bg.Dim }; // 지금 보이는 배경에서 시작
            else by.Remove(Session.BgDevice);
            return Session.SaveSettingsPatchAsync(new() { ["calendarBgBy"] = by });
        }
        async Task Pick()
        {
            var files = Uploads.PickImages(false);
            if (files == null || files.Length == 0) return;
            var url = await Uploads.Upload(files[0], "background");
            await Put(new CalendarBg { Url = url, Dim = bg?.Dim ?? 0.35 });
        }

        // 미리보기: 달력 칸처럼 사진 + 덮개 + 글자
        var preview = new Grid { Height = 150 };
        if (bg != null)
        {
            preview.Children.Add(Img.Cover(bg.Url, double.NaN, 150, 14));
            preview.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = Palette.B(P.Tile), Opacity = bg.Dim });
            preview.Children.Add(K.T("12월 24일", 20, P.Fg, FontWeights.ExtraBold).Center());
        }
        else preview.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = Palette.B(P.Muted), Child = K.Muted("배경 없음", 14).Center() });

        var buttons = K.Row(8,
            K.Button(bg == null ? "사진 고르기" : "다른 사진", () => _ = Run(Pick), "default", "ImagePlus", 36, 13.5),
            bg == null ? null : K.Button("배경 없애기", () => _ = Run(() => Put(null)), "outline", null, 36, 13.5));
        return Section("달력 배경",
            Choice("적용 범위", own ? "이 PC(Windows 앱)에만 따로 보이는 배경" : "웹 · 휴대폰 앱 · Windows 앱에 같은 배경. 사진은 화면 비율에 맞춰 꽉 차게 잘려 보입니다",
                [(false, "모든 기기 같게"), (true, "이 PC 만")], own, v => _ = Run(() => Scope(v))),
            K.Col(10, preview, buttons).M(16, 12, 16, 14),
            bg == null ? null : Choice("글자가 잘 보이게 덮기", null, [(0.0, "안 가림"), (0.2, "약하게"), (0.35, "보통"), (0.55, "진하게")], Math.Round(bg.Dim, 2),
                v => _ = Run(() => Put(new CalendarBg { Url = bg.Url, Dim = v }))));
    }

    // ------------------------------------------------------------ 알림 · 시작

    static FrameworkElement Notifications()
    {
        var a = AppSettings.Current;
        void Set(Action x) { x(); a.Save(); }
        return K.Col(0,
            Section("Windows 알림",
                K.ListRow("Bell", "새 알림 팝업", "일정·댓글·초대·대화 알림을 화면 오른쪽 아래에", right: K.Switch(a.NotifyToast, v => Set(() => a.NotifyToast = v))),
                K.ListRow("MessageSquare", "알림에 내용 표시", null, right: K.Switch(Session.S.PushPreview ?? true, v => _ = Session.SaveSettingsAsync(x => x.PushPreview = v)))),
            Section("시작 · 종료",
                K.ListRow("Zap", "Windows 시작할 때 실행", "트레이에서 조용히 시작해 위젯을 띄웁니다", right: K.Switch(AutoStart.IsEnabled, v => AutoStart.Set(v))),
                K.ListRow("X", "닫으면 트레이로", "창을 닫아도 알림·위젯은 계속", right: K.Switch(a.CloseToTray, v => Set(() => a.CloseToTray = v))),
                K.ListRow("Download", "자동 업데이트", "새 버전이 나오면 내려받아 다음 실행 때 적용", right: K.Switch(a.AutoUpdate, v => Set(() => a.AutoUpdate = v)))));
    }

    static FrameworkElement WidgetsPage()
    {
        var rows = new List<UIElement?>();
        foreach (var k in WidgetKinds.All)
            rows.Add(K.ListRow("LayoutGrid", k.Title, k.Description, right: K.Button("추가", () => { WidgetManager.Add(k.Name); Dialogs.Snack($"'{k.Title}' 위젯을 바탕화면에 띄웠습니다."); }, "pastel", "Plus", 32, 13)));
        return K.Col(0,
            K.Muted("위젯은 바탕화면에 붙어 있습니다. 끌어서 옮기고, 오른쪽 클릭으로 크기·투명도·닫기.", 13.5, true).M(4, 0, 0, 14),
            Section("위젯 추가", rows.ToArray()),
            Section(null, K.ListRow("Eye", "위젯 모두 보이기 / 숨기기", null, onClick: WidgetManager.ToggleAll)));
    }

    // ------------------------------------------------------------ 그룹 관리

    static FrameworkElement Groups()
    {
        var rows = Session.Groups.Select(g => (UIElement?)K.ListRow(null, g.Name, g.IsPersonal ? "나만 보는 개인 캘린더" : $"멤버 {g.MemberCount}명 · {(g.IsOwner ? "내가 만든 그룹" : "참여 중")}",
            onClick: () => GroupModals.Manage(g, Render), right: K.Row(8, K.Dot(Palette.C(g.Color), 14), K.I("ChevronRight", 16)))).ToArray();
        return K.Col(0,
            K.Button("새 그룹 만들기", () => GroupModals.Create(Render), "default", "Plus").M(0, 0, 0, 16),
            Section("내 그룹", rows));
    }

    // ------------------------------------------------------------ 시간대

    static FrameworkElement Shifts()
    {
        var rows = Session.Shifts.Select(s => (UIElement?)K.ListRow(null, $"{s.Icon} {s.Name}".Trim(), s.StartTime != null ? $"{s.StartTime}~{s.EndTime}" : "종일",
            onClick: () => EditShift(s))).ToList();
        if (rows.Count == 0) rows.Add(K.ListRow(null, "아직 시간대가 없습니다", "예: ☀️ DAY 07:00~16:00"));
        return K.Col(0,
            K.Muted("자주 쓰는 근무 시간을 별명으로 만들어 두면 일정 등록·Quick 에서 바로 고를 수 있습니다.", 13.5, true).M(4, 0, 0, 14),
            K.Button("시간대 추가", () => EditShift(null), "default", "Plus").M(0, 0, 0, 16),
            Section(null, rows.ToArray()));
    }

    static void EditShift(Shift? s)
    {
        Modal? m = null;
        var icon = K.Input("아이콘 (이모지, 선택)", s?.Icon ?? "", maxLength: 4);
        var name = K.Input("이름 (예: DAY)", s?.Name ?? "", maxLength: 20);
        var allDay = s != null && s.StartTime == null;
        var st = K.Input("시작 (HH:mm)", s?.StartTime ?? "09:00", maxLength: 5);
        var et = K.Input("종료 (HH:mm)", s?.EndTime ?? "18:00", maxLength: 5);
        var err = K.T("", 13, P.Destructive, wrap: true);
        var times = K.Row(8, st, et);
        st.Width = et.Width = 120;
        async Task Save()
        {
            var start = allDay ? null : DateUtil.NormalizeTime(st.Text);
            var end = allDay ? null : DateUtil.NormalizeTime(et.Text);
            if (name.Text.Trim() == "") { err.Text = "이름을 입력해 주세요."; return; }
            if (!allDay && (start == null || end == null)) { err.Text = "시간을 HH:mm 형식으로 입력해 주세요."; return; }
            var body = new { name = name.Text.Trim(), icon = icon.Text.Trim() == "" ? null : icon.Text.Trim(), startTime = start, endTime = end };
            try
            {
                if (s == null) await ApiClient.Instance.PostJ("/shifts", body);
                else await ApiClient.Instance.PutJ($"/shifts/{s.Id}", body);
                await Session.RefreshMetaAsync();
                m!.Close();
                Render();
            }
            catch (ApiException e) { err.Text = e.Message; }
        }
        async Task Delete()
        {
            if (!await Dialogs.Confirm("시간대 삭제", $"'{s!.Name}' 시간대를 삭제할까요?", "삭제", true)) return;
            await Dialogs.Run(async () => { await ApiClient.Instance.DeleteJ($"/shifts/{s.Id}"); await Session.RefreshMetaAsync(); m!.Close(); Render(); });
        }
        var allDaySwitch = K.Switch(allDay, v => { allDay = v; times.Visibility = v ? Visibility.Collapsed : Visibility.Visible; });
        times.Visibility = allDay ? Visibility.Collapsed : Visibility.Visible;
        var footer = K.Line(s != null ? K.Button("삭제", () => _ = Delete(), "dangerSoft", "Trash2") : null, new Border(), K.Button("저장", () => _ = Save()));
        m = Modal.Show(Modal.Frame(s == null ? "시간대 추가" : "시간대 수정", K.Col(12, K.Line(null, name, icon.M(8, 0, 0, 0)), K.Line(null, K.T("종일", 15), allDaySwitch), times, err), () => m!.Close(), footer), 440);
        icon.Width = 140;
    }

    // ------------------------------------------------------------ 사용설명서 · 패치노트 · 정보

    static FrameworkElement GuidePage()
    {
        var col = new StackPanel();
        foreach (var g in Guide.Items.Where(x => x.Device == "pc" || x.Device == null))
        {
            var steps = new StackPanel();
            for (int i = 0; i < g.Steps.Count; i++)
                steps.Children.Add(K.Line(K.Box(K.T((i + 1).ToString(), 12, Colors.White, FontWeights.Bold).Center(), P.Destructive, 10).M(0, 0, 10, 0), K.T(g.Steps[i], 14, P.Fg, wrap: true)).M(0, 0, 0, 8));
            foreach (var b in steps.Children.OfType<DockPanel>()) if (b.Children[0] is Border nb) { nb.Width = nb.Height = 20; nb.VerticalAlignment = VerticalAlignment.Top; }
            col.Children.Add(K.Tile(K.Col(10, K.T(g.Title, 16, P.Fg, FontWeights.Bold), steps), 18, new Thickness(18, 16, 18, 10)).M(0, 0, 0, 12));
        }
        return col;
    }

    static FrameworkElement PatchNotes()
    {
        Guide.MarkPatchSeen();
        var col = new StackPanel();
        col.Children.Add(K.Muted($"Windows 앱 v{AppInfo.Version}", 13).M(4, 0, 0, 12));
        foreach (var n in Guide.Notes)
        {
            var body = K.Col(6, K.Row(8, K.Box(K.T("v" + n.Version, 12, P.Blue.Fg, FontWeights.Bold), P.Blue.Bg, 8, new Thickness(8, 2, 8, 2)), K.Muted(n.Date, 12.5)),
                K.T(n.Title, 16, P.Fg, FontWeights.Bold, wrap: true));
            void List(string label, List<string> items, Color color)
            {
                if (items.Count == 0) return;
                body.Children.Add(K.T(label, 13, color, FontWeights.SemiBold).M(0, 8, 0, 2));
                foreach (var it in items) body.Children.Add(K.Line(K.T("•", 14, color).M(0, 0, 8, 0), K.T(it, 13.5, P.Fg, wrap: true)));
            }
            List("추가", n.Added, P.Green.Bar);
            List("변경", n.Changed, P.Primary);
            List("삭제", n.Removed, P.Destructive);
            col.Children.Add(K.Tile(body, 18, new Thickness(18, 16, 18, 16)).M(0, 0, 0, 12));
        }
        return col;
    }

    static FrameworkElement About()
    {
        var u = Session.User;
        return K.Col(0,
            K.Col(8, new Border { Width = 72, Height = 72, CornerRadius = new CornerRadius(18), Background = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/app.png"))) }.Center(),
                K.T("우리 공유 달력", 18, P.Fg, FontWeights.Bold).Center(), K.Muted($"Windows 앱 v{AppInfo.Version}", 13).Center()).M(0, 0, 0, 20),
            Section(null,
                K.ListRow("RefreshCw", "업데이트 확인", null, onClick: () => _ = App.Current.CheckUpdateAsync(true)),
                K.ListRow("Globe", "웹에서 열기", ApiClient.WebUrl, onClick: () => Shell.Open(ApiClient.WebUrl)),
                K.ListRow("MonitorCog", "접속 기기", "이 PC (Windows 앱) · 자동 로그아웃 없음", chevron: false),
                K.ListRow("Mail", "로그인 계정", u?.Email, chevron: false)));
    }

    // ------------------------------------------------------------ 회원 관리 (관리자)

    static FrameworkElement Admin()
    {
        var host = new StackPanel();
        var status = "pending";
        var tabs = new ContentControl();
        void Tabs(JsonElement? counts)
        {
            string L(string k, string n) => counts is { } c && c.TryGetProperty(k, out var v) ? $"{n} {v.GetInt32()}" : n;
            tabs.Content = K.Segmented([("pending", L("pending", "대기")), ("approved", L("approved", "승인")), ("rejected", L("rejected", "거절")), ("all", L("all", "전체"))], status, v => { status = v; _ = Load(); }, 34, 13.5, true);
        }
        var list = new StackPanel();
        Tabs(null);
        host.Children.Add(tabs.M(0, 0, 0, 14));
        host.Children.Add(list);
        _ = Load();
        return host;

        async Task Load()
        {
            try
            {
                var r = await ApiClient.Instance.GetJ($"/admin/users?status={status}");
                Tabs(r.GetProperty("counts"));
                list.Children.Clear();
                var rows = new List<UIElement?>();
                foreach (var u in r.GetProperty("users").EnumerateArray())
                {
                    var id = u.GetProperty("id").GetInt64();
                    var st = u.GetProperty("status").GetString();
                    var mfa = u.TryGetProperty("mfaEnabled", out var mf) && (mf.ValueKind == JsonValueKind.True || (mf.ValueKind == JsonValueKind.Number && mf.GetInt32() == 1));
                    var name = u.GetProperty("name").GetString();
                    var acts = K.Row(6,
                        st != "approved" ? K.Button("승인", () => _ = Act(() => ApiClient.Instance.PostJ($"/admin/users/{id}/approve")), "pastel", null, 30, 12.5) : null,
                        st == "pending" ? K.Button("거절", () => _ = Act(() => ApiClient.Instance.PostJ($"/admin/users/{id}/reject")), "outline", null, 30, 12.5) : null,
                        mfa ? K.Button("2단계 초기화", () => _ = Act(() => ApiClient.Instance.PostJ($"/admin/users/{id}/mfa/reset"), $"{name}님의 2단계 인증을 초기화할까요?"), "muted", null, 30, 12.5) : null,
                        K.IconButton("Trash2", () => _ = Act(() => ApiClient.Instance.DeleteJ($"/admin/users/{id}"), $"{name}님을 삭제할까요? 되돌릴 수 없습니다."), "삭제", 30, 15, P.Destructive));
                    rows.Add(new Border
                    {
                        Padding = new Thickness(16, 10, 12, 10),
                        Child = K.Line(null, K.Col(2, K.Row(6, K.Semi(name, 14.5), K.Muted(st switch { "pending" => "대기", "approved" => "승인", _ => "거절" }, 12)), K.Muted(u.GetProperty("email").GetString(), 12.5)), acts),
                    });
                }
                if (rows.Count == 0) rows.Add(K.ListRow(null, "회원이 없습니다"));
                list.Children.Add(K.Group(rows.ToArray()));
            }
            catch (ApiException e) { list.Children.Clear(); list.Children.Add(K.Muted(e.Message, 13)); }
        }

        async Task Act(Func<Task> a, string? confirm = null)
        {
            if (confirm != null && !await Dialogs.Confirm("확인", confirm, "확인", true)) return;
            await Dialogs.Run(async () => { await a(); await Load(); });
        }
    }

    // ------------------------------------------------------------ ICS 가져오기

    static FrameworkElement Ics()
    {
        var groupId = Session.Groups.FirstOrDefault(g => g.IsPersonal)?.Id ?? Session.Groups.FirstOrDefault()?.Id ?? 0;
        var combo = new ComboBox { Width = 220, DisplayMemberPath = "Name", ItemsSource = Session.Groups, SelectedItem = Session.Groups.FirstOrDefault(g => g.Id == groupId) };
        var status = K.Muted("", 13.5, true);
        async Task Run()
        {
            var dlg = new OpenFileDialog { Filter = "캘린더 파일|*.ics" };
            if (dlg.ShowDialog() != true || combo.SelectedItem is not Core.Group g) return;
            var items = Ical.Parse(await File.ReadAllTextAsync(dlg.FileName));
            if (items.Count == 0) { status.Text = "가져올 일정이 없습니다."; return; }
            if (!await Dialogs.Confirm("일정 가져오기", $"{items.Count}개 일정을 '{g.Name}'에 넣을까요?", "가져오기")) return;
            int ok = 0, fail = 0;
            foreach (var it in items)
            {
                status.Text = $"가져오는 중… {ok + fail}/{items.Count}";
                try { await ApiClient.Instance.CreateEvent(new { groupIds = new[] { g.Id }, it.title, it.memo, location = it.location, it.startDate, it.endDate, it.allDay, it.startTime, it.endTime }); ok++; }
                catch (ApiException) { fail++; }
            }
            status.Text = $"{ok}개를 가져왔습니다." + (fail > 0 ? $" ({fail}개 실패)" : "");
            Nav.Changed();
        }
        return K.Col(14,
            K.Muted("Google 캘린더·Outlook 등에서 내보낸 .ics 파일의 일정을 캘린더에 넣습니다. (반복 규칙은 첫 일정만)", 13.5, true),
            K.Line(K.T("넣을 캘린더", 15).M(0, 0, 12, 0), new Border(), combo),
            K.Button(".ics 파일 고르기", () => _ = Run(), "default", "FileUp"),
            status);
    }
}

/// <summary>.ics 파일 읽기 (VEVENT: SUMMARY · DTSTART · DTEND · LOCATION · DESCRIPTION)</summary>
public static class Ical
{
    public record Item(string title, string? memo, string? location, string startDate, string endDate, bool allDay, string? startTime, string? endTime);

    public static List<Item> Parse(string text)
    {
        var lines = Regex.Replace(text, @"\r?\n[ \t]", "").Split('\n').Select(l => l.TrimEnd('\r'));
        var list = new List<Item>();
        Dictionary<string, (string param, string value)>? cur = null;
        foreach (var line in lines)
        {
            if (line == "BEGIN:VEVENT") { cur = []; continue; }
            if (line == "END:VEVENT" && cur != null)
            {
                var it = Make(cur);
                if (it != null) list.Add(it);
                cur = null;
                continue;
            }
            if (cur == null) continue;
            var i = line.IndexOf(':');
            if (i < 0) continue;
            var key = line[..i];
            var semi = key.IndexOf(';');
            var name = semi < 0 ? key : key[..semi];
            if (!cur.ContainsKey(name)) cur[name] = (semi < 0 ? "" : key[(semi + 1)..], Unescape(line[(i + 1)..]));
        }
        return list;
    }

    static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");

    static (DateTime dt, bool date)? When(string v)
    {
        var utc = v.EndsWith('Z');
        v = v.TrimEnd('Z');
        if (v.Length == 8 && DateTime.TryParseExact(v, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d)) return (d, true);
        if (DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss", null, System.Globalization.DateTimeStyles.None, out var t))
            return (utc ? DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime() : t, false);
        return null;
    }

    static Item? Make(Dictionary<string, (string param, string value)> e)
    {
        if (!e.TryGetValue("DTSTART", out var ds) || When(ds.value) is not { } s) return null;
        var en = e.TryGetValue("DTEND", out var de) ? When(de.value) : null;
        var title = e.TryGetValue("SUMMARY", out var su) ? su.value.Trim() : "(제목 없음)";
        if (title.Length > 100) title = title[..100];
        string? memo = e.TryGetValue("DESCRIPTION", out var desc) ? desc.value : null;
        string? loc = e.TryGetValue("LOCATION", out var lo) ? lo.value : null;
        if (s.date)
        {
            var end = en is { } x ? x.dt.AddDays(-1) : s.dt;
            if (end < s.dt) end = s.dt;
            return new Item(title, memo, loc, DateUtil.Ymd(s.dt), DateUtil.Ymd(end), true, null, null);
        }
        var e2 = en?.dt ?? s.dt.AddHours(1);
        return new Item(title, memo, loc, DateUtil.Ymd(s.dt), DateUtil.Ymd(e2 < s.dt ? s.dt : e2), false, s.dt.ToString("HH:mm"), e2.ToString("HH:mm"));
    }
}
