using System.Globalization;

namespace ourShareCal_WIN.Core;

/// <summary>날짜는 서버와 같은 'YYYY-MM-DD' 문자열로 주고받는다.</summary>
public static class DateUtil
{
    public static readonly CultureInfo Ko = CultureInfo.GetCultureInfo("ko-KR");
    static readonly string[] WeekdayNames = ["일", "월", "화", "수", "목", "금", "토"];

    public static string Ymd(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static DateTime Parse(string ymd) => DateTime.ParseExact(ymd, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Today => Ymd(DateTime.Today);
    public static string AddDays(string ymd, int days) => Ymd(Parse(ymd).AddDays(days));
    public static int DiffDays(string from, string to) => (int)(Parse(to) - Parse(from)).TotalDays;
    public static string Weekday(DateTime d) => WeekdayNames[(int)d.DayOfWeek];

    /// <summary>그 주의 첫날 (weekStart: 'sun' | 'mon')</summary>
    public static DateTime WeekStartOf(DateTime d, string weekStart)
    {
        var first = weekStart == "mon" ? DayOfWeek.Monday : DayOfWeek.Sunday;
        int diff = ((int)d.DayOfWeek - (int)first + 7) % 7;
        return d.Date.AddDays(-diff);
    }

    /// <summary>달력 6주(42칸)의 첫날</summary>
    public static DateTime MonthGridStart(int year, int month, string weekStart) => WeekStartOf(new DateTime(year, month, 1), weekStart);

    /// <summary>'12월 18일 (금)'</summary>
    public static string Korean(DateTime d) => $"{d.Month}월 {d.Day}일 ({Weekday(d)})";
    public static string Korean(string ymd) => Korean(Parse(ymd));

    public static string Relative(long epochMs)
    {
        var t = DateTimeOffset.FromUnixTimeMilliseconds(epochMs).LocalDateTime;
        var diff = DateTime.Now - t;
        if (diff.TotalMinutes < 1) return "방금";
        if (diff.TotalHours < 1) return $"{(int)diff.TotalMinutes}분 전";
        if (diff.TotalDays < 1) return $"{(int)diff.TotalHours}시간 전";
        if (diff.TotalDays < 7) return $"{(int)diff.TotalDays}일 전";
        return t.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture);
    }

    /// <summary>'HH:mm' 검사·정리 ('9:5' → '09:05'). 잘못된 값이면 null</summary>
    public static string? NormalizeTime(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().Replace('.', ':');
        if (!s.Contains(':') && s.Length is 3 or 4) s = s.Insert(s.Length - 2, ":");
        var parts = s.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m)) return null;
        if (h is < 0 or > 23 || m is < 0 or > 59) return null;
        return $"{h:00}:{m:00}";
    }

    // ---- 음력 (System.Globalization.KoreanLunisolarCalendar: 918~2050년) ----
    static readonly KoreanLunisolarCalendar Lunar = new();

    /// <summary>음력 (평달) 연·월·일 → 양력. 범위 밖이면 null</summary>
    public static DateTime? LunarToSolar(int year, int month, int day)
    {
        try
        {
            // 윤달이 있는 해는 윤달 뒤의 달 번호가 하나씩 밀린다
            int leap = Lunar.GetLeapMonth(year);
            int m = leap > 0 && month >= leap ? month + 1 : month;
            return Lunar.ToDateTime(year, m, day, 0, 0, 0, 0);
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>양력 → 음력 '월.일' (윤달이면 '윤' 붙임)</summary>
    public static string? SolarToLunarText(DateTime d)
    {
        try
        {
            int y = Lunar.GetYear(d), m = Lunar.GetMonth(d), day = Lunar.GetDayOfMonth(d);
            int leap = Lunar.GetLeapMonth(y);
            bool isLeap = leap > 0 && m == leap;
            if (leap > 0 && m >= leap) m -= 1;
            return $"{(isLeap ? "윤" : "")}{m}.{day}";
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }
}
