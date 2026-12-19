using System.Windows;
using System.Windows.Threading;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;
using ourShareCal_WIN.Views;
using ourShareCal_WIN.Widgets;
using WinForms = System.Windows.Forms;

namespace ourShareCal_WIN;

public partial class App : Application
{
    /// <summary>Windows 시작 때 자동 실행(--background): 창 없이 트레이·위젯만</summary>
    public bool StartInBackground { get; init; }

    public static new App Current => (App)Application.Current;

    WinForms.NotifyIcon? tray;
    MainWindow? main;
    LoginWindow? login;
    readonly DispatcherTimer pollTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    int lastUnread = -1;
    bool updateAsked;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            try { File.AppendAllText(Path.Combine(AppInfo.DataDir, "error.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex.Exception}" + Environment.NewLine + Environment.NewLine); } catch (IOException) { }
            MessageBox.Show(ex.Exception.Message, AppInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };

        ThemeManager.Apply();
        ThemeManager.Watch();
        AutoStart.RefreshPath();
        CreateTray();

        ApiClient.Instance.Unauthorized += () => Dispatcher.BeginInvoke(OnSessionExpired);
        Session.AuthChanged += () => Dispatcher.BeginInvoke(UpdateTrayMenu);
        Session.AuthChanged += () => Dispatcher.BeginInvoke(() =>
        {
            if (Session.IsSignedIn) { if (!chatStarted) { chatStarted = true; ChatStore.Start(); } }
            else { chatStarted = false; ChatStore.Stop(); }
        });
        ChatStore.Event += OnChatEvent;

        if (await Session.TryRestoreAsync())
        {
            WidgetManager.RestoreAll();
            if (!StartInBackground && !AppSettings.Current.StartMinimized) ShowMain();
        }
        else
        {
            ShowLogin();
        }

        pollTimer.Tick += async (_, _) => await PollNotificationsAsync();
        pollTimer.Start();
        updateTimer.Tick += async (_, _) => await CheckUpdateAsync(false);
        updateTimer.Start();
        _ = Task.Delay(TimeSpan.FromSeconds(15)).ContinueWith(_ => Dispatcher.BeginInvoke(async () => await CheckUpdateAsync(false)));
    }

    // ---------------------------------------------------------------- 창

    public void ShowMain(string? date = null)
    {
        if (!Session.IsSignedIn)
        {
            ShowLogin();
            return;
        }
        if (main == null)
        {
            main = new MainWindow();
            main.Closed += (_, _) => main = null;
        }
        main.Show();
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        main.Activate();
        if (date != null) main.GoTo(date);
    }

    public void ShowLogin()
    {
        if (login != null)
        {
            login.Activate();
            return;
        }
        login = new LoginWindow();
        login.Closed += (_, _) =>
        {
            var ok = login.Succeeded;
            login = null;
            if (ok)
            {
                WidgetManager.RestoreAll();
                ShowMain();
            }
            else if (!Session.IsSignedIn && main == null) ExitApp();
        };
        login.Show();
        login.Activate();
    }

    public async Task LogoutAsync()
    {
        WidgetManager.CloseAll(keepConfig: true);
        main?.ForceClose();
        main = null;
        lastUnread = -1;
        await Session.LogoutAsync();
        ShowLogin();
    }

    async void OnSessionExpired()
    {
        if (!Session.IsSignedIn) return;
        WidgetManager.CloseAll(keepConfig: true);
        main?.ForceClose();
        main = null;
        await Session.LogoutAsync(callServer: false);
        MessageBox.Show("로그인이 만료되었습니다. 다시 로그인해 주세요.", AppInfo.DisplayName);
        ShowLogin();
    }

    public void ExitApp()
    {
        WidgetManager.SaveAll();
        AppSettings.Current.Save();
        if (tray != null)
        {
            tray.Visible = false;
            tray.Dispose();
        }
        Shutdown();
    }

    // ---------------------------------------------------------------- 트레이

