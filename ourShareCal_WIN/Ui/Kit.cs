using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ourShareCal_WIN.Ui;

/// <summary>
/// 누를 수 있는 칸 (웹 Pressable). 마우스를 올리면 Hover 색, 누르면 Pressed 색.
///   Button 템플릿 대신 Border 로 만들어 모양(둥근 모서리·안쪽 여백)을 웹과 똑같이 맞춘다.
/// </summary>
public class Clickable : Border
{
    Brush? normal;
    public Brush? Hover { get; set; }
    public Brush? Pressed { get; set; }
    public double HoverOpacity { get; set; } = 1;
    public event Action? Click;
    public event Action? RightClick;
    /// <summary>코드에서 누르기 (자체 점검용)</summary>
    public void PerformClick() => Click?.Invoke();
    bool down;

    public Clickable()
    {
        Cursor = Cursors.Hand;
        Focusable = true;
        FocusVisualStyle = null;
        Loaded += (_, _) => normal ??= Background;
        MouseEnter += (_, _) =>
        {
            normal ??= Background;
            if (Hover != null) Background = Hover;
            if (HoverOpacity < 1) Opacity = HoverOpacity;
        };
        MouseLeave += (_, _) =>
        {
            down = false;
            Background = normal;
            Opacity = IsEnabled ? 1 : 0.5;
        };
        MouseLeftButtonDown += (_, e) =>
        {
            down = true;
            if (Pressed != null) Background = Pressed;
            e.Handled = true;
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!down) return;
            down = false;
            Background = IsMouseOver && Hover != null ? Hover : normal;
            e.Handled = true;
            if (IsEnabled) Click?.Invoke();
        };
        MouseRightButtonUp += (_, e) =>
        {
            if (RightClick == null) return;
            e.Handled = true;
            RightClick();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space && IsEnabled)
            {
                e.Handled = true;
                Click?.Invoke();
            }
        };
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.5;
    }

    /// <summary>기본 배경을 바꾼다 (선택 상태 등)</summary>
    public void SetBackground(Brush? b)
    {
        normal = b;
        Background = IsMouseOver && Hover != null ? Hover : b;
    }
}

/// <summary>웹 화면 조각을 코드로 만드는 도우미 (Tailwind 클래스를 옮긴 크기·색)</summary>
public static class K
{
    public static Palette P => ThemeManager.Current;
    public static readonly FontFamily Font = new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Pretendard Variable, Malgun Gothic, Segoe UI Emoji");
    public static readonly FontFamily Emoji = new("Segoe UI Emoji");

    // ------------------------------------------------------------ 글자

    public static TextBlock T(string? text, double size = 14, Color? color = null, FontWeight? weight = null, bool wrap = false, int maxLines = 0)
    {
        // 이모지가 있으면 컬러로 그린다. WPF 기본 TextBlock 은 이모지를 흑백 윤곽으로만 그려서,
        // 웹(브라우저)과 같은 Windows 컬러 이모지(Segoe UI Emoji)를 Emoji.Wpf 로 그린다
        TextBlock t = HasEmoji(text) ? new Emoji.Wpf.TextBlock { Text = text! } : new TextBlock { Text = text ?? "" };
        t.FontSize = size;
        t.FontFamily = Font;
        t.Foreground = Palette.B(color ?? P.Fg);
        t.FontWeight = weight ?? FontWeights.Normal;
        t.VerticalAlignment = VerticalAlignment.Center;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        t.TextWrapping = wrap || maxLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap;
        if (maxLines > 1) t.MaxHeight = size * 1.45 * maxLines;
        return t;
    }

    /// <summary>이모지가 들어 있나: 서로게이트 쌍(대부분의 이모지), ⏰ ☀ ☁ ⛅ ❄ ⭐ 같은 기호 영역, 이모지 표시 선택자(FE0F)</summary>
    public static bool HasEmoji(string? s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        foreach (var c in s)
            if (char.IsSurrogate(c) || (c >= '⌀' && c <= '⏿') || (c >= '☀' && c <= '➿') || (c >= '⬀' && c <= '⯿') || c == '️') return true;
        return false;
    }

