using System.Windows;
using System.Windows.Threading;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Widgets;

/// <summary>
/// 바탕화면 위젯 목록 관리. 설정(AppSettings.Widgets)에 저장해 다음 실행 때 그대로 띄운다.
///   새로 고침: 일정이 바뀔 때(Session.DataChanged) · 15분마다 · 날짜가 바뀔 때
/// </summary>
public static class WidgetManager
{
    static readonly List<WidgetWindow> windows = [];
    static readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    static readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromMinutes(15) };
    static readonly DispatcherTimer dayTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    static string day = DateUtil.Today;
    static bool hidden;
    static bool wired;

    public static int Count => windows.Count;

    static void Wire()
    {
        if (wired) return;
        wired = true;
        saveTimer.Tick += (_, _) =>
        {
            saveTimer.Stop();
            SaveAll();
        };
        refreshTimer.Tick += (_, _) => RefreshAll();
        dayTimer.Tick += (_, _) =>
        {
            if (day == DateUtil.Today) return;
            day = DateUtil.Today;
            RefreshAll();
        };
        Session.DataChanged += RefreshAll;
        ThemeManager.Changed += () => windows.ForEach(w => w.Restyle());
        refreshTimer.Start();
        dayTimer.Start();
    }

    public static void RestoreAll()
    {
        Wire();
        if (windows.Count > 0) return;
        foreach (var cfg in AppSettings.Current.Widgets.ToList()) Open(cfg);
    }

    public static void Add(string kind)
    {
        Wire();
        var cfg = new WidgetConfig { Kind = kind };
        AppSettings.Current.Widgets.Add(cfg);
        var w = Open(cfg);
        AppSettings.Current.Save();
        if (hidden) ToggleAll();
        w.Dispatcher.BeginInvoke(() => w.Topmost = false, DispatcherPriority.Background);
    }

    static WidgetWindow Open(WidgetConfig cfg)
    {
        var w = new WidgetWindow(cfg);
        windows.Add(w);
        w.Show();
        _ = w.RefreshAsync();
        return w;
    }

    public static void Remove(WidgetWindow w)
    {
        windows.Remove(w);
        AppSettings.Current.Widgets.Remove(w.Config);
        w.Close();
        AppSettings.Current.Save();
    }

    /// <summary>모두 닫기. keepConfig 면 설정은 남겨 다음 로그인 때 다시 띄운다.</summary>
    public static void CloseAll(bool keepConfig)
    {
        SaveAll();
        foreach (var w in windows.ToList()) w.Close();
        windows.Clear();
        if (!keepConfig)
        {
            AppSettings.Current.Widgets.Clear();
            AppSettings.Current.Save();
        }
    }

    public static void ToggleAll()
    {
        hidden = !hidden;
        foreach (var w in windows)
        {
            if (hidden) w.Hide();
            else w.Show();
        }
    }

    public static void RefreshAll()
    {
        foreach (var w in windows) _ = w.RefreshAsync();
    }

    public static void ScheduleSave()
    {
        saveTimer.Stop();
        saveTimer.Start();
    }

    public static void SaveAll() => AppSettings.Current.Save();
}
