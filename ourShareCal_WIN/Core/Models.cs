using System.Text.Json;
using System.Text.Json.Serialization;

namespace ourShareCal_WIN.Core;

// 서버(calendar-back) 응답 모양. 이름은 JSON(camelCase) 그대로.

public class User
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "user";
    public string? AvatarUrl { get; set; }
    public bool KakaoLinked { get; set; }
    public double? FontScale { get; set; }
    public UserUiSettings? Settings { get; set; }
    public bool IsAdmin => Role == "admin";
}

public class UserUiSettings
{
    /// <summary>'sun' | 'mon'</summary>
    public string? WeekStart { get; set; }
    public int? LunarEvery { get; set; }
    /// <summary>'line' | 'fill' | 'soft'</summary>
    public string? BarStyle { get; set; }
    public bool? BarTime { get; set; }
    public bool? PushVibrate { get; set; }
    public bool? PushPreview { get; set; }
    public bool? PushPopup { get; set; }
    public List<string>? ColorPresets { get; set; }
    /// <summary>'flower' | 'star'</summary>
    public string? TodoIcon { get; set; }
    public string? PatchSeen { get; set; }
    public double? FontScalePc { get; set; }
    /// <summary>달력 배경 (모든 기기 공통). null = 없음</summary>
    public CalendarBg? CalendarBg { get; set; }
    /// <summary>기기별 달력 배경 { pc?, web?, app? }: 키 없음 = 공통, false = 그 기기는 없음, { url, dim } = 따로 고른 배경</summary>
    public Dictionary<string, System.Text.Json.JsonElement>? CalendarBgBy { get; set; }
}

/// <summary>달력 배경 사진: 칸을 꽉 채우게(가운데 기준으로 잘라) 그리고, 위에 칸 색을 Dim(0~0.8) 만큼 덮어 글자가 잘 보이게 한다 (웹과 같음)</summary>
public class CalendarBg
{
    public string Url { get; set; } = "";
    public double Dim { get; set; } = 0.35;
}

public class Comment
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string UserName { get; set; } = "";
    public string? UserAvatar { get; set; }
    public string Body { get; set; } = "";
    public long CreatedAt { get; set; }
}
public class CommentsResult { public List<Comment> Comments { get; set; } = []; }
public class CommentResult { public Comment? Comment { get; set; } }

public class Member
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? AvatarUrl { get; set; }
    public string? Role { get; set; }
}

public class LoginResult
{
    public string? Token { get; set; }
    public string? DeviceType { get; set; }
    public long? ExpiresAt { get; set; }
    public User? User { get; set; }
    public bool MfaRequired { get; set; }
    public string? MfaToken { get; set; }
}

public class MeResult
{
    public User? User { get; set; }
    public string? DeviceType { get; set; }
    public long? ExpiresAt { get; set; }
}

public class Group
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string? Color { get; set; }
    public bool IsPersonal { get; set; }
    public string? Role { get; set; }
    public int MemberCount { get; set; }
    public bool IsOwner => Role == "owner";
}

public class Shift
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string? Icon { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
}