    /// <summary>나중에 글자를 바꾸는 칸: 이모지면 컬러로 다시 그리게 Emoji.Wpf 쪽 Text 로 넣는다</summary>
    public static void SetText(TextBlock t, string? text)
    {
        if (t is Emoji.Wpf.TextBlock e) e.Text = text ?? "";
        else t.Text = text ?? "";
    }

    public static TextBlock Muted(string? text, double size = 13, bool wrap = false) => T(text, size, P.MutedFg, wrap: wrap);
    public static TextBlock Bold(string? text, double size = 14, Color? color = null) => T(text, size, color, FontWeights.Bold);
    public static TextBlock Semi(string? text, double size = 14, Color? color = null) => T(text, size, color, FontWeights.SemiBold);

    /// <summary>여러 조각(굵기·색이 다른 글자)을 한 줄에</summary>
    public static TextBlock Runs(double size, params (string text, Color? color, FontWeight? weight)[] runs)
    {
        var t = T("", size);
        foreach (var (text, color, weight) in runs)
            t.Inlines.Add(new System.Windows.Documents.Run(text) { Foreground = Palette.B(color ?? P.Fg), FontWeight = weight ?? FontWeights.Normal });
        return t;
    }

    public static FrameworkElement I(string icon, double size = 16, Color? color = null, double stroke = 2) => Icons.Make(icon, size, color ?? P.MutedFg, stroke);

    // ------------------------------------------------------------ 배치

    /// <summary>
    /// 다시 짤 때 재사용하는 요소를 예전 부모에서 떼어 낸다.
    /// WPF 는 한 요소가 부모를 하나만 가질 수 있어서, 안 떼고 새 칸에 넣으면 "이미 다른 요소의 논리 자식" 예외가 난다.
    /// </summary>
    public static T Free<T>(T e) where T : UIElement
    {
        var parent = (e as FrameworkElement)?.Parent ?? VisualTreeHelper.GetParent(e);
        switch (parent)
        {
            case Panel p: p.Children.Remove(e); break;
            case Decorator d when d.Child == e: d.Child = null; break;
            case ContentControl c when c.Content == e: c.Content = null; break;
            case ContentPresenter cp when cp.Content == e: cp.Content = null; break;
            case System.Windows.Controls.Primitives.Popup pp when pp.Child == e: pp.Child = null; break;
        }
        return e;
    }

    /// <summary>Row/Col 이 간격을 더하기 전의 원래 여백 (다시 짤 때 간격이 계속 쌓이지 않게)</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, object> baseMargin = new();

    public static StackPanel Row(double gap, params UIElement?[] children) => Stack(Orientation.Horizontal, gap, children);
    public static StackPanel Col(double gap, params UIElement?[] children) => Stack(Orientation.Vertical, gap, children);

    static StackPanel Stack(Orientation o, double gap, UIElement?[] children)
    {
        var s = new StackPanel { Orientation = o };
        bool first = true;
        foreach (var c in children)
        {
            if (c == null) continue;
            Free(c);
            if (c is FrameworkElement f0 && gap > 0)
            {
                if (baseMargin.TryGetValue(f0, out var bm)) f0.Margin = (Thickness)bm;
                else baseMargin.Add(f0, f0.Margin);
            }
            if (!first && gap > 0 && c is FrameworkElement fe)
            {
                var m = fe.Margin;
                fe.Margin = o == Orientation.Horizontal ? new Thickness(m.Left + gap, m.Top, m.Right, m.Bottom) : new Thickness(m.Left, m.Top + gap, m.Right, m.Bottom);
            }
            s.Children.Add(c);
            first = false;
        }
        return s;
    }

