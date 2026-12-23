using System.Text.Json;
using System.Windows;

namespace ourShareCal_WIN.Core;

/// <summary>로그인 상태와 앱 전체가 같이 쓰는 데이터(그룹·시간대). 바뀌면 Changed 로 알린다.</summary>
public static class Session
{
    static ApiClient Api => ApiClient.Instance;

    public static User? User { get; private set; }
    public static List<Group> Groups { get; private set; } = [];
    public static List<Shift> Shifts { get; private set; } = [];
    public static bool IsSignedIn => User != null;

    /// <summary>일정·할 일이 바뀜 (달력·위젯 다시 그리기)</summary>
    public static event Action? DataChanged;
    /// <summary>로그인 / 로그아웃</summary>
    public static event Action? AuthChanged;

    public static string WeekStart => User?.Settings?.WeekStart ?? AppSettings.Current.WeekStart;
    public static UserUiSettings S => User?.Settings ??= new UserUiSettings();
    public static string BarStyle => S.BarStyle ?? "line";
    public static bool BarTime => S.BarTime ?? false;
    public static string TodoIcon => S.TodoIcon ?? "flower";
    public static int LunarEvery => S.LunarEvery ?? 0;
    public static List<string> ColorPresets => S.ColorPresets ?? [];

    /// <summary>이 기기(Windows 앱)를 가리키는 calendarBgBy 키</summary>
    public const string BgDevice = "pc";
    /// <summary>이 PC 에 보일 달력 배경 (기기별 배경 → 없으면 공통). 없으면 null</summary>
    public static CalendarBg? Background
    {
        get
        {
            if (S.CalendarBgBy != null && S.CalendarBgBy.TryGetValue(BgDevice, out var own))
            {
                if (own.ValueKind == System.Text.Json.JsonValueKind.False) return null;
                if (own.ValueKind == System.Text.Json.JsonValueKind.Object) return own.Deserialize<CalendarBg>(Json.Options);
            }
            return S.CalendarBg;
        }
    }
    /// <summary>이 PC 만 따로 고른 배경이 있나 (false 로 '이 PC 만 없음' 포함)</summary>
    public static bool BgIsOwn => S.CalendarBgBy?.ContainsKey(BgDevice) == true;

    /// <summary>설정 바꾸기: 바로 반영하고 서버(PUT /auth/me/settings)에 저장</summary>
    public static async Task SaveSettingsAsync(Action<UserUiSettings> change, double? fontScale = null)
    {
        change(S);
        if (fontScale != null && User != null) User.FontScale = fontScale;
        DataCache.Put("me", User);
        SettingsChanged?.Invoke();
        try
        {
            // 비어 있는 값(null)은 보내지 않는다 (서버가 잘못된 값으로 보고 저장 전체를 거절했다).
            // 달력 배경은 다른 기기에서 바꿨을 수 있어 여기서는 보내지 않는다 (SaveSettingsPatchAsync 로만)
            var settings = System.Text.Json.JsonSerializer.SerializeToNode(S, Json.Options)!.AsObject();
            foreach (var k in settings.Where(kv => kv.Value == null).Select(kv => kv.Key).ToList()) settings.Remove(k);
            settings.Remove("calendarBg");
            settings.Remove("calendarBgBy");
            var r = await Api.PutJ("/auth/me/settings", fontScale != null ? new { fontScale, settings } : new { settings });
            if (r.ValueKind == System.Text.Json.JsonValueKind.Object && r.TryGetProperty("user", out var u))
            {
                var nu = System.Text.Json.JsonSerializer.Deserialize<User>(u.GetRawText(), Json.Options);
                if (nu != null) { User = nu; DataCache.Put("me", User); }
            }
        }
        catch (ApiException) { }
    }

    /// <summary>
    /// 설정 몇 개만 서버에 보낸다 (null 도 그대로 = 기본값으로). 성공하면 서버 값으로 맞추고 SettingsChanged.
    /// 실패하면 ApiException 을 던진다 (화면에서 알림)
    /// </summary>
    public static async Task SaveSettingsPatchAsync(Dictionary<string, object?> patch)
    {
        var r = await Api.PutJ("/auth/me/settings", new { settings = patch });
        if (r.ValueKind == System.Text.Json.JsonValueKind.Object && r.TryGetProperty("settings", out var st) && User != null)
        {
            var ns = st.Deserialize<UserUiSettings>(Json.Options);
            if (ns != null) { User.Settings = ns; DataCache.Put("me", User); }
        }
        SettingsChanged?.Invoke();
    }

