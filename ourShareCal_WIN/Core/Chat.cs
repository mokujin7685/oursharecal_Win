using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace ourShareCal_WIN.Core;

// ---- 서버 모양 (server/calendar-back/src/routes/chat.js) ----

public class ChatPeer { public long Id { get; set; } public string? Name { get; set; } public string? AvatarUrl { get; set; } }
public class ChatLast { public long Id { get; set; } public long? SenderId { get; set; } public string? Kind { get; set; } public string? Preview { get; set; } public long CreatedAt { get; set; } }

public class ChatRoomInfo
{
    public long Id { get; set; }
    public string Type { get; set; } = "group";
    public long? GroupId { get; set; }
    public string? Name { get; set; }
    public string? Color { get; set; }
    public ChatPeer? Peer { get; set; }
    public int MemberCount { get; set; }
    public int Unread { get; set; }
    public ChatLast? Last { get; set; }
    public long UpdatedAt { get; set; }
    public bool IsGroup => Type == "group";
}

public class ChatFile { public string Name { get; set; } = "파일"; public long Size { get; set; } public string? Type { get; set; } public int? Width { get; set; } public int? Height { get; set; } }

public class ChatMessage
{
    public long Id { get; set; }
    public long RoomId { get; set; }
    public long? SenderId { get; set; }
    public string? SenderName { get; set; }
    public string? SenderAvatar { get; set; }
    public string Kind { get; set; } = "text";
    public string Text { get; set; } = "";
    public ChatFile? File { get; set; }
    public long CreatedAt { get; set; }
}

public class ChatMember { public long Id { get; set; } public string Name { get; set; } = ""; public string? AvatarUrl { get; set; } public long LastReadId { get; set; } }
public class ChatContact { public long Id { get; set; } public string Name { get; set; } = ""; public string? Email { get; set; } public string? AvatarUrl { get; set; } }

public class ChatRoomsResult { public List<ChatRoomInfo> Rooms { get; set; } = []; }
public class ChatContactsResult { public List<ChatContact> Contacts { get; set; } = []; }
public class ChatRoomDetail { public ChatRoomInfo? Room { get; set; } public List<ChatMember> Members { get; set; } = []; }
public class ChatMessagesResult { public List<ChatMessage> Messages { get; set; } = []; public bool HasMore { get; set; } }
public class ChatMediaResult { public List<ChatMessage> Items { get; set; } = []; public bool HasMore { get; set; } }
public class ChatMessageResult { public ChatMessage? Message { get; set; } }

/// <summary>실시간 이벤트: message / read</summary>
public record ChatEvent(string Type, ChatMessage? Message, long RoomId, long UserId, long LastId);

/// <summary>
/// 대화 상태(웹 chatStore.js): 대화방 목록 + 안 읽은 수 + 웹소켓 실시간.
///  - 연결: POST /chat/ticket → wss://…/chat/ws?ticket=
///  - 25초마다 'ping', 끊기면 min(30초, 1초·2^n) 뒤 다시 연결
/// </summary>
public static class ChatStore
{
    static ApiClient Api => ApiClient.Instance;
    public static List<ChatRoomInfo> Rooms { get; private set; } = [];
    public static long? ActiveRoomId { get; private set; }
    public static bool Visible { get; set; } = true;
    public static int TotalUnread => Rooms.Sum(r => r.Unread);
    public static bool Loaded { get; private set; }

    /// <summary>목록·안 읽은 수가 바뀜 (UI 스레드)</summary>
    public static event Action? Changed;
    /// <summary>실시간 이벤트 (UI 스레드)</summary>
    public static event Action<ChatEvent>? Event;

    static ClientWebSocket? ws;
    static CancellationTokenSource? cts;
    static int retry;

    static void Ui(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);

    // ---- REST ----
    public static Task<ChatContactsResult> Contacts() => Api.SendAsync<ChatContactsResult>(HttpMethod.Get, "/chat/contacts");
    public static async Task<long> Direct(long userId) => (await Api.PostJ("/chat/direct", new { userId })).GetProperty("roomId").GetInt64();
    public static Task<ChatRoomDetail> Room(long id) => Api.SendAsync<ChatRoomDetail>(HttpMethod.Get, $"/chat/rooms/{id}");
    public static Task<ChatMessagesResult> Messages(long id, long? before = null) =>
        Api.SendAsync<ChatMessagesResult>(HttpMethod.Get, $"/chat/rooms/{id}/messages{(before != null ? "?before=" + before : "")}");
    public static Task<ChatMediaResult> Media(long id, long? before = null) =>
        Api.SendAsync<ChatMediaResult>(HttpMethod.Get, $"/chat/rooms/{id}/media{(before != null ? "?before=" + before : "")}");
    public static async Task<ChatMessage?> SendText(long id, string text) =>
        (await Api.SendAsync<ChatMessageResult>(HttpMethod.Post, $"/chat/rooms/{id}/messages", new { text })).Message;

