using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>일정·할 일 검색 (제목·장소·메모). 결과를 누르면 그날로 이동</summary>
public class SearchWindow : Window
{
    readonly TextBox query = new() { Margin = new Thickness(0, 0, 8, 0) };
    readonly ComboBox type = new() { Width = 90 };
    readonly StackPanel results = new();
    readonly Button more = new() { Content = "더 보기", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    string? cursor;

    public event Action<string>? Picked;

    public SearchWindow()
    {
        Title = "검색";
        Width = 460;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = (System.Windows.Media.FontFamily)FindResource("AppFont");
        type.Items.Add("일정");
        type.Items.Add("할 일");
        type.SelectedIndex = 0;

        var top = new DockPanel { Margin = new Thickness(16, 16, 16, 8) };
        var go = new Button { Content = "찾기", IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        go.Click += async (_, _) => await Run(reset: true);
        DockPanel.SetDock(type, Dock.Right);
        DockPanel.SetDock(go, Dock.Right);
        top.Children.Add(go);
        top.Children.Add(type);
        top.Children.Add(query);
        more.Click += async (_, _) => await Run(reset: false);

        var list = new StackPanel { Margin = new Thickness(16, 0, 16, 16) };
        list.Children.Add(results);
        list.Children.Add(more);
        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
        Loaded += (_, _) => query.Focus();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    async Task Run(bool reset)
    {
        var q = query.Text.Trim();
        if (q.Length == 0) return;
        if (reset)
        {
            cursor = null;
            results.Children.Clear();
        }
        var kind = type.SelectedIndex == 1 ? "todo" : "event";
        SearchResult r;
        try { r = await ApiClient.Instance.Search(q, kind, cursor); }
        catch (ApiException ex)
        {
            results.Children.Add(new TextBlock { Text = ex.Message, Style = (Style)FindResource("Error") });
            return;
        }
        var p = ThemeManager.Current;
        foreach (var item in r.Items)
        {
            string title = Str(item, "title") ?? "";
            string? date = kind == "todo" ? Str(item, "date") : Str(item, "startDate");
            string sub = kind == "todo"
                ? $"{(date != null ? DateUtil.Korean(date) : "")}{(item.TryGetProperty("done", out var d) && d.ValueKind == JsonValueKind.True ? " · 완료" : "")}"
                : $"{(date != null ? DateUtil.Korean(date) : "날짜 없음")} · {Str(item, "groupName")}{(Str(item, "location") is { Length: > 0 } loc ? " · " + loc : "")}";
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = Palette.B(p.Text), TextTrimming = TextTrimming.CharacterEllipsis });
            box.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = Palette.B(p.Sub) });
            var btn = new Button { Style = (Style)FindResource("RowButton"), Content = box, IsEnabled = date != null };
            btn.Click += (_, _) => { if (date != null) Picked?.Invoke(date); };
            results.Children.Add(btn);
        }
        if (reset && r.Items.Count == 0) results.Children.Add(new TextBlock { Text = "찾은 결과가 없습니다.", Foreground = Palette.B(p.Faint), Margin = new Thickness(4) });
        cursor = r.NextCursor;
        more.Visibility = cursor != null ? Visibility.Visible : Visibility.Collapsed;
    }

    static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
