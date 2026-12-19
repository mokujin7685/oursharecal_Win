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

    /// <summary>설정 바꾸기: 바로 반영하고 서버(PUT /auth/me/settings)에 저장</summary>
    public static async Task SaveSettingsAsync(Action<UserUiSettings> change, double? fontScale = null)
    {
        change(S);
        if (fontScale != null && User != null) User.FontScale = fontScale;
        DataCache.Put("me", User);
        SettingsChanged?.Invoke();
        try
        {
            var r = await Api.PutJ("/auth/me/settings", fontScale != null ? new { fontScale, settings = S } : new { settings = S });
            if (r.ValueKind == System.Text.Json.JsonValueKind.Object && r.TryGetProperty("user", out var u))
            {
                var nu = System.Text.Json.JsonSerializer.Deserialize<User>(u.GetRawText(), Json.Options);
                if (nu != null) { User = nu; DataCache.Put("me", User); }
            }
        }
        catch (ApiException) { }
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
