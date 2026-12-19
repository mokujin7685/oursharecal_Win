using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using ourShareCal_WIN.Core;

namespace ourShareCal_WIN.Ui;

/// <summary>그림 불러오기 (주소 → 그림, 메모리에 기억)</summary>
public static class Img
{
    static readonly Dictionary<string, Task<BitmapSource?>> cache = [];

    public static Task<BitmapSource?> Load(string url)
    {
        if (!cache.TryGetValue(url, out var t))
            cache[url] = t = Fetch(url);
        return t;
    }

    static async Task<BitmapSource?> Fetch(string url)
    {
        try { return FromBytes(await ApiClient.Instance.GetBytesAsync(url)); }
        catch (Exception) { cache.Remove(url); return null; }
    }

    public static BitmapSource? FromBytes(byte[] bytes, int decodeWidth = 0)
    {
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.StreamSource = new MemoryStream(bytes);
            if (decodeWidth > 0) b.DecodePixelWidth = decodeWidth;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception) { return null; }
    }

    /// <summary>주소의 그림을 채워 그리는 칸 (불러오는 동안 옅은 바탕)</summary>
    public static Border Cover(string? url, double width, double height, double radius = 12, Func<Task<BitmapSource?>>? loader = null)
    {
        var box = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(radius), Background = Palette.B(K.P.Muted) };
        if (double.IsNaN(width)) box.ClearValue(FrameworkElement.WidthProperty);
        _ = Fill();
        return box;

        async Task Fill()
        {
            var img = loader != null ? await loader() : url != null ? await Load(url) : null;
            if (img != null) box.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        }
    }
}

public static partial class K2
{
    static Palette P => ThemeManager.Current;

    static readonly string[] AvatarColors = ["#F9A8D4", "#A5B4FC", "#86EFAC", "#FCD34D", "#93C5FD", "#C4B5FD", "#FDBA74", "#5EEAD4"];

    /// <summary>프로필 사진 (없으면 이름 첫 글자 동그라미)</summary>
    public static Border Avatar(string? url, string? name, double size = 36, string? icon = null, Color? bg = null)
    {
        var n = string.IsNullOrWhiteSpace(name) ? "?" : name.Trim();
        var color = bg ?? Palette.C(AvatarColors[Math.Abs(n.GetHashCode()) % AvatarColors.Length]);
        var b = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = Palette.B(color),
            Child = icon != null
                ? K.I(icon, size * 0.5, Palette.ReadableOn(color)).Center()
                : K.T(n[..1], size * 0.42, Palette.ReadableOn(color), FontWeights.Bold).Center(),
        };
        if (!string.IsNullOrEmpty(url)) _ = Fill();
        return b;

        async Task Fill()
        {
            var img = await Img.Load(url!);
            if (img != null) { b.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; b.Child = null; }
        }
    }
}

/// <summary>
/// 창 안에 뜨는 대화상자 (웹 Dialog: 어두운 바탕 + 가운데 둥근 칸).
///   MainWindow 가 Host 를 정해 둔다. Host 가 없으면 작은 창으로 띄운다.
/// </summary>
public sealed class Modal
{
    public static Grid? Host { get; set; }
    static readonly List<Modal> stack = [];

    readonly Grid layer;
    readonly Window? window;
    public Border Card { get; }
    public event Action? Closed;
    bool closed;

    Modal(UIElement content, double width, bool dismissable, double maxHeight)
    {
        var p = ThemeManager.Current;
        Card = new Border
        {
            Child = K.Free(content),
            Width = width,
            MaxHeight = maxHeight,
            Background = Palette.B(p.Tile),
            BorderBrush = Palette.B(p.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(24),
            Effect = K.Shadow(0.25, 40, 12),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = false,
        };
        Card.MouseDown += (_, e) => e.Handled = true;
        layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)) };
        layer.Children.Add(Card);
        if (dismissable) layer.MouseDown += (_, e) => { if (e.OriginalSource == layer) Close(); };

        if (Host != null)
        {
            Host.Children.Add(layer);
            Host.Visibility = Visibility.Visible;
            layer.Opacity = 0;
            layer.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
            Card.RenderTransform = new ScaleTransform(0.96, 0.96);
            Card.RenderTransformOrigin = new Point(0.5, 0.5);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ((ScaleTransform)Card.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            ((ScaleTransform)Card.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }
        else
        {
            layer.Background = Palette.B(p.Bg);
            Card.Effect = null;
            Card.BorderThickness = new Thickness(0);
            window = new Window
            {
                Content = layer,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                FontFamily = K.Font,
                Title = "우리 공유 달력",
                Icon = Application.Current.MainWindow?.Icon,
            };
            window.Closed += (_, _) => Close();
            window.Show();
        }
        stack.Add(this);
    }

    public static Modal Show(UIElement content, double width = 440, bool dismissable = true, double maxHeight = 760) => new(content, width, dismissable, maxHeight);

    public static bool CloseTop()
    {
        if (stack.Count == 0) return false;
        stack[^1].Close();
        return true;
    }

    public static bool IsOpen => stack.Count > 0;

    public void Close()
    {
        if (closed) return;
        closed = true;
        stack.Remove(this);
        if (window != null) { if (window.IsLoaded) window.Close(); }
        else if (Host != null)
        {
            Host.Children.Remove(layer);
            if (Host.Children.Count == 0) Host.Visibility = Visibility.Collapsed;
        }
        Closed?.Invoke();
    }

    /// <summary>제목 + 닫기 버튼 + 본문 (+ 아래 버튼들)</summary>
    public static FrameworkElement Frame(string title, UIElement body, Action close, UIElement? footer = null, string? subtitle = null, bool scroll = true, UIElement? headerRight = null)
    {
        var p = ThemeManager.Current;
        var dock = new DockPanel { LastChildFill = true };
        var head = K.Line(null,
            K.Col(2, K.T(title, 18, p.Fg, FontWeights.Bold), subtitle != null ? K.Muted(subtitle, 13, true) : null),
            headerRight, K.IconButton("X", close, "닫기", 32, 18));
        head.Margin = new Thickness(24, 20, 16, 12);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        if (footer != null)
        {
            var f = new Border { Child = K.Free(footer), Padding = new Thickness(24, 12, 24, 20) };
            DockPanel.SetDock(f, Dock.Bottom);
            dock.Children.Add(f);
        }
        var inner = new Border { Child = K.Free(body), Padding = new Thickness(24, 0, 24, footer == null ? 24 : 4) };
        dock.Children.Add(scroll ? K.Scroll(inner) : inner);
        return dock;
    }
}