    /// <summary>왼쪽부터 쌓고 마지막 하나가 남은 자리를 채운다. right 는 오른쪽 끝에 붙는다</summary>
    public static DockPanel Line(UIElement? left, UIElement fill, params UIElement?[] right)
    {
        var d = new DockPanel { LastChildFill = true };
        if (left != null)
        {
            DockPanel.SetDock(Free(left), Dock.Left);
            d.Children.Add(left);
        }
        foreach (var r in right.Reverse())
        {
            if (r == null) continue;
            DockPanel.SetDock(Free(r), Dock.Right);
            d.Children.Add(r);
        }
        d.Children.Add(Free(fill));
        return d;
    }

    public static T M<T>(this T el, double l, double t, double r, double b) where T : FrameworkElement
    {
        el.Margin = new Thickness(l, t, r, b);
        return el;
    }

    public static T M<T>(this T el, double all) where T : FrameworkElement
    {
        el.Margin = new Thickness(all);
        return el;
    }

    public static T Tip<T>(this T el, string tip) where T : FrameworkElement
    {
        el.ToolTip = tip;
        return el;
    }

    public static T Center<T>(this T el) where T : FrameworkElement
    {
        el.HorizontalAlignment = HorizontalAlignment.Center;
        el.VerticalAlignment = VerticalAlignment.Center;
        return el;
    }

    public static Border Box(UIElement? child, Color? bg = null, double radius = 0, Thickness? padding = null, Color? border = null, double borderWidth = 1) => new()
    {
        Child = child == null ? null : Free(child),
        Background = bg is { } b ? Palette.B(b) : Brushes.Transparent,
        CornerRadius = new CornerRadius(radius),
        Padding = padding ?? new Thickness(0),
        BorderBrush = border is { } bc ? Palette.B(bc) : null,
        BorderThickness = border != null ? new Thickness(borderWidth) : new Thickness(0),
    };

    /// <summary>벤토 칸: 흰 칸 + 옅은 테두리, rounded-3xl(24)</summary>
    public static Border Tile(UIElement? child, double radius = 24, Thickness? padding = null) =>
        Box(child, P.Tile, radius, padding ?? new Thickness(0), P.Border);

    /// <summary>설정 목록 칸: 둥근 흰 칸 안에 줄 여러 개 (사이에 옅은 선)</summary>
    public static Border Group(params UIElement?[] rows)
    {
        var s = new StackPanel();
        bool first = true;
        foreach (var r in rows)
        {
            if (r == null) continue;
            if (!first) s.Children.Add(new Border { Height = 1, Background = Palette.B(P.Border), Margin = new Thickness(16, 0, 0, 0) });
            s.Children.Add(Free(r));
            first = false;
        }
        return new Border { Child = s, Background = Palette.B(P.Tile), BorderBrush = Palette.B(P.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), ClipToBounds = true };
    }

    public static Border Divider(double margin = 0) => new() { Height = 1, Background = Palette.B(P.Border), Margin = new Thickness(0, margin, 0, margin) };

