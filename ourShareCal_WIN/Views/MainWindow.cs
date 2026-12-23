using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>
/// PC 메인 화면 (웹 app/(tabs)/main.js):
///   왼쪽 = 위쪽 벤토 3칸(인사 · 날씨 · 오늘) + 달력 칸, 오른쪽(또는 왼쪽) = 패널(Summary · 대화 · 알림, 접으면 56px 레일)
/// </summary>
public partial class MainWindow : Window
{
    public static MainWindow? Instance { get; private set; }

    readonly Grid root = new();
    readonly Grid layout = new();
    readonly Grid overlay = new() { Visibility = Visibility.Collapsed };
    readonly CalendarGrid grid = new();
    readonly Border bento = new();
    readonly Border calendarTile = new();
    readonly Border panelHost = new();
    SidePanel? panel;
    List<CalEvent> events = [];
    List<TodoItem> todos = [];
    bool forceClose;
    static bool trayHintShown;
    int loadSeq;
    readonly string greeting = Guide.RandomGreeting();
    WeatherInfo? weather;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        Instance = this;
        Title = "우리 공유 달력";
        Width = 1440;
        Height = 900;
        MinWidth = 1000;
        MinHeight = 640;
        FontFamily = K.Font;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = Application.Current.MainWindow?.Icon ?? new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/app.ico"));
        UseLayoutRounding = true;
        // 글자: 픽셀에 맞추지 않고(Ideal) 부드럽게. Display 는 Pretendard 가 계단처럼 깨져 보인다
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        root.Children.Add(layout);
        root.Children.Add(overlay);
        Content = root;
        Modal.Host = overlay;

        grid.DaySelected += d => panel?.ShowDay(d);
        grid.DayOpened += d => Nav.OpenDay(d);
        grid.DayNew += d => Nav.NewEvent(d);
        grid.EventClicked += (e, d) => Nav.OpenEvent(e, d);
        grid.DayRightClick += (d, el) => QuickMenu.Show(d, el, events);
        grid.RangeChanged += () => { RenderCalendarHeader(); _ = LoadRange(); };

        RestorePlacement();
        Build();