/// <summary>확인 / 알림 / 입력 대화상자</summary>
public static class Dialogs
{
    static Palette P => ThemeManager.Current;

    public static Task<bool> Confirm(string title, string message, string ok = "확인", bool danger = false, string cancel = "취소")
    {
        var tcs = new TaskCompletionSource<bool>();
        Modal? m = null;
        var body = K.Col(20,
            K.Col(8, K.T(title, 17, P.Fg, FontWeights.Bold, wrap: true), string.IsNullOrEmpty(message) ? null : K.Muted(message, 14, true)),
            Buttons(cancel != "" ? K.Button(cancel, () => Done(false), "outline") : null, K.Button(ok, () => Done(true), danger ? "danger" : "default")));
        m = Modal.Show(new Border { Child = body, Padding = new Thickness(24) }, 380);
        m.Closed += () => tcs.TrySetResult(false);
        return tcs.Task;

        void Done(bool v) { tcs.TrySetResult(v); m!.Close(); }
    }

    public static Task Alert(string title, string message = "") => Confirm(title, message, "확인", cancel: "");

    public static Task<string?> Prompt(string title, string? message = null, string text = "", string placeholder = "", string ok = "확인", int maxLength = 0)
    {
        var tcs = new TaskCompletionSource<string?>();
        Modal? m = null;
        var input = K.Input(placeholder, text, maxLength: maxLength);
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) Done(input.Text); };
        var body = K.Col(16,
            K.Col(8, K.T(title, 17, P.Fg, FontWeights.Bold), message != null ? K.Muted(message, 14, true) : null),
            input,
            Buttons(K.Button("취소", () => Done(null), "outline"), K.Button(ok, () => Done(input.Text))));
        m = Modal.Show(new Border { Child = body, Padding = new Thickness(24) }, 400);
        m.Closed += () => tcs.TrySetResult(null);
        input.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return tcs.Task;

        void Done(string? v) { tcs.TrySetResult(v); m!.Close(); }
    }

    /// <summary>오른쪽 정렬 버튼 줄 (같은 너비)</summary>
    public static FrameworkElement Buttons(params UIElement?[] buttons)
    {
        var g = new UniformGrid { Rows = 1 };
        foreach (var b in buttons)
        {
            if (b == null) continue;
            if (b is FrameworkElement fe) fe.Margin = new Thickness(4, 0, 4, 0);
            g.Children.Add(b);
        }
        return new Border { Child = g, Margin = new Thickness(-4, 0, -4, 0) };
    }

    /// <summary>창 아래쪽에 잠깐 뜨는 알림 (웹 showAlert/snackbar)</summary>
    public static void Snack(string text)
    {
        var host = Modal.Host?.Parent as Grid;
        if (host == null) { MessageBox.Show(text, "우리 공유 달력"); return; }
        var b = new Border
        {
            Child = K.T(text, 14, P.Bg, FontWeights.Medium, wrap: true),
            Background = Palette.B(P.Fg),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 12, 18, 12),
            Margin = new Thickness(0, 0, 0, 32),
            MaxWidth = 480,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Effect = K.Shadow(0.2, 20, 6),
            IsHitTestVisible = false,
        };
        Panel.SetZIndex(b, 1000);
        Grid.SetColumnSpan(b, 10);
        Grid.SetRowSpan(b, 10);
        host.Children.Add(b);
        b.Enter(12);
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            fade.Completed += (_, _) => host.Children.Remove(b);
            b.BeginAnimation(UIElement.OpacityProperty, fade);
        };
        t.Start();
    }

    /// <summary>API 오류 메시지를 보여 주고 삼킨다</summary>
    public static async Task Run(Func<Task> action, string? fail = null)
    {
        try { await action(); }
        catch (ApiException e) { Snack(fail != null ? $"{fail} ({e.Message})" : e.Message); }
    }

    /// <summary>오른쪽 클릭·더보기 메뉴</summary>
    public static void Menu(FrameworkElement anchor, params (string icon, string text, Action action, bool danger)[] items)
    {
        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.MousePoint,
            StaysOpen = false,
            AllowsTransparency = true,
        };
        var col = new StackPanel { Margin = new Thickness(6) };
        foreach (var (icon, text, action, danger) in items)
        {
            var color = danger ? P.Destructive : P.Fg;
            var row = K.Press(K.Row(10, K.I(icon, 16, danger ? P.Destructive : P.MutedFg), K.T(text, 14, color)), () => { popup.IsOpen = false; action(); },
                radius: 8, padding: new Thickness(10, 8, 16, 8));
            col.Children.Add(row);
        }
        popup.Child = new Border
        {
            Child = col,
            Background = Palette.B(P.Tile),
            BorderBrush = Palette.B(P.Border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            MinWidth = 160,
            Margin = new Thickness(8),
            Effect = K.Shadow(0.16, 24, 6),
        };
        popup.IsOpen = true;
    }
}