public class CalEvent
{
    public long Id { get; set; }
    public long GroupId { get; set; }
    public string Title { get; set; } = "";
    public string? Memo { get; set; }
    public string? Location { get; set; }
    public JsonElement? Place { get; set; }
    public string? Color { get; set; }
    /// <summary>이 회차의 시작일 (반복 일정은 회차마다 다름)</summary>
    public string StartDate { get; set; } = "";
    public string EndDate { get; set; } = "";
    public bool AllDay { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public string? RepeatType { get; set; }
    public int RepeatInterval { get; set; } = 1;
    public string? RepeatUntil { get; set; }
    /// <summary>반복 일정의 원래(첫 회차) 날짜</summary>
    public string? SeriesStartDate { get; set; }
    public string? SeriesEndDate { get; set; }
    public long? ShiftId { get; set; }
    public string? ShiftName { get; set; }
    public string? ShiftIcon { get; set; }
    public int? RemindMinutes { get; set; }
    public long CreatedBy { get; set; }
    public string? CreatedByName { get; set; }
    public string? CreatedByAvatar { get; set; }
    public string? GroupName { get; set; }
    public string? GroupColor { get; set; }
    public JsonElement? Photos { get; set; }
    public List<string>? Exdates { get; set; }

    /// <summary>일정 색: 일정에 정한 색 → 그룹 색</summary>
    [JsonIgnore] public string DisplayColor => !string.IsNullOrEmpty(Color) ? Color! : GroupColor ?? "#A9C2F2";
    [JsonIgnore] public bool IsRepeating => !string.IsNullOrEmpty(RepeatType);
    [JsonIgnore] public bool IsOccurrence => IsRepeating && SeriesStartDate != null;

    /// <summary>'☀️ DAY · 제목' 또는 '제목'</summary>
    [JsonIgnore]
    public string Label
    {
        get
        {
            if (string.IsNullOrEmpty(ShiftName)) return Title;
            var shift = $"{ShiftIcon} {ShiftName}".Trim();
            return !string.IsNullOrEmpty(Title) && Title != ShiftName ? $"{shift} · {Title}" : shift;
        }
    }

    [JsonIgnore] public string TimeText => AllDay ? "종일" : $"{StartTime}{(string.IsNullOrEmpty(EndTime) ? "" : "~" + EndTime)}";
}

public class TodoItem
{
    public long Id { get; set; }
    public string Date { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Memo { get; set; }
    /// <summary>'flower' | 'star'</summary>
    public string Icon { get; set; } = "flower";
    public bool Done { get; set; }
    [JsonIgnore] public string IconGlyph => Icon == "star" ? "★" : "✿";
}

public class NotificationItem
{
    public long Id { get; set; }
    public string? Type { get; set; }
    public string Title { get; set; } = "";
    public string? Body { get; set; }
    public string? Url { get; set; }
    public long CreatedAt { get; set; }
    public long? ReadAt { get; set; }
    [JsonIgnore] public bool IsUnread => ReadAt == null;
    [JsonIgnore] public string When => DateUtil.Relative(CreatedAt);
}

public class Invitation
{
    public long Id { get; set; }
    public long GroupId { get; set; }
    public string GroupName { get; set; } = "";
    public string? GroupColor { get; set; }
    public string? InviterName { get; set; }
    public long CreatedAt { get; set; }
}

public class NotificationsResult
{
    public List<NotificationItem> Notifications { get; set; } = [];
    public List<Invitation> Invitations { get; set; } = [];
    public int Unread { get; set; }
}

public class NotificationSummary
{
    public int Unread { get; set; }
    public int Invitations { get; set; }
}

public class EventsResult { public List<CalEvent> Events { get; set; } = []; }
public class TodosResult { public List<TodoItem> Todos { get; set; } = []; }
public class GroupsResult { public List<Group> Groups { get; set; } = []; }
public class ShiftsResult { public List<Shift> Shifts { get; set; } = []; }
public class SearchResult
{
    /// <summary>일정(type=event: CalEvent 모양) 또는 할 일(type=todo: TodoItem 모양)</summary>
    public List<JsonElement> Items { get; set; } = [];
    public string? NextCursor { get; set; }
}

/// <summary>숫자(0/1)로 오는 bool 도 받는다 (DB 값이 그대로 오는 곳이 있음)</summary>
public class LenientBoolConverter : JsonConverter<bool>
{
    public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False => false,
        JsonTokenType.Number => reader.TryGetInt64(out var n) ? n != 0 : reader.GetDouble() != 0,
        JsonTokenType.String => reader.GetString() is "1" or "true",
        _ => false,
    };

    public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) => writer.WriteBooleanValue(value);
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new LenientBoolConverter() },
    };

    /// <summary>이 PC 에 남기는 설정 파일용. 위젯 위치가 아직 없으면 NaN 이라 "NaN" 글자로 적고 읽는다</summary>
    public static readonly JsonSerializerOptions Pretty = new(Options) { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.AllowNamedFloatingPointLiterals };
}