        Session.DataChanged += OnDataChanged;
        Session.SettingsChanged += OnSettingsChanged;
        Session.AuthChanged += OnSettingsChanged;
        ThemeManager.Changed += OnThemeChanged;
        clock.Tick += (_, _) => TickClock();
        clock.Start();
        Closed += (_, _) =>
        {
            Session.DataChanged -= OnDataChanged;
            Session.SettingsChanged -= OnSettingsChanged;
            Session.AuthChanged -= OnSettingsChanged;
            ThemeManager.Changed -= OnThemeChanged;
            clock.Stop();
            if (Instance == this) Instance = null;
            if (Modal.Host == overlay) Modal.Host = null;
        };
        PreviewKeyDown += OnKey;
        Activated += (_, _) => ChatStore.SetVisible(true);
        Deactivated += (_, _) => ChatStore.SetVisible(false);
        Loaded += async (_, _) =>
        {
            await LoadRange();
            TodayToast();
            if (Updater.IsInstalled) _ = AskAutoStart();
            weather = await Weather.GetAsync();
            RenderBento();
            DebugOpen(Environment.GetEnvironmentVariable("OURSHARECAL_DEBUG_OPEN"));
        };
    }

    void OnDataChanged() => _ = LoadRange();

    /// <summary>설치 후 처음 한 번: Windows 시작할 때 자동으로 실행할지 묻는다 (설정 > 알림 · 시작에서 다시 바꿀 수 있음)</summary>
    async Task AskAutoStart(bool force = false)
    {
        var s = AppSettings.Current;
        if (!force && (s.AutoStartAsked || AutoStart.IsEnabled)) return;
        s.AutoStartAsked = true;
        s.Save();
        var yes = await Dialogs.Confirm("PC 를 켤 때 자동으로 실행할까요?",
            "켜 두면 Windows 를 시작할 때 트레이에서 조용히 시작해 바탕화면 위젯과 일정 알림을 바로 보여 줍니다.\n나중에 설정 > 알림 · 시작에서 바꿀 수 있습니다.",
            "자동 실행", cancel: "안 함");
        if (yes) AutoStart.Set(true);
        if (force) return;
        Dialogs.Snack(yes ? "Windows 시작할 때 자동으로 실행합니다" : "자동 실행하지 않습니다. 설정 > 알림 · 시작에서 켤 수 있어요");
    }

    /// <summary>처음 열 때 오늘 남은 일정 알림 (웹 TodayToast.web.js): 오른쪽 위, '보기' / '오늘 하루 보지 않기'</summary>
    void TodayToast()
    {
        var today = DateUtil.Today;
        if (AppSettings.Current.TodayToastHiddenOn == today) return;
        var now = DateTime.Now.ToString("HH:mm");
        var left = Session.Visible(events)
            .Where(e => string.CompareOrdinal(e.StartDate, today) <= 0 && string.CompareOrdinal(e.EndDate, today) >= 0)
            .Where(e => e.AllDay || e.EndDate != today || string.CompareOrdinal(e.EndTime ?? e.StartTime ?? "23:59", now) >= 0)
            .OrderByDescending(e => e.AllDay).ThenBy(e => e.StartTime ?? "", StringComparer.Ordinal).ToList();
        if (left.Count == 0) return;
        var p = ThemeManager.Current;
        var lines = K.Col(4);
        foreach (var e in left.Take(4))
            lines.Children.Add(K.Line(K.T(e.AllDay ? "종일" : string.CompareOrdinal(e.StartDate, today) < 0 ? "전날부터" : e.StartTime ?? "", 12.5, p.MutedFg, FontWeights.SemiBold).M(0, 0, 10, 0),
                K.Row(6, K.Dot(Palette.C(e.DisplayColor), 7), K.T(e.Label, 13.5, p.Fg, maxLines: 1))));
        if (left.Count > 4) lines.Children.Add(K.Muted($"외 {left.Count - 4}건", 12));
        Border? toast = null;
        void Close() { if (toast != null) root.Children.Remove(toast); }
        var body = K.Col(10,
            K.Line(K.I("CalendarDays", 18, p.Primary).M(0, 0, 8, 0), K.T($"오늘 남은 일정 {left.Count}건", 15, p.Fg, FontWeights.Bold), K.IconButton("X", Close, "닫기", 28, 14)),
            lines,
            K.Row(8, K.Button("보기", () => { Close(); Nav.OpenDay(today); }, "pastel", null, 32, 13),
                K.Button("오늘 하루 보지 않기", () => { Close(); AppSettings.Current.TodayToastHiddenOn = today; AppSettings.Current.Save(); }, "ghost", null, 32, 13)));
        toast = new Border
        {
            Child = body,
            Width = 340,
            Padding = new Thickness(16, 14, 12, 14),
            Background = Palette.B(p.Tile),
            BorderBrush = Palette.B(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Effect = K.Shadow(0.18, 24, 6),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 24, 24, 0),
        };
        root.Children.Add(toast.Enter(24, 300));
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        t.Tick += (_, _) => { t.Stop(); if (!toast.IsMouseOver) Close(); };
        t.Start();
    }

    /// <summary>개발용: 화면 바로 열기 (OURSHARECAL_DEBUG_OPEN=chat|noti|settings:page|new|search|day|quick)</summary>
    void DebugOpen(string? what)
    {
        if (string.IsNullOrEmpty(what)) return;
        var parts = what.Split(':');
        switch (parts[0])
        {
            case "chat": AppSettings.Current.PanelTab = "chat"; panel?.Rebuild(); break;
            case "room":
                AppSettings.Current.PanelTab = "chat";
                panel?.Rebuild();
                _ = Task.Run(async () => { await Task.Delay(2500); }).ContinueWith(_ => { if (ChatStore.Rooms.FirstOrDefault() is { } r) panel?.OpenRoom(r.Id); }, TaskScheduler.FromCurrentSynchronizationContext());
                break;
            case "noti": AppSettings.Current.PanelTab = "noti"; panel?.Rebuild(); break;
            case "settings": Nav.Settings(parts.Length > 1 ? parts[1] : null); break;
            case "new": Nav.NewEvent(grid.Selected); break;
            case "search": SearchDialog.Show(); break;
            case "day": Nav.OpenDay(grid.Selected); break;
            case "event": if (events.FirstOrDefault() is { } e) Nav.OpenEvent(e, e.StartDate); break;
            case "collapse": AppSettings.Current.PanelCollapsed = !AppSettings.Current.PanelCollapsed; Session.NotifySettingsChanged(); break;
            case "login": Hide(); new LoginWindow().Show(); break;
            case "selftest": _ = SelfTest(); break;
            case "autostart": _ = AskAutoStart(true); break;
            // 달력 배경 그리기 확인 (계정에 저장하지 않고 이 실행에서만)
            case "bgpreview":
                Session.S.CalendarBg = new CalendarBg { Url = "https://oursharecal.xyz/patch-notes/1.26.12.12-pc-weather.png", Dim = 0.35 };
                Session.NotifySettingsChanged();
                if (parts.Length > 1) Nav.Settings(parts[1]);
                break;
            case "month": MonthPicker.Show(grid.FocusMonth, (y, m) => grid.ShowMonth(y, m)); break;
        }
    }
    void OnSettingsChanged() { Build(); _ = LoadRange(); }
    void OnThemeChanged() => Build();

    // ------------------------------------------------------------ 화면 짜기

    void Build()
    {
        var p = ThemeManager.Current;
        Background = Palette.B(p.Surface);
        var scale = Math.Clamp(Session.S.FontScalePc ?? 1, 0.85, 1.4);
        root.LayoutTransform = Math.Abs(scale - 1) < 0.01 ? Transform.Identity : new ScaleTransform(scale, scale);
        layout.Children.Clear();
        layout.ColumnDefinitions.Clear();
        var s = AppSettings.Current;
        var left = s.PanelSide == "left";
        var panelW = s.PanelCollapsed ? 56 : Math.Clamp(s.PanelWidth, 320, 720);

        var main = new DockPanel { Margin = new Thickness(left ? 8 : 16, 16, left ? 16 : 8, 16) };
        bento.Height = 176;
        bento.Margin = new Thickness(0, 0, 0, 12);
        DockPanel.SetDock(bento, Dock.Top);
        K.Free(bento);
        K.Free(calendarTile);
        main.Children.Add(bento);
        main.Children.Add(calendarTile);
        RenderBento();
        RenderCalendarTile();

        panel ??= new SidePanel();
        panel.Rebuild();
        if (panelHost.Child != panel) { K.Free(panel); panelHost.Child = panel; }
        panelHost.Margin = new Thickness(left ? 16 : 0, 16, left ? 0 : 16, 16);

        var splitter = new Thumb { Width = 8, Cursor = Cursors.SizeWE, Opacity = 0, Visibility = s.PanelCollapsed ? Visibility.Collapsed : Visibility.Visible };
        splitter.DragDelta += (_, e) =>
        {
            var w = Math.Clamp(AppSettings.Current.PanelWidth + (left ? e.HorizontalChange : -e.HorizontalChange), 320, Math.Min(720, ActualWidth - 640));
            AppSettings.Current.PanelWidth = w;
            layout.ColumnDefinitions[left ? 0 : 2].Width = new GridLength(w);
        };
        splitter.DragCompleted += (_, _) => AppSettings.Current.Save();

        var cols = left ? new[] { new GridLength(panelW), new GridLength(8), new GridLength(1, GridUnitType.Star) } : new[] { new GridLength(1, GridUnitType.Star), new GridLength(8), new GridLength(panelW) };
        foreach (var c in cols) layout.ColumnDefinitions.Add(new ColumnDefinition { Width = c });
        Grid.SetColumn(main, left ? 2 : 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(panelHost, left ? 0 : 2);
        layout.Children.Add(main);
        layout.Children.Add(splitter);
        layout.Children.Add(panelHost);
    }

    // ------------------------------------------------------------ 벤토 (인사 · 날씨 · 오늘)

    TextBlock? clockText, colonText;

    void RenderBento()
    {
        var p = ThemeManager.Current;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var cards = new UIElement[] { GreetingCard(p), WeatherCard(p), TodayCard(p) };
        for (int i = 0; i < 3; i++) { Grid.SetColumn(cards[i], i * 2); g.Children.Add(cards[i]); }
        bento.Child = g;
    }

    FrameworkElement GreetingCard(Palette p)
    {
        var header = AppSettings.Current.GreetingHeader;
        var name = Session.User?.Name;
        // 한 덩어리 글자로 (인사말 끝의 ✨ 같은 이모지도 컬러로 나오게)
        var big = K.T(name != null ? greeting.Replace("{name}", name) : "오늘도 좋은 하루 되세요", 24, p.Fg, FontWeights.ExtraBold);
        big.TextWrapping = TextWrapping.Wrap;
        big.MaxHeight = 64;
        var logo = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(10), Background = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/app.png"))) };
        var themeBtn = K.Press(K.T(p.IsDark ? "🌙" : "☀️", 17).Center(), ThemeManager.Toggle, radius: 12);
        themeBtn.Width = themeBtn.Height = 36;
        themeBtn.ToolTip = p.IsDark ? "라이트 모드로 바꾸기" : "다크 모드로 바꾸기";
        var settingsBtn = new Grid();
        settingsBtn.Children.Add(K.IconButton("Settings", () => Nav.Settings(), "설정", 36, 18));
        var badge = Guide.PatchBadge;
        if (badge > 0)
        {
            var b = K.Badge(badge);
            b.HorizontalAlignment = HorizontalAlignment.Right;
            b.VerticalAlignment = VerticalAlignment.Top;
            b.Margin = new Thickness(0, -4, -4, 0);
            b.IsHitTestVisible = false;
            settingsBtn.Children.Add(b);
        }
        var dock = new DockPanel();
        var top = K.Line(logo, new Border(), themeBtn, settingsBtn);
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        var textCol = K.Col(4, big, K.Muted(DateTime.Today.ToString("yyyy년 M월 d일 dddd", DateUtil.Ko), 14));
        textCol.VerticalAlignment = VerticalAlignment.Bottom;
        dock.Children.Add(textCol);
        var card = K.Box(dock, header ? p.HeaderBg : p.Tile, 24, new Thickness(20), header ? p.HeaderLine : p.Border);
        return card;
    }

    FrameworkElement WeatherCard(Palette p)
    {
        if (weather == null)
        {
            var empty = K.Col(6, K.T("🌤️", 28).Center(), K.Muted("날씨를 불러오려면 Windows 위치 권한을 켜 주세요", 13, true).Center());
            empty.VerticalAlignment = VerticalAlignment.Center;
            var c = K.Tile(empty, 24, new Thickness(20));
            ((FrameworkElement)c).Cursor = Cursors.Hand;
            c.MouseLeftButtonUp += async (_, _) => { weather = await Weather.GetAsync(true); RenderBento(); };
            return c;
        }
        var (grad, fgHex, subHex) = Weather.Theme(weather.Kind, p.IsDark);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (int i = 0; i < 3; i++) brush.GradientStops.Add(new GradientStop(Palette.C(grad[i]), i / 2.0));
        Color fg = Palette.C(fgHex), sub = Palette.C(subHex);
        var dock = new DockPanel();
        var top = K.Line(null, K.Row(4, K.I("MapPin", 14, sub), K.T(weather.Place ?? "현재 위치", 13, sub, FontWeights.SemiBold)), K.T(weather.Icon, 30));
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        var bottom = K.Col(0,
            K.T($"{weather.Temp}°", 44, fg, FontWeights.ExtraBold),
            K.T($"{weather.Label} · 최고 {weather.Max}° 최저 {weather.Min}°", 13, sub, FontWeights.Medium));
        bottom.VerticalAlignment = VerticalAlignment.Bottom;
        dock.Children.Add(bottom);
        var layer = new Grid();
        layer.Children.Add(Scene(weather.Kind));
        dock.Margin = new Thickness(20, 16, 20, 16);
        layer.Children.Add(dock);
        var card = new Border { Child = layer, Background = brush, CornerRadius = new CornerRadius(24), ClipToBounds = true };
        layer.SizeChanged += (_, e) => layer.Clip = new RectangleGeometry(new Rect(e.NewSize), 24, 24);
        return card;
    }

    FrameworkElement TodayCard(Palette p)
    {
        var t = p.Lav;
        var today = DateUtil.Today;
        var nEvents = Session.Visible(events).Count(e => string.CompareOrdinal(e.StartDate, today) <= 0 && string.CompareOrdinal(e.EndDate, today) >= 0);
        var dayTodos = todos.Where(x => x.Date == today).ToList();
        var now = DateTime.Now;
        clockText = K.T(now.ToString("HH"), 44, t.Fg, FontWeights.ExtraBold);
        colonText = K.T(":", 44, t.Fg, FontWeights.ExtraBold);
        // 숨 쉬듯: 1초 동안 천천히 옅어졌다가 1초 동안 다시 짙어진다 (뚝뚝 끊기는 깜박임 대신)
        colonText.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0.2, TimeSpan.FromSeconds(1))
        {
            AutoReverse = true,
            RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
            EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
        });
        var min = K.T(now.ToString("mm"), 44, t.Fg, FontWeights.ExtraBold);
        min.Tag = "min";
        var clockRow = K.Row(0, clockText, colonText, min);
        var dock = new DockPanel();
        var top = K.Line(null, K.T("오늘", 13, t.Sub, FontWeights.SemiBold), K.T(DateTime.Today.ToString("M/d ddd", DateUtil.Ko), 13, t.Sub, FontWeights.SemiBold));
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        var bottom = K.Col(0, clockRow, K.T($"일정 {nEvents}건 · 할 일 {dayTodos.Count(x => x.Done)}/{dayTodos.Count} 완료", 13, t.Sub, FontWeights.Medium));
        bottom.VerticalAlignment = VerticalAlignment.Bottom;
        dock.Children.Add(bottom);
        var card = K.Press(dock, () => Nav.OpenDay(today), t.Bg, radius: 24, padding: new Thickness(20, 16, 20, 16));
        return card;
    }

    string lastMinute = "";
    void TickClock()
    {
        if (clockText == null || colonText == null) return;
        var now = DateTime.Now;
        var m = now.ToString("HH:mm");
        if (m != lastMinute)
        {
            if (lastMinute != "") RenderBento();
            lastMinute = m;
            if (now.Minute % 20 == 0 && now.Second < 2) _ = RefreshWeather();
        }
    }

    /// <summary>움직이는 날씨 (웹 WeatherScene): 비 = 빗줄기, 눈 = 눈송이, 뇌우 = 빗줄기 + 번쩍, 밤 = 반짝이는 별</summary>
    static Canvas Scene(string kind)
    {
        var c = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        var rnd = new Random(kind.GetHashCode());
        void Fall(Shape sh, double x, double fromY, double toY, double seconds, double delay, double drift = 0)
        {
            Canvas.SetLeft(sh, x);
            var tt = new TranslateTransform(0, fromY);
            sh.RenderTransform = tt;
            c.Children.Add(sh);
            var y = new System.Windows.Media.Animation.DoubleAnimation(fromY, toY, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(delay) };
            tt.BeginAnimation(TranslateTransform.YProperty, y);
            if (drift != 0)
                tt.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(0, drift, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(delay) });
        }
        switch (kind)
        {
            case "rain":
            case "storm":
                for (int i = 0; i < 28; i++)
                    Fall(new Line { X1 = 0, Y1 = 0, X2 = -3, Y2 = 12, Stroke = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1.4, StrokeEndLineCap = PenLineCap.Round },
                        rnd.NextDouble() * 360, -20, 200, 0.6 + rnd.NextDouble() * 0.4, rnd.NextDouble() * 1.2, -12);
                if (kind == "storm")
                {
                    var flash = new Border { Background = Brushes.White, Width = 2000, Height = 400, Opacity = 0 };
                    c.Children.Add(flash);
                    var a = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(6) };
                    a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(4.6)));
                    a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.35, TimeSpan.FromSeconds(4.7)));
                    a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(4.9)));
                    a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0.25, TimeSpan.FromSeconds(5.0)));
                    a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(5.3)));
                    flash.BeginAnimation(OpacityProperty, a);
                }
                break;
            case "snow":
                for (int i = 0; i < 26; i++)
                {
                    var r = 2 + rnd.NextDouble() * 3;
                    Fall(new Ellipse { Width = r, Height = r, Fill = new SolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF)) },
                        rnd.NextDouble() * 360, -10, 200, 4 + rnd.NextDouble() * 4, rnd.NextDouble() * 6, rnd.NextDouble() * 30 - 15);
                }
                break;
            case "night":
                for (int i = 0; i < 18; i++)
                {
                    var r = 1.5 + rnd.NextDouble() * 1.5;
                    var star = new Ellipse { Width = r, Height = r, Fill = Brushes.White };
                    Canvas.SetLeft(star, rnd.NextDouble() * 360);
                    Canvas.SetTop(star, rnd.NextDouble() * 160);
                    star.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.2, 0.9, TimeSpan.FromSeconds(1.5 + rnd.NextDouble() * 2)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(rnd.NextDouble() * 2) });
                    c.Children.Add(star);
                }
                break;
            case "cloud":
                for (int i = 0; i < 3; i++)
                {
                    var cloud = new Ellipse { Width = 120 + i * 40, Height = 40 + i * 10, Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)) };
                    Canvas.SetTop(cloud, 20 + i * 45);
                    var tt = new TranslateTransform();
                    cloud.RenderTransform = tt;
                    c.Children.Add(cloud);
                    tt.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(-200, 400, TimeSpan.FromSeconds(30 + i * 10)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-i * 9) });
                }
                break;
            case "sun":
                var glow = new Ellipse { Width = 160, Height = 160, Fill = new RadialGradientBrush(Color.FromArgb(0x70, 0xFF, 0xF3, 0xB0), Color.FromArgb(0, 0xFF, 0xF3, 0xB0)) };
                Canvas.SetLeft(glow, 230);
                Canvas.SetTop(glow, -50);
                glow.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.6, 1, TimeSpan.FromSeconds(3)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
                c.Children.Add(glow);
                break;
        }
        return c;
    }

    async Task RefreshWeather() { weather = await Weather.GetAsync(); RenderBento(); }

    // ------------------------------------------------------------ 달력 칸

    readonly ContentControl calHeader = new();

    void RenderCalendarTile()
    {
        var p = ThemeManager.Current;
        var dock = new DockPanel();
        RenderCalendarHeader();
        DockPanel.SetDock(calHeader, Dock.Top);
        K.Free(calHeader);
        dock.Children.Add(calHeader);
        var groups = GroupBar(p);
        DockPanel.SetDock(groups, Dock.Top);
        dock.Children.Add(groups);
        grid.Margin = new Thickness(0, 8, 0, 0);
        K.Free(grid);
        dock.Children.Add(grid);
        grid.Render();
        calendarTile.Child = dock;
        calendarTile.Background = Palette.B(p.Tile);
        _ = ApplyCalendarBackground(p);
        calendarTile.BorderBrush = Palette.B(p.Border);
        calendarTile.BorderThickness = new Thickness(1);
        calendarTile.CornerRadius = new CornerRadius(24);
        calendarTile.Padding = new Thickness(16, 14, 16, 8);
    }

    /// <summary>
    /// 달력 배경 (설정 > 화면 > 달력 배경, 웹과 같음): 사진을 칸에 꽉 차게(가운데 기준으로 잘라) 깔고 칸 색을 Dim 만큼 덮는다.
    /// 사진과 덮개를 한 그림(DrawingBrush)으로 묶어 칸의 둥근 모서리 안에 같이 잘리게 한다.
    /// </summary>
    async Task ApplyCalendarBackground(Palette p)
    {
        var bg = Session.Background;
        if (bg == null || bg.Url == "") return;
        var img = await Img.Load(bg.Url);
        if (img == null || Session.Background?.Url != bg.Url || ThemeManager.Current != p) return;
        var rect = new Rect(0, 0, img.PixelWidth, img.PixelHeight);
        var group = new DrawingGroup();
        group.Children.Add(new ImageDrawing(img, rect));
        if (bg.Dim > 0) group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb((byte)Math.Round(bg.Dim * 255), p.Tile.R, p.Tile.G, p.Tile.B)), null, new RectangleGeometry(rect)));
        group.Freeze();
        calendarTile.Background = new DrawingBrush(group) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
    }

    void RenderCalendarHeader()
    {
        var p = ThemeManager.Current;
        var f = grid.FocusMonth;
        var title = K.Press(K.Row(6, K.T($"{f.Year}년 {f.Month:00}월", 24, p.Fg, FontWeights.ExtraBold), K.I("ChevronDown", 18, p.MutedFg)),
            () => MonthPicker.Show(f, (y, m) => grid.ShowMonth(y, m)), radius: 10, padding: new Thickness(8, 2, 8, 2));
        var nav = K.Row(6,
            K.IconButton("ChevronLeft", () => grid.MoveMonth(-1), "이전 달", 36, 18, bg: p.Muted),
            K.IconButton("ChevronRight", () => grid.MoveMonth(1), "다음 달", 36, 18, bg: p.Muted));
        var right = K.Row(8,
            K.IconButton("Search", () => SearchDialog.Show(), "검색 (Ctrl+F)", 36, 18),
            K.IconButton("RefreshCw", () => _ = ReloadAll(), "새로 고침 (F5)", 36, 18),
            K.Button("오늘", () => GoTo(DateUtil.Today), "pastel", height: 36, fontSize: 14),
            K.Button("새 일정", () => Nav.NewEvent(grid.Selected), "default", "Plus", 36, 14));
        calHeader.Content = K.Line(nav, title.M(8, 0, 0, 0), right);
    }

    FrameworkElement GroupBar(Palette p)
    {
        var hidden = AppSettings.Current.HiddenGroupIds;
        var all = Session.Groups.Count > 0 && hidden.Count == 0;
        var wrap = new WrapPanel();
        void Chip(string label, Color? dot, int count, bool on, Action click)
        {
            var content = K.Row(6, dot is { } d ? K.Dot(d, 8) : null, K.T(label, 13, on ? p.Fg : p.MutedFg, on ? FontWeights.SemiBold : FontWeights.Medium),
                count > 0 ? K.T(count.ToString(), 11, p.MutedFg) : null);
            var c = K.Press(content, click, on ? p.Tile : null, radius: 10, padding: new Thickness(12, 6, 12, 6));
            if (on) c.Effect = K.Shadow(0.08, 6, 1);
            c.Margin = new Thickness(0, 0, 2, 0);
            wrap.Children.Add(c);
        }
        Chip("전체", null, 0, all, () => { hidden.Clear(); SaveFilter(); });
        foreach (var g in Session.Groups)
        {
            var only = hidden.Count == Session.Groups.Count - 1 && !hidden.Contains(g.Id);
            Chip(g.IsPersonal ? $"{g.Name}" : g.Name, Palette.C(g.Color), g.IsPersonal ? 0 : g.MemberCount, only, () =>
            {
                hidden.Clear();
                hidden.AddRange(Session.Groups.Where(x => x.Id != g.Id).Select(x => x.Id));
                SaveFilter();
            });
        }
        var box = K.Box(wrap, p.Muted, 14, new Thickness(4));
        box.HorizontalAlignment = HorizontalAlignment.Left;
        box.Margin = new Thickness(0, 10, 0, 0);
        return box;

        void SaveFilter()
        {
            AppSettings.Current.Save();
            RenderCalendarTile();
            Widgets.WidgetManager.RefreshAll();
            panel?.Refresh();
        }
    }

    // ------------------------------------------------------------ 데이터

    public void GoTo(string ymd)
    {
        grid.Select(ymd);
        panel?.ShowDay(ymd);
        RenderCalendarHeader();
    }

    async Task LoadRange()
    {
        var seq = ++loadSeq;
        var from = DateUtil.AddDays(grid.RangeFrom, -7);
        var to = DateUtil.AddDays(grid.RangeTo, 7);
        var key = $"grid-{from}";
        var evTask = Session.LoadEventsAsync(from, to, "ev-" + key);
        var tdTask = Session.LoadTodosAsync(from, to, "td-" + key);
        var (ev, _) = await evTask;
        var (td, _) = await tdTask;
        if (seq != loadSeq) return;
        events = ev;
        todos = td;
        grid.SetData(events, todos);
        RenderBento();
    }

    public async Task ReloadAll()
    {
        await Session.RefreshMetaAsync();
        Build();
        await LoadRange();
        panel?.Refresh();
        _ = ChatStore.RefreshRooms();
    }

    public void SetUnread(int count) => panel?.SetUnread(count);

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Modal.CloseTop()) { e.Handled = true; return; }
        if (Modal.IsOpen || Keyboard.FocusedElement is TextBox or PasswordBox) return;
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch (e.Key)
        {
            case Key.F when ctrl: SearchDialog.Show(); break;
            case Key.N when ctrl: Nav.NewEvent(grid.Selected); break;
            case Key.F5: _ = ReloadAll(); break;
            case Key.PageUp: grid.MoveMonth(-1); break;
            case Key.PageDown: grid.MoveMonth(1); break;
            case Key.Up: grid.Scroll(-1); break;
            case Key.Down: grid.Scroll(1); break;
            case Key.T: GoTo(DateUtil.Today); break;
            default: return;
        }
        e.Handled = true;
    }

    public string SelectedDate => grid.Selected;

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
            trayHintShown = true;
        }
        base.OnClosing(e);
    }

    void RestorePlacement()
    {
        var s = AppSettings.Current;
        if (s.WindowWidth is > 900 && s.WindowHeight is > 500)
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
}
