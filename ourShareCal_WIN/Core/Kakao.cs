using System.Windows;
using Microsoft.Web.WebView2.Wpf;

namespace ourShareCal_WIN.Core;

/// <summary>
/// 카카오 로그인·연결 (웹 kakaoAuth.native.js 와 같은 흐름):
///   WebView2 창에서 /auth/kakao/start?platform=app 을 열고, 서버가 sharedcalendar://kakao?… 로 돌려보내면 그 값을 돌려준다.
/// </summary>
public static class Kakao
{
    public const string ReturnUrl = "sharedcalendar://kakao";
    public static string StartUrl => $"{ApiClient.Instance.BaseUrl}/auth/kakao/start?platform=app";

    public static async Task<bool> EnabledAsync()
    {
        try { return (await ApiClient.Instance.GetJ("/auth/kakao/enabled")).GetProperty("enabled").GetBoolean(); }
        catch (Exception) { return false; }
    }

    /// <summary>→ { kakao_ticket | kakao | kakao_error } 또는 닫았으면 null</summary>
    public static Task<Dictionary<string, string>?> OpenAsync(string url, Window? owner)
    {
        var tcs = new TaskCompletionSource<Dictionary<string, string>?>();
        var web = new WebView2();
        var win = new Window
        {
            Title = "카카오 로그인",
            Width = 480,
            Height = 720,
            Owner = owner,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Content = web,
        };
        win.Closed += (_, _) => tcs.TrySetResult(null);
        web.NavigationStarting += (_, e) =>
        {
            if (!e.Uri.StartsWith(ReturnUrl, StringComparison.OrdinalIgnoreCase)) return;
            e.Cancel = true;
            var q = e.Uri.Contains('?') ? e.Uri[(e.Uri.IndexOf('?') + 1)..] : "";
            var dict = q.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(kv => kv.Split('=', 2))
                .ToDictionary(kv => Uri.UnescapeDataString(kv[0]), kv => kv.Length > 1 ? Uri.UnescapeDataString(kv[1].Replace('+', ' ')) : "");
            tcs.TrySetResult(dict);
            win.Close();
        };
        win.Loaded += async (_, _) =>
        {
            try
            {
                var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, Path.Combine(AppInfo.DataDir, "webview"));
                await web.EnsureCoreWebView2Async(env);
                web.CoreWebView2.Navigate(url);
            }
            catch (Exception)
            {
                MessageBox.Show(win, "WebView2 런타임이 없어 카카오 로그인을 열 수 없습니다.\nMicrosoft Edge WebView2 런타임을 설치해 주세요.", "카카오 로그인");
                win.Close();
            }
        };
        win.Show();
        return tcs.Task;
    }

    public static string? Message(Dictionary<string, string>? p)
    {
        if (p == null) return null;
        if (p.GetValueOrDefault("kakao") == "pending") return "가입 신청이 접수되었습니다.\n관리자가 승인하면 카카오로 로그인할 수 있습니다.";
        if (p.GetValueOrDefault("kakao") == "linked") return "카카오 계정을 연결했습니다. 이제 카카오로도 로그인할 수 있습니다.";
        return p.GetValueOrDefault("kakao_error") switch
        {
            null or "" => null,
            "cancelled" => "카카오 로그인을 취소했습니다.",
            "rejected" => "가입이 승인되지 않은 계정입니다. 관리자에게 문의해 주세요.",
            "linked_other" => "이 카카오 계정은 이미 다른 회원에게 연결되어 있습니다.",
            "disabled" => "카카오 로그인이 아직 설정되지 않았습니다.",
            "expired" => "카카오 로그인 시간이 지났습니다. 다시 시도해 주세요.",
            _ => "카카오 로그인에 실패했습니다. 다시 시도해 주세요.",
        };
    }
}
