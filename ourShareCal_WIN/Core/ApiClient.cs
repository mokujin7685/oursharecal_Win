using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ourShareCal_WIN.Core;

public class ApiException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

/// <summary>
/// calendar-back REST 클라이언트.
///  - 모든 요청에 Authorization: Bearer &lt;token&gt;
///  - User-Agent 에 'Mozilla' 가 없으므로 서버는 이 앱을 네이티브 앱(mobile)으로 보고 세션 만료를 두지 않는다.
///    (server/calendar-back/src/lib/session.js) → 토큰은 DPAPI 로 암호화해 이 PC 사용자만 읽을 수 있게 둔다.
/// </summary>
public class ApiClient
{
    public const string ProdUrl = "https://calendar-back.hoonserverless.workers.dev";
    public const string WebUrl = "https://oursharecal.xyz";

    public static ApiClient Instance { get; } = new(Environment.GetEnvironmentVariable("OURSHARECAL_API_URL") ?? ProdUrl);

    readonly HttpClient http;
    public string BaseUrl { get; }
    public string? Token { get; set; }

    /// <summary>세션이 만료되었거나 로그아웃된 토큰(401)</summary>
    public event Action? Unauthorized;

    public ApiClient(string baseUrl)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OurShareCal-Windows", AppInfo.Version));
        http.DefaultRequestHeaders.Add("X-Client-Device", "pc");
    }

    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(method, BaseUrl + path);
        if (Token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (body != null) req.Content = new StringContent(JsonSerializer.Serialize(body, Json.Options), Encoding.UTF8, "application/json");

        HttpResponseMessage res;
        try
        {
            res = await http.SendAsync(req, ct).ConfigureAwait(false);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(0, "NETWORK", "서버에 연결할 수 없습니다. 네트워크를 확인해 주세요.");
        }

        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                string code = "ERROR", message = "요청에 실패했습니다.";
                try
                {
                    using var doc = JsonDocument.Parse(text);
                    if (doc.RootElement.TryGetProperty("error", out var err))
                    {
                        if (err.TryGetProperty("code", out var c)) code = c.GetString() ?? code;
                        if (err.TryGetProperty("message", out var m)) message = m.GetString() ?? message;
                    }
                }
                catch (JsonException) { }
                if ((int)res.StatusCode == 401 && Token != null) Unauthorized?.Invoke();
                throw new ApiException((int)res.StatusCode, code, message);
            }
            if (typeof(T) == typeof(JsonElement?) && string.IsNullOrWhiteSpace(text)) return default!;
            return string.IsNullOrWhiteSpace(text) ? default! : JsonSerializer.Deserialize<T>(text, Json.Options)!;
        }
    }

    Task<T> Get<T>(string path) => SendAsync<T>(HttpMethod.Get, path);
    Task<T> Post<T>(string path, object? body = null) => SendAsync<T>(HttpMethod.Post, path, body ?? new { });
    Task<T> Put<T>(string path, object? body) => SendAsync<T>(HttpMethod.Put, path, body);
    Task<T> Delete<T>(string path) => SendAsync<T>(HttpMethod.Delete, path);
    static string Q(string s) => Uri.EscapeDataString(s);

    // ---- 인증 ----
    public Task<LoginResult> Login(string email, string password) => Post<LoginResult>("/auth/login", new { email, password });
    public Task<LoginResult> LoginMfa(string mfaToken, string code) => Post<LoginResult>("/auth/login/mfa", new { mfaToken, code });
    public Task<MeResult> Me() => Get<MeResult>("/auth/me");
    public Task<JsonElement?> Logout() => Post<JsonElement?>("/auth/logout");
    public Task<JsonElement?> UpdateSettings(object settings) => Put<JsonElement?>("/auth/me/settings", settings);

    // ---- 그룹 ----
    public async Task<List<Group>> Groups() => (await Get<GroupsResult>("/groups")).Groups;

    // ---- 일정 ----
    public async Task<List<CalEvent>> Events(string from, string to) => (await Get<EventsResult>($"/events?from={from}&to={to}")).Events;
    public Task<JsonElement?> CreateEvent(object payload) => Post<JsonElement?>("/events", payload);
    public Task<JsonElement?> UpdateEvent(long id, object payload) => Put<JsonElement?>($"/events/{id}", payload);
    public Task<JsonElement?> DeleteEvent(long id, bool withLinked = false, string? scope = null, string? date = null)
    {
        var q = new List<string>();
        if (withLinked) q.Add("linked=1");
        if (scope != null) { q.Add($"scope={scope}"); q.Add($"date={date}"); }
        return Delete<JsonElement?>($"/events/{id}{(q.Count > 0 ? "?" + string.Join("&", q) : "")}");
    }
    public async Task<List<Shift>> Shifts() => (await Get<ShiftsResult>("/shifts")).Shifts;

    // ---- 할 일 ----
    public async Task<List<TodoItem>> Todos(string from, string to) => (await Get<TodosResult>($"/todos?from={from}&to={to}")).Todos;
    public Task<JsonElement?> CreateTodo(object payload) => Post<JsonElement?>("/todos", payload);
    public Task<JsonElement?> UpdateTodo(long id, object payload) => Put<JsonElement?>($"/todos/{id}", payload);
    public Task<JsonElement?> SetTodoDone(long id, bool done) => Put<JsonElement?>($"/todos/{id}/done", new { done });
    public Task<JsonElement?> DeleteTodo(long id) => Delete<JsonElement?>($"/todos/{id}");

    // ---- 검색 ----
    public Task<SearchResult> Search(string q, string type = "event", string? cursor = null) =>
        Get<SearchResult>($"/search?q={Q(q)}&type={type}{(cursor != null ? "&cursor=" + Q(cursor) : "")}");

    // ---- 알림 · 초대 ----
    public Task<NotificationsResult> Notifications() => Get<NotificationsResult>("/notifications");
    public Task<NotificationSummary> NotificationSummary() => Get<NotificationSummary>("/notifications/summary");
    public Task<JsonElement?> ReadAllNotifications() => Post<JsonElement?>("/notifications/read-all");
    public Task<JsonElement?> ReadNotification(long id) => Post<JsonElement?>($"/notifications/{id}/read");
    public Task<JsonElement?> ClearNotifications() => Delete<JsonElement?>("/notifications");
    public Task<JsonElement?> AcceptInvitation(long id) => Post<JsonElement?>($"/invitations/{id}/accept");
    public Task<JsonElement?> DeclineInvitation(long id) => Post<JsonElement?>($"/invitations/{id}/decline");

    // ---- 공용 (모양이 자유로운 응답) ----
    public Task<JsonElement> J(HttpMethod m, string path, object? body = null) => SendAsync<JsonElement>(m, path, body ?? (m == HttpMethod.Get || m == HttpMethod.Delete ? null : new { }));
    public Task<JsonElement> GetJ(string path) => J(HttpMethod.Get, path);
    public Task<JsonElement> PostJ(string path, object? body = null) => J(HttpMethod.Post, path, body);
    public Task<JsonElement> PutJ(string path, object? body) => J(HttpMethod.Put, path, body);
    public Task<JsonElement> PatchJ(string path, object? body) => J(HttpMethod.Patch, path, body);
    public Task<JsonElement> DeleteJ(string path, object? body = null) => J(HttpMethod.Delete, path, body);
    public static string Esc(string s) => Uri.EscapeDataString(s);

    // ---- 바이트 보내기·받기 (채팅 파일) ----
    public async Task<T> SendBytesAsync<T>(string path, byte[] bytes, string contentType, IDictionary<string, string> headers)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path);
        if (Token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        req.Content = new ByteArrayContent(bytes);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
        using var res = await upload.SendAsync(req).ConfigureAwait(false);
        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
        {
            string msg = "파일을 보내지 못했습니다.";
            try { msg = JsonDocument.Parse(text).RootElement.GetProperty("error").GetProperty("message").GetString() ?? msg; } catch { }
            throw new ApiException((int)res.StatusCode, "ERROR", msg);
        }
        return JsonSerializer.Deserialize<T>(text, Json.Options)!;
    }

    public async Task<byte[]> GetBytesAsync(string pathOrUrl, bool auth = true)
    {
        var url = pathOrUrl.StartsWith("http") ? pathOrUrl : BaseUrl + pathOrUrl;
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (auth && Token != null && url.StartsWith(BaseUrl)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        using var res = await upload.SendAsync(req).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode) throw new ApiException((int)res.StatusCode, "ERROR", "파일을 불러오지 못했습니다.");
        return await res.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
    }

    readonly HttpClient upload = MakeUpload();
    static HttpClient MakeUpload()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OurShareCal-Windows", AppInfo.Version));
        return h;
    }

    // ---- Windows 앱 배포 ----
    /// <summary>Velopack 업데이트 피드 (서버: GET /app/windows/releases.win.json 등)</summary>
    public string UpdateFeedUrl => Environment.GetEnvironmentVariable("OURSHARECAL_UPDATE_URL") ?? $"{BaseUrl}/app/windows";
}
