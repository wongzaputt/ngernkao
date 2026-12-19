using System.Net.Http.Headers;
using System.Text.Json;

namespace NgernKao;

// Is there a newer release on GitHub? Asked at most once a day; nothing is
// sent but the request itself, and nothing is downloaded or installed: the
// owner gets a notice with a link to the release page.
public static class UpdateCheck
{
    public const string Repo = "wongzaputt/ngernkao";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";
    const string Api = "https://api.github.com/repos/" + Repo + "/releases/latest";

    public sealed record Release(string Version, string Url);

    // The latest release, or null (offline, GitHub busy, no release).
    public static async Task<Release?> Latest(CancellationToken stop = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("NgernKao", "1"));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var r = await http.GetAsync(Api, stop);
            if (!r.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(stop));
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var url = doc.RootElement.TryGetProperty("html_url", out var u) ? u.GetString() ?? ReleasesPage : ReleasesPage;
            var v = tag.TrimStart('v', 'V');
            return Parse(v) == null ? null : new(v, url);
        }
        catch { return null; }
    }

    public static Version? Parse(string? v)
    {
        v = (v ?? "").Trim().TrimStart('v', 'V');
        int plus = v.IndexOfAny(['-', '+']);
        if (plus >= 0) v = v[..plus];
        return Version.TryParse(v, out var x) ? new Version(x.Major, x.Minor, Math.Max(0, x.Build)) : null;
    }

    public static bool IsNewer(string latest, string current)
    {
        var a = Parse(latest);
        var b = Parse(current);
        return a != null && b != null && a > b;
    }

    public static string Notice(Release r) => "มีเงินเข้ารุ่นใหม่ " + r.Version + " — ดาวน์โหลด NgernKao-Setup จากหน้า GitHub แล้วติดตั้งทับได้เลย";
}
