using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Widgets;

/// <summary>
/// 바탕화면 위젯 창 하나. 테두리·작업 표시줄 없음, 반투명 배경.
///   끌어서 이동 · 오른쪽 아래 모서리로 크기 조절 (위치 잠금이면 둘 다 막음)
///   오른쪽 클릭 = 메뉴 (새로 고침, 테마, 불투명도, 잠금, 닫기)
/// </summary>
public class WidgetWindow : Window
{
    public WidgetConfig Config { get; }
    readonly WidgetKind kind;
    readonly WidgetContent content;
    readonly Border frame = new() { CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 10, 14, 12) };
    readonly ContentControl body = new();
    readonly TextBlock title = new() { FontSize = 13, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock staleMark = new() { Text = " · 오프라인", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    readonly StackPanel tools = new() { Orientation = Orientation.Horizontal, Opacity = 0 };
    bool loading;
    Point? dragStart;

    public WidgetWindow(WidgetConfig config)
    {
        Config = config;
        kind = WidgetKinds.Of(config.Kind);
        content = kind.Create();
        content.Init(config);

        Title = kind.Title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        FontFamily = (FontFamily)FindResource("AppFont");
        MinWidth = 200;
        MinHeight = 140;
        Width = config.Width > 0 ? config.Width : kind.Width;
        Height = config.Height > 0 ? config.Height : kind.Height;
        if (!double.IsNaN(config.Left) && !double.IsNaN(config.Top) && IsOnScreen(config.Left, config.Top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = config.Left;
            Top = config.Top;
        }
        else
        {
            // 새 위젯: 화면 오른쪽 위부터 겹치지 않게
            var wa = SystemParameters.WorkArea;
            int n = WidgetManager.Count;
            Left = wa.Right - Width - 24 - (n / 3) * (Width + 16);
            Top = wa.Top + 24 + (n % 3) * 40;
        }

        // 머리글: 제목 + (마우스를 올리면) ‹ › ⟳ ⋯
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        if (kind.Pager)
        {
            tools.Children.Add(ToolButton("‹", "이전", () => Page(-1)));
            tools.Children.Add(ToolButton("›", "다음", () => Page(1)));
        }
        tools.Children.Add(ToolButton("⟳", "새로 고침", async () => await RefreshAsync()));
        tools.Children.Add(ToolButton("⋯", "메뉴", ShowMenu));
        DockPanel.SetDock(tools, Dock.Right);
        header.Children.Add(tools);
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(title);
        titleRow.Children.Add(staleMark);
        header.Children.Add(titleRow);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(body);
        frame.Child = root;
        Content = frame;

        MouseEnter += (_, _) => tools.Opacity = 1;
        MouseLeave += (_, _) => tools.Opacity = 0;
        // 눌러서 조금 움직이면 끌기 (그냥 누르면 날짜·할 일 클릭)
        MouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(this);
        MouseLeftButtonUp += (_, _) => dragStart = null;
        MouseMove += (_, e) =>
        {
            if (dragStart is not { } p0 || Config.Locked || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - p0.X) < 4 && Math.Abs(p.Y - p0.Y) < 4) return;
            dragStart = null;
            try { DragMove(); } catch (InvalidOperationException) { }
            SavePlacement();
        };
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            ShowMenu();
        };
        SizeChanged += (_, _) => SavePlacement();
        SourceInitialized += (_, _) => DesktopPin.Attach(this);
        ApplyLock();
        ApplyLook();
    }

    static bool IsOnScreen(double left, double top) =>
        left > SystemParameters.VirtualScreenLeft - 100 && top > SystemParameters.VirtualScreenTop - 20 &&
        left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60 &&
        top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40;

    Button ToolButton(string text, string tip, Action onClick)
    {
        var b = new Button
        {
            Content = text,
            ToolTip = tip,
            Width = 26,
            Height = 24,
            FontSize = 14,
            Padding = new Thickness(0),
            Style = (Style)FindResource("Ghost"),
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    void SavePlacement()
    {
        if (!IsLoaded) return;
        Config.Left = Left;
        Config.Top = Top;
        Config.Width = ActualWidth;
        Config.Height = ActualHeight;
        WidgetManager.ScheduleSave();
    }

    void ApplyLock() => ResizeMode = Config.Locked ? ResizeMode.NoResize : ResizeMode.CanResizeWithGrip;

    void ApplyLook()
    {
        var c = WidgetPalette.Of(Config.Theme);
        frame.Background = Palette.Alpha(c.Bg, Config.Opacity);
        // 거의 투명하면 글자가 배경화면 위에서도 보이게 옅은 그림자
        frame.Effect = Config.Opacity < 0.5 ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.6, Color = c == WidgetPalette.Dark ? Colors.Black : Colors.White } : null;
        frame.BorderBrush = Palette.Alpha(c.Text, Config.Opacity > 0.2 ? 0.06 : 0);
        frame.BorderThickness = new Thickness(1);
        title.Foreground = Palette.B(c.Text);
        staleMark.Foreground = Palette.B(c.Muted);
        foreach (var b in tools.Children.OfType<Button>()) b.Foreground = Palette.B(c.Muted);
        Render();
    }

    void Render()
    {
        var c = WidgetPalette.Of(Config.Theme);
        title.Text = content.Header is { Length: > 0 } h ? h : kind.Title;
        staleMark.Visibility = content.Stale ? Visibility.Visible : Visibility.Collapsed;
        try { body.Content = content.Build(c); }
        catch (Exception) { body.Content = null; }
    }

    public async Task RefreshAsync()
    {
        if (loading || !Session.IsSignedIn) return;
        loading = true;
        try
        {
            await content.LoadAsync();
            Render();
        }
        catch (ApiException) { }
        finally { loading = false; }
    }

    /// <summary>테마가 바뀌었을 때 (데이터는 그대로)</summary>
    public void Restyle() => ApplyLook();

    async void Page(int delta)
    {
        Config.Offset += delta;
        await RefreshAsync();
    }

    void ShowMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("새로 고침", async () => await RefreshAsync()));
        if (kind.Pager && Config.Offset != 0) menu.Items.Add(Item("오늘로", () => { Config.Offset = 0; _ = RefreshAsync(); }));
        menu.Items.Add(Item("앱 열기", () => App.Current.ShowMain()));
        menu.Items.Add(new Separator());

        var theme = new MenuItem { Header = "테마" };
        foreach (var (v, label) in new[] { ("auto", "앱과 같게"), ("light", "밝게"), ("dark", "어둡게") })
            theme.Items.Add(Item(label, () => { Config.Theme = v; WidgetManager.ScheduleSave(); ApplyLook(); }, Config.Theme == v));
        menu.Items.Add(theme);

        var opacity = new MenuItem { Header = "배경 불투명도" };
        foreach (var v in new[] { 1.0, 0.85, 0.7, 0.5, 0.3, 0.0 })
            opacity.Items.Add(Item($"{v * 100:0}%", () => { Config.Opacity = v; WidgetManager.ScheduleSave(); ApplyLook(); }, Math.Abs(Config.Opacity - v) < 0.01));
        menu.Items.Add(opacity);

        menu.Items.Add(Item("위치 잠금", () => { Config.Locked = !Config.Locked; ApplyLock(); WidgetManager.ScheduleSave(); }, Config.Locked));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("위젯 닫기", () => WidgetManager.Remove(this)));
        menu.PlacementTarget = this;
        menu.IsOpen = true;
    }

    static MenuItem Item(string header, Action onClick, bool isChecked = false)
    {
        var m = new MenuItem { Header = header, IsChecked = isChecked };
        m.Click += (_, _) => onClick();
        return m;
    }
}