    public static Border Dot(Color color, double size = 8) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = Palette.B(color),
        VerticalAlignment = VerticalAlignment.Center,
    };

    // ------------------------------------------------------------ 버튼

    public static Clickable Press(UIElement? child, Action? onClick, Color? bg = null, Color? hover = null, double radius = 8, Thickness? padding = null)
    {
        var c = new Clickable
        {
            Child = child == null ? null : Free(child),
            Background = bg is { } b ? Palette.B(b) : Brushes.Transparent,
            Hover = Palette.B(hover ?? (bg is { } b2 ? Palette.Mix(b2, P.Fg, 0.06) : Palette.WithAlpha(P.Muted, 0.9))),
            Pressed = Palette.B(Palette.Mix(hover ?? bg ?? P.Muted, P.Fg, 0.1)),
            CornerRadius = new CornerRadius(radius),
            Padding = padding ?? new Thickness(0),
        };
        if (onClick != null) c.Click += onClick;
        return c;
    }

    /// <summary>아이콘만 있는 둥근 버튼 (size-9 / size-10)</summary>
    public static Clickable IconButton(string icon, Action onClick, string? tip = null, double size = 36, double iconSize = 18, Color? color = null, Color? bg = null, double radius = 12)
    {
        var c = Press(I(icon, iconSize, color ?? P.MutedFg).Center(), onClick, bg, radius: radius);
        c.Width = c.Height = size;
        if (tip != null) c.ToolTip = tip;
        return c;
    }

    /// <summary>글자 버튼. variant: default(진한 파랑) / pastel / outline / ghost / danger / dangerSoft / muted</summary>
    public static Clickable Button(string text, Action onClick, string variant = "default", string? icon = null, double height = 40, double fontSize = 14, double radius = 12)
    {
        var (bg, fg, border) = variant switch
        {
            "pastel" => ((Color?)P.Blue.Bg, P.Blue.Fg, (Color?)null),
            "outline" => (P.Tile, P.Fg, P.Border),
            "ghost" => (null, P.Fg, null),
            "danger" => (P.Destructive, Colors.White, null),
            "dangerSoft" => (Palette.WithAlpha(P.Destructive, 0.12), P.Destructive, null),
            "muted" => (P.Muted, P.Fg, null),
            _ => (P.Primary, P.PrimaryFg, null),
        };
        var label = Semi(text, fontSize, fg);
        UIElement content = icon == null ? label : Row(6, I(icon, fontSize + 2, fg), label);
        if (content is FrameworkElement fe) fe.Center();
        var c = Press(content, onClick, bg, radius: radius, padding: new Thickness(14, 0, 14, 0));
        c.Height = height;
        if (border is { } bc)
        {
            c.BorderBrush = Palette.B(bc);
            c.BorderThickness = new Thickness(1);
        }
        return c;
    }

    /// <summary>빨간 숫자 동그라미 (알림 수)</summary>
    public static Border Badge(int n) => new()
    {
        Background = Palette.B(P.Destructive),
        CornerRadius = new CornerRadius(8),
        MinWidth = 16,
        Height = 16,
        Padding = new Thickness(4, 0, 4, 0),
        Child = T(n > 99 ? "99+" : n.ToString(), 11, Colors.White, FontWeights.SemiBold).Center(),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>회색 칸 안의 세그먼트 (일간·주간·월간, 그룹 칩 등)</summary>
    public static Border Segmented<TV>(IEnumerable<(TV value, string label)> options, TV selected, Action<TV> onSelect, double height = 32, double fontSize = 14, bool fill = false)
    {
        var host = fill ? (Panel)new UniformGridEx() : new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (value, label) in options)
        {
            bool on = EqualityComparer<TV>.Default.Equals(value, selected);
            var c = Press(T(label, fontSize, on ? P.Fg : P.MutedFg, on ? FontWeights.SemiBold : FontWeights.Normal).Center(), () => onSelect(value),
                on ? P.Bg : null, on ? P.Bg : Palette.WithAlpha(P.Bg, 0.5), 8, new Thickness(12, 0, 12, 0));
            c.Height = height;
            if (on) c.Effect = Shadow(0.08, 3, 1);
            c.Margin = new Thickness(2, 0, 2, 0);
            host.Children.Add(c);
        }
        return Box(host, P.Muted, 12, new Thickness(2, 4, 2, 4));
    }

    /// <summary>켜기·끄기 스위치 (웹 Switch)</summary>
    public static Clickable Switch(bool on, Action<bool> onChange)
    {
        var knob = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Brushes.White, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Effect = Shadow(0.2, 3, 1) };
        var c = new Clickable
        {
            Width = 44,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(2),
            Background = Palette.B(on ? P.Primary : P.Border),
            Child = knob,
            VerticalAlignment = VerticalAlignment.Center,
        };
        c.Click += () =>
        {
            on = !on;
            knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            c.SetBackground(Palette.B(on ? P.Primary : P.Border));
            onChange(on);
        };
        return c;
    }

    /// <summary>
    /// 설정 줄: [아이콘] 제목 (설명) ……… 값 ›
    ///   onClick 이 없으면 누를 수 없는 줄, right 를 주면 값 대신 그 요소(스위치 등)
    /// </summary>
    public static FrameworkElement ListRow(string? icon, string title, string? sub = null, string? value = null, Action? onClick = null, UIElement? right = null, bool chevron = true, Color? titleColor = null, int badge = 0)
    {
        var texts = Col(2, Semi(title, 15, titleColor ?? P.Fg), sub == null ? null : Muted(sub, 12.5, wrap: true));
        var rights = new List<UIElement>();
        if (badge > 0) rights.Add(Badge(badge).M(8, 0, 0, 0));
        if (value != null) rights.Add(Muted(value, 14).M(8, 0, 0, 0));
        if (right != null) rights.Add(right);
        if (onClick != null && chevron && right == null) rights.Add(I("ChevronRight", 16, P.MutedFg).M(6, 0, 0, 0));
        UIElement? iconEl = icon == null ? null : Box(I(icon, 18, titleColor ?? P.MutedFg).Center(), P.Muted, 10).M(0, 0, 12, 0);
        if (iconEl is FrameworkElement ie) { ie.Width = 36; ie.Height = 36; ie.VerticalAlignment = VerticalAlignment.Center; }
        var line = Line(iconEl, texts, rights.ToArray());
        if (onClick == null) return Box(line, padding: new Thickness(16, 12, 16, 12));
        return Press(line, onClick, null, P.Muted, 0, new Thickness(16, 12, 16, 12));
    }

    // ------------------------------------------------------------ 입력

    public static TextBox Input(string placeholder = "", string text = "", bool multiline = false, int maxLength = 0)
    {
        var t = new TextBox { Tag = placeholder, Text = text, FontFamily = Font, FontSize = 14 };
        t.SetResourceReference(FrameworkElement.StyleProperty, "Input");
        if (maxLength > 0) t.MaxLength = maxLength;
        if (multiline)
        {
            t.AcceptsReturn = true;
            t.TextWrapping = TextWrapping.Wrap;
            t.MinHeight = 80;
            t.VerticalContentAlignment = VerticalAlignment.Top;
            t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        return t;
    }

    /// <summary>안내 글자가 있는 비밀번호 칸</summary>
    public static (Grid host, PasswordBox box) Password(string placeholder)
    {
        var box = new PasswordBox { FontFamily = Font, FontSize = 14 };
        box.SetResourceReference(FrameworkElement.StyleProperty, "InputPassword");
        var hint = Muted(placeholder, 14).M(13, 0, 0, 0);
        hint.IsHitTestVisible = false;
        box.PasswordChanged += (_, _) => hint.Visibility = box.Password.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        var g = new Grid();
        g.Children.Add(box);
        g.Children.Add(hint);
        return (g, box);
    }

    public static TextBlock Label(string text) => T(text, 14, P.Fg, FontWeights.Medium).M(0, 0, 0, 6);

    public static ScrollViewer Scroll(UIElement content, bool horizontal = false) => new()
    {
        Content = Free(content),
        VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        PanningMode = PanningMode.VerticalOnly,
        Focusable = false,
    };

    public static System.Windows.Media.Effects.DropShadowEffect Shadow(double opacity = 0.12, double blur = 30, double depth = 10) => new()
    {
        Color = Colors.Black,
        Opacity = P.IsDark ? Math.Min(1, opacity * 3) : opacity,
        BlurRadius = blur,
        ShadowDepth = depth,
        Direction = 270,
    };

    /// <summary>나타날 때: 투명 → 보임 + 옆에서 살짝 밀려 들어옴 (웹 PanelEnter)</summary>
    public static T Enter<T>(this T el, double from = 16, int ms = 240) where T : FrameworkElement
    {
        var tt = new TranslateTransform(from, 0);
        el.RenderTransform = tt;
        el.Opacity = 0;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        el.Loaded += (_, _) =>
        {
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
        };
        return el;
    }
}

/// <summary>자식들을 같은 너비로 한 줄에 (Segmented fill)</summary>
public class UniformGridEx : System.Windows.Controls.Primitives.UniformGrid
{
    public UniformGridEx() => Rows = 1;
}