    /// <summary>표시 설정(주 시작·막대 모양 등)이 바뀜</summary>
    public static event Action? SettingsChanged;
    public static void NotifySettingsChanged() => SettingsChanged?.Invoke();

    public static async Task RefreshMeAsync()
    {
        try { User = (await Api.Me()).User; DataCache.Put("me", User); AuthChanged?.Invoke(); } catch (ApiException) { }
    }

    public static void NotifyDataChanged() => Application.Current?.Dispatcher.BeginInvoke(() => DataChanged?.Invoke());

    /// <summary>저장된 토큰으로 자동 로그인. 실패(만료)하면 false</summary>
    public static async Task<bool> TryRestoreAsync()
    {
        var token = TokenStore.Load();
        if (token == null) return false;
        Api.Token = token;
        try
        {
            var me = await Api.Me();
            User = me.User;
            DataCache.Put("me", User);
        }
        catch (ApiException e) when (e.Status == 0)
        {
            // 오프라인: 마지막 사용자 정보로 시작 (캐시로 보여 줌)
            User = DataCache.Get<User>("me");
            if (User == null) return false;
        }
        catch (ApiException)
        {
            Api.Token = null;
            TokenStore.Clear();
            return false;
        }
        await RefreshMetaAsync();
        AuthChanged?.Invoke();
        return true;
    }

    public static async Task CompleteLoginAsync(LoginResult r)
    {
        if (r.Token == null || r.User == null) throw new ApiException(0, "ERROR", "로그인 응답이 올바르지 않습니다.");
        Api.Token = r.Token;
        if (AppSettings.Current.AutoLogin) TokenStore.Save(r.Token); else TokenStore.Clear();
        User = r.User;
        DataCache.Put("me", User);
        await RefreshMetaAsync();
        AuthChanged?.Invoke();
    }

    public static async Task LogoutAsync(bool callServer = true)
    {
        if (callServer) try { await Api.Logout(); } catch (ApiException) { }
        Api.Token = null;
        TokenStore.Clear();
        DataCache.Clear();
        User = null;
        Groups = [];
        Shifts = [];
        AuthChanged?.Invoke();
    }

    public static async Task RefreshMetaAsync()
    {
        try
        {
            Groups = await Api.Groups();
            DataCache.Put("groups", Groups);
        }
        catch (ApiException) { Groups = DataCache.Get<List<Group>>("groups") ?? []; }
        try { Shifts = await Api.Shifts(); } catch (ApiException) { }
    }

    public static Group? GroupOf(long id) => Groups.FirstOrDefault(g => g.Id == id);

    /// <summary>기간의 일정. 실패하면 마지막으로 받은 값(stale = true)</summary>
    public static async Task<(List<CalEvent> events, bool stale)> LoadEventsAsync(string from, string to, string cacheKey)
    {
        try
        {
            var events = await Api.Events(from, to);
            DataCache.Put(cacheKey, events);
            return (events, false);
        }
        catch (ApiException e) when (e.Status != 401)
        {
            return (DataCache.Get<List<CalEvent>>(cacheKey) ?? [], true);
        }
    }

    public static async Task<(List<TodoItem> todos, bool stale)> LoadTodosAsync(string from, string to, string cacheKey)
    {
        try
        {
            var todos = await Api.Todos(from, to);
            DataCache.Put(cacheKey, todos);
            return (todos, false);
        }
        catch (ApiException e) when (e.Status != 401)
        {
            return (DataCache.Get<List<TodoItem>>(cacheKey) ?? [], true);
        }
    }

    /// <summary>숨긴 그룹 빼고</summary>
    public static IEnumerable<CalEvent> Visible(IEnumerable<CalEvent> events) =>
        events.Where(e => !AppSettings.Current.HiddenGroupIds.Contains(e.GroupId));
}
