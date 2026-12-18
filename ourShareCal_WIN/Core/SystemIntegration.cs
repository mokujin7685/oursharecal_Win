using System.Diagnostics;
using Microsoft.Win32;
using Velopack;
using Velopack.Sources;

namespace ourShareCal_WIN.Core;

/// <summary>Windows 로그인 때 자동 실행 (HKCU\...\Run, 관리자 권한 불필요)</summary>
public static class AutoStart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppInfo.AppId) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(AppInfo.AppId, $"\"{Environment.ProcessPath}\" --background");
        else key.DeleteValue(AppInfo.AppId, false);
    }

    /// <summary>업데이트로 exe 경로가 바뀌어도 새 경로를 가리키게</summary>
    public static void RefreshPath()
    {
        if (IsEnabled) Set(true);
    }
}

public static class Shell
{
    public static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
    }
}

/// <summary>
/// 자동 업데이트 (Velopack)
///   피드: {서버}/app/windows/releases.win.json + *.nupkg (서버 routes/app.js 가 R2 의 windows/ 를 내려줌)
///   설치본(Setup.exe 로 설치)에서만 동작한다. 개발 중 실행(bin/Debug)은 IsInstalled = false.
/// </summary>
public static class Updater
{
    static UpdateManager? manager;
    static UpdateInfo? pending;

    static UpdateManager Manager => manager ??= new UpdateManager(new SimpleWebSource(ApiClient.Instance.UpdateFeedUrl));

    public static bool IsInstalled
    {
        get { try { return Manager.IsInstalled; } catch (Exception) { return false; } }
    }

    /// <summary>새 버전이 있으면 그 버전 (없거나 확인 실패면 null)</summary>
    public static async Task<string?> CheckAsync()
    {
        if (!IsInstalled) return null;
        try
        {
            pending = await Manager.CheckForUpdatesAsync();
            return pending?.TargetFullRelease.Version.ToString();
        }
        catch (Exception) { return null; }
    }

    /// <summary>내려받고 다시 시작해 적용</summary>
    public static async Task DownloadAndRestartAsync(Action<int>? progress = null)
    {
        if (pending == null) return;
        await Manager.DownloadUpdatesAsync(pending, p => progress?.Invoke(p));
        Manager.ApplyUpdatesAndRestart(pending.TargetFullRelease);
    }

    /// <summary>내려받아 두고 앱을 끌 때 적용</summary>
    public static async Task DownloadForExitAsync()
    {
        if (pending == null) return;
        await Manager.DownloadUpdatesAsync(pending);
        Manager.WaitExitThenApplyUpdates(pending.TargetFullRelease, silent: true, restart: false);
    }
}