    void CreateTray()
    {
        var iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))!.Stream;
        tray = new WinForms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(iconStream),
            Text = AppInfo.DisplayName,
            Visible = true,
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) ShowMain();
        };
        tray.BalloonTipClicked += (_, _) => ShowMain();
        UpdateTrayMenu();
    }

    void UpdateTrayMenu()
    {
        if (tray == null) return;
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("열기", null, (_, _) => ShowMain());
        if (Session.IsSignedIn)
        {
            var add = new WinForms.ToolStripMenuItem("위젯 추가");
            foreach (var kind in WidgetKinds.All)
                add.DropDownItems.Add(kind.Title, null, (_, _) => WidgetManager.Add(kind.Name));
            menu.Items.Add(add);
            menu.Items.Add("위젯 모두 보이기/숨기기", null, (_, _) => WidgetManager.ToggleAll());
            menu.Items.Add("새로 고침", null, (_, _) => Session.NotifyDataChanged());
        }
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("업데이트 확인", null, async (_, _) => await CheckUpdateAsync(true));
        menu.Items.Add("종료", null, (_, _) => ExitApp());
        var old = tray.ContextMenuStrip;
        tray.ContextMenuStrip = menu;
        old?.Dispose();
    }

    bool chatStarted;

    /// <summary>보고 있지 않은 대화방의 새 메시지 → 알림</summary>
    void OnChatEvent(ChatEvent e)
    {
        if (e.Type != "message" || e.Message == null || e.Message.SenderId == Session.User?.Id) return;
        var watching = ChatStore.ActiveRoomId == e.RoomId && main is { IsActive: true };
        if (watching) return;
        var room = ChatStore.Rooms.FirstOrDefault(r => r.Id == e.RoomId);
        var preview = Session.S.PushPreview == false ? "새 메시지" : ChatStore.PreviewOf(e.Message);
        Toast(room is { IsGroup: true } ? $"{room.Name} · {e.Message.SenderName}" : e.Message.SenderName ?? "대화", preview);
    }

    public void Toast(string title, string text)
    {
        if (tray == null || !AppSettings.Current.NotifyToast) return;
        tray.ShowBalloonTip(5000, title, text, WinForms.ToolTipIcon.None);
    }

    // ---------------------------------------------------------------- 알림 확인

    async Task PollNotificationsAsync()
    {
        if (!Session.IsSignedIn) return;
        try
        {
            var s = await ApiClient.Instance.NotificationSummary();
            int count = s.Unread + s.Invitations;
            if (lastUnread >= 0 && count > lastUnread)
            {
                var list = await ApiClient.Instance.Notifications();
                var latest = list.Notifications.FirstOrDefault(n => n.IsUnread);
                if (latest != null) Toast(latest.Title, latest.Body ?? "");
                else if (list.Invitations.FirstOrDefault() is { } inv) Toast("그룹 초대", $"{inv.InviterName}님이 '{inv.GroupName}' 그룹에 초대했습니다.");
                // 다른 사람이 일정을 바꿨을 수 있다
                Session.NotifyDataChanged();
            }
            lastUnread = count;
            main?.SetUnread(count);
        }
        catch (ApiException) { }
    }

    // ---------------------------------------------------------------- 업데이트

    public async Task CheckUpdateAsync(bool manual)
    {
        if (!Updater.IsInstalled)
        {
            if (manual) MessageBox.Show("설치된 앱에서만 업데이트를 확인할 수 있습니다.\n(개발 중 실행)", AppInfo.DisplayName);
            return;
        }
        if (!manual && (!AppSettings.Current.AutoUpdate || updateAsked)) return;
        var version = await Updater.CheckAsync();
        if (version == null)
        {
            if (manual) MessageBox.Show($"최신 버전입니다. ({AppInfo.Version})", AppInfo.DisplayName);
            return;
        }
        updateAsked = true;
        var r = MessageBox.Show($"새 버전 {AppInfo.Display(version?.ToString())} 이(가) 나왔습니다. (지금 {AppInfo.Version})\n\n지금 업데이트하고 다시 시작할까요?\n'아니요'를 누르면 앱을 끌 때 적용됩니다.",
            "앱 업데이트", MessageBoxButton.YesNo, MessageBoxImage.Information);
        try
        {
            if (r == MessageBoxResult.Yes)
            {
                WidgetManager.SaveAll();
                AppSettings.Current.Save();
                await Updater.DownloadAndRestartAsync();
            }
            else await Updater.DownloadForExitAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"업데이트를 내려받지 못했습니다.\n{ex.Message}", AppInfo.DisplayName);
        }
    }
}
