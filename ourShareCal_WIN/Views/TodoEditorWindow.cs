using System.Windows;
using System.Windows.Controls;
using ourShareCal_WIN.Core;

namespace ourShareCal_WIN.Views;

/// <summary>할 일 만들기 / 고치기 / 지우기 (하루 최대 개수 등은 서버가 검사)</summary>
public class TodoEditorWindow : Window
{
    readonly TodoItem? original;
    readonly DatePicker datePicker = new();
    readonly TextBox titleBox = new() { MaxLength = 100 };
    readonly TextBox memoBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 70, MaxLength = 1000 };
    readonly RadioButton flower = new() { Content = "✿ 꽃", GroupName = "icon", Margin = new Thickness(0, 0, 16, 0) };
    readonly RadioButton star = new() { Content = "★ 별", GroupName = "icon" };
    readonly TextBlock error = new();
    readonly Button save = new() { Content = "저장", Width = 80 };

    public TodoEditorWindow(TodoItem? t, string date)
    {
        original = t;
        Title = t == null ? "새 할 일" : "할 일 수정";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = (System.Windows.Media.FontFamily)FindResource("AppFont");
        error.Style = (Style)FindResource("Error");
        error.Visibility = Visibility.Collapsed;
        save.Style = (Style)FindResource("AccentButtonStyle");
        save.Click += OnSave;

        datePicker.SelectedDate = DateUtil.Parse(t?.Date ?? date);
        titleBox.Text = t?.Title ?? "";
        memoBox.Text = t?.Memo ?? "";
        (t?.Icon == "star" ? star : flower).IsChecked = true;

        var panel = new StackPanel { Margin = new Thickness(20, 8, 20, 16) };
        panel.Children.Add(Label("할 일"));
        panel.Children.Add(titleBox);
        panel.Children.Add(Label("날짜"));
        panel.Children.Add(datePicker);
        panel.Children.Add(Label("표시 모양"));
        var icons = new StackPanel { Orientation = Orientation.Horizontal };
        icons.Children.Add(flower);
        icons.Children.Add(star);
        panel.Children.Add(icons);
        panel.Children.Add(Label("메모"));
        panel.Children.Add(memoBox);
        error.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(error);

        var buttons = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        if (t != null)
        {
            var del = new Button { Content = "삭제", Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush") };
            del.Click += OnDelete;
            DockPanel.SetDock(del, Dock.Left);
            buttons.Children.Add(del);
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(new Button { Content = "취소", IsCancel = true, Width = 80, Margin = new Thickness(0, 0, 8, 0) });
        save.IsDefault = true;
        right.Children.Add(save);
        buttons.Children.Add(right);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => titleBox.Focus();
    }

    TextBlock Label(string text) => new() { Text = text, Style = (Style)FindResource("FieldLabel") };

    void ShowError(string? m)
    {
        error.Text = m ?? "";
        error.Visibility = m == null ? Visibility.Collapsed : Visibility.Visible;
    }

    async void OnSave(object sender, RoutedEventArgs e)
    {
        var title = titleBox.Text.Trim();
        if (title.Length == 0) { ShowError("할 일을 입력해 주세요."); return; }
        if (datePicker.SelectedDate is not { } d) { ShowError("날짜를 골라 주세요."); return; }
        var payload = new { date = DateUtil.Ymd(d), title, memo = memoBox.Text, icon = star.IsChecked == true ? "star" : "flower" };
        save.IsEnabled = false;
        try
        {
            if (original == null) await ApiClient.Instance.CreateTodo(payload);
            else await ApiClient.Instance.UpdateTodo(original.Id, payload);
            DialogResult = true;
        }
        catch (ApiException ex) { ShowError(ex.Message); }
        finally { save.IsEnabled = true; }
    }

    async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (original == null) return;
        if (MessageBox.Show(this, $"'{original.Title}' 할 일을 삭제할까요?", "할 일 삭제", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            await ApiClient.Instance.DeleteTodo(original.Id);
            DialogResult = true;
        }
        catch (ApiException ex) { ShowError(ex.Message); }
    }
}
