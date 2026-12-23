using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ourShareCal_WIN.Core;

public static class AppInfo
{
    public const string AppId = "OurShareCal";
    public const string DisplayName = "우리 공유 캘린더";
    /// <summary>화면에 보이는 버전 = 웹과 같은 1.YY.MM.DD (패키지 버전 1.YY.MMDDNN 에서 같은 날 배포 번호 NN 을 뺀 것)</summary>
    public static string Version { get; } = Display(
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "1.0.0");

    /// <summary>"1.26.121901" → "1.26.12.19". 그 형식이 아니면 그대로</summary>
    public static string Display(string? v)
    {
        var p = (v ?? "").Split('.');
        return p.Length == 3 && p[2].Length == 6 && p[2].All(char.IsDigit) ? $"{p[0]}.{p[1]}.{p[2][..2]}.{p[2][2..4]}" : v ?? "";
    }

    /// <summary>%LocalAppData%\OurShareCal\data (Velopack 이 설치 폴더를 바꿔도 남는 곳)</summary>
    public static string DataDir { get; } = Directory.CreateDirectory(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppId, "data")).FullName;
}

/// <summary>로그인 토큰: DPAPI(현재 Windows 사용자)로 암호화해 저장</summary>
public static class TokenStore
{
    static readonly string FilePath = Path.Combine(AppInfo.DataDir, "session.bin");
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("OurShareCal.session.v1");

    public static void Save(string token)
    {
        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(FilePath, data);
    }

    public static string? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception) { return null; }
    }

    public static void Clear()
    {
        try { File.Delete(FilePath); } catch (IOException) { }
    }
}

public class WidgetConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>WidgetKinds 의 이름</summary>
    public string Kind { get; set; } = "Today";
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; }
    public double Height { get; set; }
    /// <summary>배경 불투명도 0~1</summary>
    public double Opacity { get; set; } = 0.85;
    /// <summary>'auto' | 'light' | 'dark'</summary>
    public string Theme { get; set; } = "auto";
    public bool Locked { get; set; }
    /// <summary>주·달 위젯이 보고 있는 칸 (이번 주·달 기준 몇 칸 뒤). 저장하지 않고 실행할 때마다 0</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int Offset { get; set; }
}

/// <summary>이 PC 에만 저장하는 설정 (%LocalAppData%\OurShareCal\data\settings.json)</summary>
public class AppSettings
{
    static readonly string FilePath = Path.Combine(AppInfo.DataDir, "settings.json");
    public static AppSettings Current { get; private set; } = Load();

    public string? LastEmail { get; set; }
    /// <summary>'system' | 'light' | 'dark'</summary>
    public string Theme { get; set; } = "system";
    public string WeekStart { get; set; } = "sun";
    public bool ShowLunar { get; set; } = true;
    public bool StartMinimized { get; set; }
    /// <summary>"Windows 시작할 때 실행할까요?" 를 이미 물어봤나 (한 번만 묻는다)</summary>
    public bool AutoStartAsked { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool NotifyToast { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;
    public List<long> HiddenGroupIds { get; set; } = [];
    public List<WidgetConfig> Widgets { get; set; } = [];
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }
    // 웹 display.js (이 PC 에만)
    public double PanelWidth { get; set; } = 420;
    public bool PanelCollapsed { get; set; }
    /// <summary>'left' | 'right'</summary>
    public string PanelSide { get; set; } = "right";
    public string PanelTab { get; set; } = "summary";
    public double ChatFont { get; set; } = 15;
    public bool GreetingHeader { get; set; } = true;
    public string SummaryRange { get; set; } = "day";
    public bool AutoLogin { get; set; } = true;
    /// <summary>'오늘 하루 보지 않기' 누른 날</summary>
    public string? TodayToastHiddenOn { get; set; }

    static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json.Pretty) ?? new();
        }
        catch (Exception) { }
        return new();
    }

    public void Save()
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json.Pretty));
            File.Move(tmp, FilePath, true);
        }
        catch (IOException) { }
    }
}

/// <summary>마지막으로 받은 응답 (네트워크가 끊겨도 위젯·달력이 보이도록)</summary>
public static class DataCache
{
    static readonly string Dir = Directory.CreateDirectory(Path.Combine(AppInfo.DataDir, "cache")).FullName;
    static string PathOf(string key) => Path.Combine(Dir, string.Concat(key.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_')) + ".json");

    public static void Put<T>(string key, T value)
    {
        try { File.WriteAllText(PathOf(key), JsonSerializer.Serialize(value, Json.Options)); } catch (IOException) { }
    }

    public static T? Get<T>(string key)
    {
        try { return File.Exists(PathOf(key)) ? JsonSerializer.Deserialize<T>(File.ReadAllText(PathOf(key)), Json.Options) : default; }
        catch (Exception) { return default; }
    }

    public static void Clear()
    {
        foreach (var f in Directory.EnumerateFiles(Dir)) try { File.Delete(f); } catch (IOException) { }
    }
}
