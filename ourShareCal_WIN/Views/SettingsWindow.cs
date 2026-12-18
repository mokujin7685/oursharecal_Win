using System.Windows;
using System.Windows.Controls;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;
using ourShareCal_WIN.Widgets;

namespace ourShareCal_WIN.Views;

/// <summary>설정: 화면 · Windows · 업데이트 · 계정 (계정 보안·그룹은 웹에서)</summary>
public class SettingsWindow : Window
{
    readonly StackPanel panel = new() { Margin = new Thickness(24, 8, 24, 24) };

    public SettingsWindow()
    {
        Title = "설정";
        Width = 460;
        Height = 700;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = (System.Windows.Media.FontFamily)FindResource("AppFont");
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Build();
    }

    AppSettings S => AppSettings.Current;

    void Build()
    {
        panel.Children.Clear();

        Section("화면");
        Combo("테마", [("system", "Windows 설정 따르기"), ("light", "밝게"), ("dark", "어둡게")], S.Theme, v =>
        {
            S.Theme = v;
            S.Save();
            ThemeManager.Apply();
            WidgetManager.RefreshAll();
        });
        Combo("한 주의 시작", [("sun", "일요일"), ("mon", "월요일")], Session.WeekStart, async v =>
        {
            S.WeekStart = v;
            S.Save();
            // 계정 설정이라 웹·휴대폰도 같이 바뀐다
            if (Session.User != null)
            {
                Session.User.Settings ??= new UserUiSettings();
                Session.User.Settings.WeekStart = v;
                try { await ApiClient.Instance.UpdateSettings(new { settings = new { weekStart = v } }); } catch (ApiException) { }
            }
            Session.NotifyDataChanged();
            WidgetManager.RefreshAll();
        });
        Check("음력 날짜 표시 (1일·15일)", S.ShowLunar, v => { S.ShowLunar = v; S.Save(); Session.NotifyDataChanged(); });

        Section("Windows");
        Check("Windows 시작 때 자동 실행 (트레이·위젯만)", AutoStart.IsEnabled, AutoStart.Set);
        Check("실행할 때 창을 열지 않기", S.StartMinimized, v => { S.StartMinimized = v; S.Save(); });
        Check("창을 닫으면 트레이로 (계속 실행)", S.CloseToTray, v => { S.CloseToTray = v; S.Save(); });
        Check("새 알림을 Windows 알림으로 보기", S.NotifyToast, v => { S.NotifyToast = v; S.Save(); });

        Section("업데이트");
        Check("새 버전을 자동으로 확인", S.AutoUpdate, v => { S.AutoUpdate = v; S.Save(); });
        var ver = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var check = new Button { Content = "업데이트 확인" };
        check.Click += async (_, _) => await App.Current.CheckUpdateAsync(true);
        DockPanel.SetDock(check, Dock.Right);
        ver.Children.Add(check);
        ver.Children.Add(new TextBlock { Text = $"현재 버전 {AppInfo.Version}{(Updater.IsInstalled ? "" : " (개발 실행)")}", VerticalAlignment = VerticalAlignment.Center, Foreground = (System.Windows.Media.Brush)FindResource("TextBrush") });
        panel.Children.Add(ver);

        Section("계정");
        panel.Children.Add(new TextBlock { Text = $"{Session.User?.Name}  ·  {Session.User?.Email}", Foreground = (System.Windows.Media.Brush)FindResource("TextBrush") });
        var web = new Button { Content = "계정·보안·그룹 관리 (웹에서 열기)", Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        web.Click += (_, _) => Shell.Open($"{ApiClient.WebUrl}/settings");
        panel.Children.Add(web);
        var logout = new Button { Content = "로그아웃", Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch, Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush") };
        logout.Click += async (_, _) =>
        {
            if (MessageBox.Show(this, "로그아웃할까요? 위젯도 함께 닫힙니다.", "로그아웃", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Close();
            await App.Current.LogoutAsync();
        };
        panel.Children.Add(logout);
    }

    void Section(string title) => panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 18, 0, 6), Foreground = (System.Windows.Media.Brush)FindResource("TextBrush") });

    void Check(string label, bool value, Action<bool> onChange)
    {
        var cb = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 2, 0, 2) };
        cb.Click += (_, _) => onChange(cb.IsChecked == true);
        panel.Children.Add(cb);
    }

    void Combo(string label, (string value, string label)[] options, string value, Action<string> onChange)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
        var combo = new ComboBox { Width = 180 };
        foreach (var o in options) combo.Items.Add(o.label);
        combo.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => o.value == value));
        combo.SelectionChanged += (_, _) => onChange(options[combo.SelectedIndex].value);
        DockPanel.SetDock(combo, Dock.Right);
        row.Children.Add(combo);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = (System.Windows.Media.Brush)FindResource("TextBrush") });
        panel.Children.Add(row);
    }
}
