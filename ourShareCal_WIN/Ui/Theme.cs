using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ourShareCal_WIN.Core;

namespace ourShareCal_WIN.Ui;

/// <summary>파스텔 칸 색: 바탕 / 글자 / 보조 글자 / 막대 / 막대 바탕 (웹 global.css --pastel-*)</summary>
public sealed record Tone(Color Bg, Color Fg, Color Sub, Color Bar, Color Track);

/// <summary>
/// 앱 색. 웹 클라이언트 global.css(:root / .dark:root, shadcn neutral)와 같은 값을 HSL 그대로 옮겼다.
/// </summary>
public sealed record Palette(
    string Name,
    Color Bg, Color Fg, Color Primary, Color PrimaryFg,
    Color Muted, Color MutedFg, Color Destructive, Color Border,
    Color Sunday, Color Saturday, Color Surface, Color Tile,
    Tone Blue, Tone Green, Tone Lav,
    Color HeaderBg, Color HeaderLine)
{
    public bool IsDark => Name == "dark";
    // 짧은 이름 (위젯·대화상자에서 씀)
    public Color Text => Fg;
    public Color Sub => MutedFg;
    public Color Faint => Mix(MutedFg, Bg, 0.35);
    public Color Chip => Muted;
    public Color Ok => Green.Bar;

    public static readonly Palette Light = new("light",
        Bg: H(0, 0, 100), Fg: H(0, 0, 3.9), Primary: H(221, 83, 53), PrimaryFg: H(0, 0, 100),
        Muted: H(0, 0, 96.1), MutedFg: H(0, 0, 45.1), Destructive: H(0, 84.2, 60.2), Border: H(0, 0, 89.8),
        Sunday: H(0, 72, 51), Saturday: H(221, 83, 53), Surface: H(0, 0, 96), Tile: H(0, 0, 100),
        Blue: new(H(214, 95, 93), H(226, 57, 21), H(226, 71, 40), H(221, 83, 53), H(213, 97, 87)),
        Green: new(H(149, 80, 90), H(144, 80, 10), H(163, 94, 24), H(161, 94, 30), H(152, 76, 80)),
        Lav: new(H(251, 91, 95), H(261, 73, 23), H(263, 70, 50), H(262, 83, 58), H(251, 95, 92)),
        HeaderBg: C("#FBF8F3"), HeaderLine: C("#EDE6DA"));

    public static readonly Palette Dark = new("dark",
        Bg: H(0, 0, 3.9), Fg: H(0, 0, 98), Primary: H(213, 94, 68), PrimaryFg: H(0, 0, 3.9),
        Muted: H(0, 0, 14.9), MutedFg: H(0, 0, 63.9), Destructive: H(0, 70.9, 59.4), Border: H(0, 0, 14.9),
        Sunday: H(0, 72, 60), Saturday: H(217, 91, 65), Surface: H(0, 0, 3.9), Tile: H(0, 0, 9),
        Blue: new(H(223, 40, 15), H(214, 95, 93), H(212, 96, 78), H(213, 94, 68), H(214, 52, 25)),
        Green: new(H(156, 44, 11), H(149, 80, 90), H(156, 72, 67), H(158, 64, 52), H(143, 61, 20)),
        Lav: new(H(253, 38, 16), H(251, 91, 95), H(252, 95, 85), H(255, 92, 76), H(264, 67, 35)),
        HeaderBg: C("#1E1B16"), HeaderLine: C("#2E2A22"));

    public static Palette Of(string scheme) => scheme == "dark" ? Dark : Light;

    /// <summary>HSL(도, %, %) → 색</summary>
    public static Color H(double h, double s, double l)
    {
        s /= 100; l /= 100;
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    /// <summary>'#RRGGBB' 또는 웹식 '#RRGGBBAA' → 색</summary>
    public static Color C(string? hex)
    {
        if (string.IsNullOrEmpty(hex) || hex[0] != '#') return Colors.Gray;
        try
        {
            if (hex.Length == 9) // 웹 #RRGGBBAA → WPF #AARRGGBB
                hex = "#" + hex[7..9] + hex[1..7];
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (FormatException) { return Colors.Gray; }
    }

    public static SolidColorBrush B(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static SolidColorBrush B(string? hex, string fallback = "#A9C2F2") => B(C(string.IsNullOrEmpty(hex) ? fallback : hex));

    /// <summary>같은 색에 투명도 (0~1)</summary>
    public static SolidColorBrush Alpha(Color c, double a) => B(WithAlpha(c, a));
    public static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * 255), c.R, c.G, c.B);

    /// <summary>진한 색 위 글자는 흰색, 연한 색(파스텔) 위는 검은색 (웹 readableOn)</summary>
    public static Color ReadableOn(Color bg) => 0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B > 160 ? C("#0A0A0A") : Colors.White;

    /// <summary>두 색 섞기 (t: 0 = a, 1 = b)</summary>
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}

/// <summary>
/// 화면 테마 (웹 shared/theme.js 와 같은 선택지)
///   system: Windows 앱 모드 / time: 저녁 7시~아침 7시는 다크 / light / dark
/// </summary>
public static class ThemeManager
{
    public const int NightFrom = 19, NightTo = 7;
    public static Palette Current { get; private set; } = Palette.Light;
    public static Palette P => Current;
    public static event Action? Changed;

    public static string SystemScheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v && v == 0 ? "dark" : "light";
    }

    public static string Resolve(string mode) => mode switch
    {
        "light" or "dark" => mode,
        "time" => DateTime.Now.Hour >= NightFrom || DateTime.Now.Hour < NightTo ? "dark" : "light",
        _ => SystemScheme(),
    };

    /// <summary>지금 맞는 테마를 계산해 바뀌었으면 적용 (force: 같아도 다시 그림)</summary>
    public static void Apply(bool force = false)
    {
        var next = Palette.Of(Resolve(Environment.GetEnvironmentVariable("OURSHARECAL_THEME") ?? AppSettings.Current.Theme));
        if (!force && next == Current && applied) return;
        applied = true;
        Current = next;
        var app = Application.Current;
#pragma warning disable WPF0001 // Fluent ThemeMode (실험 API)
        app.ThemeMode = next.IsDark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        var r = app.Resources;
        void Set(string key, Color c) => r[key] = Palette.B(c);
        Set("BgBrush", next.Bg);
        Set("FgBrush", next.Fg);
        Set("TextBrush", next.Fg);
        Set("PrimaryBrush", next.Primary);
        Set("PrimaryFgBrush", next.PrimaryFg);
        Set("MutedBrush", next.Muted);
        Set("MutedFgBrush", next.MutedFg);
        Set("SubBrush", next.MutedFg);
        Set("FaintBrush", Palette.WithAlpha(next.MutedFg, 0.7));
        Set("DangerBrush", next.Destructive);
        Set("BorderBrush", next.Border);
        Set("SurfaceBrush", next.Surface);
        Set("TileBrush", next.Tile);
        Set("SundayBrush", next.Sunday);
        Set("SaturdayBrush", next.Saturday);
        Set("BlueBgBrush", next.Blue.Bg);
        Set("BlueFgBrush", next.Blue.Fg);
        Set("BlueSubBrush", next.Blue.Sub);
        Set("BlueTrackBrush", next.Blue.Track);
        Set("HoverBrush", Palette.WithAlpha(next.Muted, next.IsDark ? 0.9 : 0.8));
        Changed?.Invoke();
    }

    static bool applied;

    public static void Watch()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General) Application.Current.Dispatcher.BeginInvoke(() => Apply());
        };
        // 시간대 모드: 7시·19시에 바뀌도록
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += (_, _) => Apply();
        timer.Start();
    }

    public static void SetMode(string mode)
    {
        AppSettings.Current.Theme = mode;
        AppSettings.Current.Save();
        Apply();
    }

    /// <summary>라이트 ↔ 다크 바로 바꾸기 (인사말 칸의 ☀️/🌙)</summary>
    public static void Toggle() => SetMode(Current.IsDark ? "light" : "dark");
}