    public const long MaxBytes = 20 * 1024 * 1024;

    public static async Task<ChatMessage?> SendFile(long roomId, string path)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        if (bytes.Length > MaxBytes) throw new ApiException(413, "TOO_LARGE", "파일은 20MB까지 보낼 수 있습니다.");
        var type = MimeOf(path);
        var headers = new Dictionary<string, string> { ["X-File-Name"] = Uri.EscapeDataString(Path.GetFileName(path)) };
        if (type.StartsWith("image/"))
        {
            try
            {
                using var ms = new MemoryStream(bytes);
                var frame = System.Windows.Media.Imaging.BitmapFrame.Create(ms, System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation, System.Windows.Media.Imaging.BitmapCacheOption.None);
                headers["X-Image-Width"] = frame.PixelWidth.ToString();
                headers["X-Image-Height"] = frame.PixelHeight.ToString();
            }
            catch (Exception) { }
        }
        return (await Api.SendBytesAsync<ChatMessageResult>($"/chat/rooms/{roomId}/files", bytes, type, headers)).Message;
    }

    public static async Task<ChatMessage?> SendBytes(long roomId, byte[] png, string name)
    {
        var headers = new Dictionary<string, string> { ["X-File-Name"] = Uri.EscapeDataString(name) };
        return (await Api.SendBytesAsync<ChatMessageResult>($"/chat/rooms/{roomId}/files", png, "image/png", headers)).Message;
    }

    public static string MimeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        ".txt" => "text/plain",
        ".zip" => "application/zip",
        _ => "application/octet-stream",
    };

    // 받은 파일 캐시 (메시지 id → 바이트)
    static readonly Dictionary<long, Task<byte[]>> files = [];
    public static Task<byte[]> FileBytes(long messageId)
    {
        if (!files.TryGetValue(messageId, out var t) || t.IsFaulted)
            files[messageId] = t = Api.GetBytesAsync($"/chat/files/{messageId}");
        return t;
    }

    public static async Task MarkRead(long roomId, long lastId)
    {
        var room = Rooms.FirstOrDefault(r => r.Id == roomId);
        if (room != null && room.Unread > 0) { room.Unread = 0; Changed?.Invoke(); }
        try { await Api.PostJ($"/chat/rooms/{roomId}/read", new { lastId }); } catch (ApiException) { }
    }

    public static async Task RefreshRooms()
    {
        try
        {
            Rooms = (await Api.SendAsync<ChatRoomsResult>(HttpMethod.Get, "/chat/rooms")).Rooms.OrderByDescending(r => r.UpdatedAt).ToList();
            Loaded = true;
            Ui(() => Changed?.Invoke());
        }
        catch (ApiException) { }
    }

    public static void OpenRoom(long? id)
    {
        ActiveRoomId = id;
        SendFocus();
    }

    public static void SetVisible(bool visible)
    {
        Visible = visible;
        SendFocus();
    }

    // ---- 웹소켓 ----
    public static void Start()
    {
        Stop();
        cts = new CancellationTokenSource();
        _ = RefreshRooms();
        _ = Loop(cts.Token);
    }

    public static void Stop()
    {
        cts?.Cancel();
        cts = null;
        try { ws?.Abort(); } catch { }
        ws = null;
        Rooms = [];
        Loaded = false;
        ActiveRoomId = null;
    }

    static async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var ticket = (await Api.PostJ("/chat/ticket")).GetProperty("ticket").GetString()!;
                var url = Api.BaseUrl.Replace("https://", "wss://").Replace("http://", "ws://") + "/chat/ws?ticket=" + Uri.EscapeDataString(ticket);
                var sock = new ClientWebSocket();
                sock.Options.SetRequestHeader("User-Agent", $"OurShareCal-Windows/{AppInfo.Version}");
                await sock.ConnectAsync(new Uri(url), ct);
                ws = sock;
                retry = 0;
                SendFocus();
                _ = RefreshRooms();
                using var pinger = new Timer(_ => _ = SendRaw("ping"), null, 25_000, 25_000);
                await Receive(sock, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (ApiException e) when (e.Status == 401) { return; }
            catch (Exception) { }
            ws = null;
            if (ct.IsCancellationRequested) return;
            var wait = Math.Min(30_000, 1000 * (1 << Math.Min(retry++, 5)));
            try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; }
        }
    }

    static async Task Receive(ClientWebSocket sock, CancellationToken ct)
    {
        var buf = new byte[64 * 1024];
        var sb = new StringBuilder();
        while (sock.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            var r = await sock.ReceiveAsync(buf, ct);
            if (r.MessageType == WebSocketMessageType.Close) return;
            sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
            if (!r.EndOfMessage) continue;
            var text = sb.ToString();
            sb.Clear();
            if (text == "pong") continue;
            try { Handle(text); } catch (Exception) { }
        }
    }

    static void Handle(string text)
    {
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
        if (type == "message")
        {
            var m = root.GetProperty("message").Deserialize<ChatMessage>(Json.Options)!;
            Ui(() =>
            {
                var room = Rooms.FirstOrDefault(x => x.Id == m.RoomId);
                if (room == null) { _ = RefreshRooms(); }
                else
                {
                    room.Last = new ChatLast { Id = m.Id, SenderId = m.SenderId, Kind = m.Kind, Preview = PreviewOf(m), CreatedAt = m.CreatedAt };
                    room.UpdatedAt = m.CreatedAt;
                    var mine = m.SenderId == Session.User?.Id;
                    if (!mine && !(ActiveRoomId == m.RoomId && Visible)) room.Unread++;
                    Rooms = Rooms.OrderByDescending(r => r.UpdatedAt).ToList();
                }
                Event?.Invoke(new ChatEvent("message", m, m.RoomId, m.SenderId ?? 0, m.Id));
                Changed?.Invoke();
            });
        }
        else if (type == "read")
        {
            var e = new ChatEvent("read", null, root.GetProperty("roomId").GetInt64(), root.GetProperty("userId").GetInt64(), root.GetProperty("lastId").GetInt64());
            Ui(() => Event?.Invoke(e));
        }
        else if (type is "rooms" or "room")
        {
            _ = RefreshRooms();
        }
    }

    static void SendFocus() => _ = SendRaw(JsonSerializer.Serialize(new { type = "focus", roomId = ActiveRoomId, visible = Visible }));

    static readonly SemaphoreSlim sendLock = new(1, 1);
    static async Task SendRaw(string text)
    {
        var sock = ws;
        if (sock?.State != WebSocketState.Open) return;
        await sendLock.WaitAsync();
        try { await sock.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None); }
        catch (Exception) { }
        finally { sendLock.Release(); }
    }

    // ---- 표시 (웹 format.js) ----
    public static string PreviewOf(ChatMessage m) => m.Kind switch
    {
        "image" => "사진",
        "file" => $"파일: {m.File?.Name}".Trim(),
        _ => System.Text.RegularExpressions.Regex.Replace(m.Text ?? "", @"\s+", " "),
    };

    public static string FormatBytes(long n) => n < 1024 ? $"{n} B" : n < 1024 * 1024 ? $"{n / 1024.0:0.#} KB" : $"{n / 1024.0 / 1024.0:0.#} MB";

    public static DateTime Local(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;

    public static string ClockTime(long ms)
    {
        var d = Local(ms);
        var h = d.Hour % 12 == 0 ? 12 : d.Hour % 12;
        return $"{(d.Hour < 12 ? "오전" : "오후")} {h}:{d.Minute:00}";
    }

    public static string ListTime(long ms)
    {
        var d = Local(ms);
        var today = DateTime.Today;
        if (d.Date == today) return ClockTime(ms);
        if (d.Date == today.AddDays(-1)) return "어제";
        if (d.Year == today.Year) return $"{d.Month}월 {d.Day}일";
        return $"{d:yyyy.MM.dd}";
    }

    static readonly string[] Wd = ["일", "월", "화", "수", "목", "금", "토"];
    public static string DayLabel(long ms)
    {
        var d = Local(ms);
        return $"{d.Year}년 {d.Month}월 {d.Day}일 {Wd[(int)d.DayOfWeek]}요일";
    }
}
