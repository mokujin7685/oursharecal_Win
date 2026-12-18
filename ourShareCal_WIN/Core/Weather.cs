using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ourShareCal_WIN.Core;

public record WeatherInfo(string? Place, string Icon, string Label, string Kind, int Temp, int Max, int Min);

/// <summary>
/// 날씨 (웹 features/summary/weather.js): Windows 위치 → Open-Meteo 현재 날씨 + Nominatim 동네 이름.
///   20분 동안 기억. 위치를 못 쓰면 null.
/// </summary>
public static class Weather
{
    static readonly HttpClient http = Make();
    static HttpClient Make()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("SharedCalendar/1.0 (+https://oursharecal.xyz)");
        return h;
    }

    static WeatherInfo? last;
    static DateTime lastAt;

    static readonly (int[] codes, string dayIcon, string nightIcon, string label, string dayKind, string nightKind)[] Codes =
    [
        ([0], "☀️", "🌙", "맑음", "sun", "night"),
        ([1], "🌤️", "🌙", "대체로 맑음", "sun", "night"),
        ([2], "⛅", "☁️", "구름 조금", "sun", "night"),
        ([3], "☁️", "☁️", "흐림", "cloud", "cloud"),
        ([45, 48], "🌫️", "🌫️", "안개", "cloud", "cloud"),
        ([51, 53, 55, 56, 57], "🌦️", "🌧️", "이슬비", "rain", "rain"),
        ([61, 63, 65, 66, 67, 80, 81, 82], "🌧️", "🌧️", "비", "rain", "rain"),
        ([71, 73, 75, 77, 85, 86], "🌨️", "🌨️", "눈", "snow", "snow"),
        ([95, 96, 99], "⛈️", "⛈️", "뇌우", "storm", "storm"),
    ];

    public static async Task<WeatherInfo?> GetAsync(bool force = false)
    {
        if (!force && last != null && DateTime.Now - lastAt < TimeSpan.FromMinutes(20)) return last;
        var pos = await PositionAsync();
        if (pos == null) return last;
        var (lat, lon) = pos.Value;
        try
        {
            var url = $"https://api.open-meteo.com/v1/forecast?latitude={lat:0.####}&longitude={lon:0.####}&current=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1";
            var placeTask = PlaceAsync(lat, lon);
            using var doc = JsonDocument.Parse(await http.GetStringAsync(url));
            var cur = doc.RootElement.GetProperty("current");
            var daily = doc.RootElement.GetProperty("daily");
            var code = cur.GetProperty("weather_code").GetInt32();
            var isDay = cur.GetProperty("is_day").GetInt32() == 1;
            var hit = Codes.FirstOrDefault(c => c.codes.Contains(code));
            var (icon, label, kind) = hit.codes == null ? ("🌡️", "", "cloud") : (isDay ? hit.dayIcon : hit.nightIcon, hit.label, isDay ? hit.dayKind : hit.nightKind);
            string? place = null;
            try { place = await placeTask; } catch (Exception) { }
            last = new WeatherInfo(place ?? last?.Place, icon, label, kind,
                (int)Math.Round(cur.GetProperty("temperature_2m").GetDouble()),
                (int)Math.Round(daily.GetProperty("temperature_2m_max")[0].GetDouble()),
                (int)Math.Round(daily.GetProperty("temperature_2m_min")[0].GetDouble()));
            lastAt = place == null ? DateTime.Now - TimeSpan.FromMinutes(18) : DateTime.Now; // 동네 이름 못 받으면 2분 뒤 다시
            return last;
        }
        catch (Exception) { return last; }
    }

    static async Task<string?> PlaceAsync(double lat, double lon)
    {
        var url = $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat={lat:0.####}&lon={lon:0.####}&zoom=14&accept-language=ko";
        using var doc = JsonDocument.Parse(await http.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("address", out var a)) return null;
        string S(params string[] keys)
        {
            foreach (var k in keys) if (a.TryGetProperty(k, out var v) && v.GetString() is { Length: > 0 } s) return s;
            return "";
        }
        var city = Regex.Replace(S("city", "province", "state"), "(특별시|광역시|특별자치시)$", "");
        var district = S("borough", "city_district", "county", "town", "suburb");
        var r = string.Join(" ", new[] { city, district }.Where(x => x != ""));
        return r == "" ? null : r;
    }

    static (double, double)? cachedPos;
    static async Task<(double lat, double lon)?> PositionAsync()
    {
        if (cachedPos != null) return cachedPos;
        try
        {
            var access = await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync();
            if (access != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed) return null;
            var loc = new Windows.Devices.Geolocation.Geolocator { DesiredAccuracy = Windows.Devices.Geolocation.PositionAccuracy.Default };
            var p = await loc.GetGeopositionAsync(TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(10));
            cachedPos = (p.Coordinate.Point.Position.Latitude, p.Coordinate.Point.Position.Longitude);
            return cachedPos;
        }
        catch (Exception) { return null; }
    }

    /// <summary>날씨 칸 색 (웹 WEATHER_THEMES): 그라데이션 3색 + 글자 + 보조 글자</summary>
    public static (string[] grad, string fg, string sub) Theme(string kind, bool dark) => (kind, dark) switch
    {
        ("sun", false) => (["#7cc4ff", "#bfe3ff", "#e6f4ff"], "#0b2a4a", "#1e4f7a"),
        ("sun", true) => (["#1d4e89", "#2f6eaa", "#4a88c4"], "#f2f8ff", "#d6e9ff"),
        ("cloud", false) => (["#a9bccf", "#cfdbe6", "#e8eef4"], "#1f2d3a", "#3b4b5c"),
        ("cloud", true) => (["#3a4656", "#4b5869", "#5d6b7d"], "#f1f5f9", "#d5dde6"),
        ("rain", false) => (["#3b536f", "#526b88", "#6b829d"], "#ffffff", "#e2eaf3"),
        ("rain", true) => (["#2c3e55", "#3d526c", "#526882"], "#ffffff", "#e2eaf3"),
        ("snow", false) => (["#b8d4ee", "#dbe9f7", "#f5f9fd"], "#12324f", "#2a5179"),
        ("snow", true) => (["#36506b", "#4a6683", "#5f7d9b"], "#ffffff", "#e3eefa"),
        ("night", false) => (["#0f1638", "#1d2a5c", "#2d3f7a"], "#eef2ff", "#c7d2fe"),
        ("night", true) => (["#0b1130", "#18234f", "#26356b"], "#eef2ff", "#c7d2fe"),
        ("storm", false) => (["#2b2f45", "#3d4360", "#575d7d"], "#ffffff", "#e0e3f0"),
        _ => (["#23263a", "#343a54", "#4a506e"], "#ffffff", "#e0e3f0"),
    };
}
