namespace ourShareCal_WIN.Core;

/// <summary>
/// 한국 공휴일 (웹 클라이언트 src/shared/holidays.js 와 같은 규칙)
///   양력·음력 공휴일 + 대체공휴일. 선거일·임시공휴일은 EXTRA 에 직접 넣는다.
/// </summary>
public static class Holidays
{
    static readonly Dictionary<string, string> Extra = new()
    {
        ["2022-03-09"] = "대통령선거일",
        ["2022-06-01"] = "지방선거일",
        ["2022-10-10"] = "대체공휴일",
        ["2023-10-02"] = "임시공휴일",
        ["2024-04-10"] = "국회의원선거일",
        ["2024-10-01"] = "국군의 날",
        ["2025-01-27"] = "임시공휴일",
        ["2025-06-03"] = "대통령선거일",
        ["2026-06-03"] = "지방선거일",
        ["2028-04-12"] = "국회의원선거일",
    };

    static readonly Dictionary<int, Dictionary<string, string>> Cache = [];

    public static string? NameOf(DateTime d) => OfYear(d.Year).GetValueOrDefault(DateUtil.Ymd(d));

    public static Dictionary<string, string> OfYear(int year)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(year, out var hit)) return hit;
            var map = Build(year);
            Cache[year] = map;
            return map;
        }
    }

    static Dictionary<string, string> Build(int year)
    {
        var map = new Dictionary<string, string>();
        void Put(string? ymd, string name) { if (ymd != null) map.TryAdd(ymd, name); }
        string Md(int m, int d) => DateUtil.Ymd(new DateTime(year, m, d));
        static bool IsWeekend(string ymd) => DateUtil.Parse(ymd).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        static bool IsSunday(string ymd) => DateUtil.Parse(ymd).DayOfWeek == DayOfWeek.Sunday;
        static string[] Around(DateTime? d) => d is { } x ? [DateUtil.Ymd(x.AddDays(-1)), DateUtil.Ymd(x), DateUtil.Ymd(x.AddDays(1))] : [];

        Put(Md(1, 1), "신정");
        var seolDays = Around(DateUtil.LunarToSolar(year, 1, 1));
        foreach (var d in seolDays) Put(d, "설날");
        Put(Md(3, 1), "삼일절");
        if (year >= 2026) Put(Md(5, 1), "노동절");
        Put(Md(5, 5), "어린이날");
        var buddhaDate = DateUtil.LunarToSolar(year, 4, 8);
        var buddha = buddhaDate is { } b ? DateUtil.Ymd(b) : null;
        Put(buddha, "부처님오신날");
        Put(Md(6, 6), "현충일");
        if (year >= 2026) Put(Md(7, 17), "제헌절");
        Put(Md(8, 15), "광복절");
        var chuseokDays = Around(DateUtil.LunarToSolar(year, 8, 15));
        foreach (var d in chuseokDays) Put(d, "추석");
        Put(Md(10, 3), "개천절");
        Put(Md(10, 9), "한글날");
        Put(Md(12, 25), "성탄절");
        foreach (var (ymd, name) in Extra) if (ymd.StartsWith($"{year}-")) Put(ymd, name);

        // 대체공휴일: 겹친 날 다음의 첫 '평일이면서 공휴일이 아닌 날'
        var baseMap = new Dictionary<string, string>(map);
        var counts = new Dictionary<string, int>();
        foreach (var d in seolDays.Concat(chuseokDays).Append(Md(5, 5)).Append(buddha).Append(Md(3, 1)).Append(Md(8, 15)).Append(Md(10, 3)).Append(Md(10, 9)))
            if (d != null) counts[d] = counts.GetValueOrDefault(d) + 1;
        void Substitute(string after)
        {
            var d = DateUtil.AddDays(after, 1);
            while (IsWeekend(d) || map.ContainsKey(d)) d = DateUtil.AddDays(d, 1);
            map[d] = "대체공휴일";
        }
        if (year >= 2014)
        {
            foreach (var days in new[] { seolDays, chuseokDays })
                if (days.Length > 0 && days.Any(d => IsSunday(d) || counts.GetValueOrDefault(d) > 1)) Substitute(days[^1]);
            var children = Md(5, 5);
            if (IsWeekend(children) || counts.GetValueOrDefault(children) > 1) Substitute(children);
        }
        var weekendRule = new List<string?>();
        if (year >= 2021) weekendRule.AddRange([Md(3, 1), Md(8, 15), Md(10, 3), Md(10, 9)]);
        if (year >= 2023) weekendRule.AddRange([buddha, Md(12, 25)]);
        if (year >= 2026) weekendRule.AddRange([Md(5, 1), Md(7, 17)]);
        foreach (var d in weekendRule) if (d != null && baseMap.ContainsKey(d) && IsWeekend(d)) Substitute(d);
        return map;
    }
}
