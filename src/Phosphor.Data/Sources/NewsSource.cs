using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Phosphor.Core;

namespace Phosphor.Data;

/// <summary>
/// Один источник новостей (RSS 2.0 или Atom). Пишет в ключ "news"; несколько источников объединяет NewsCatalog.Merge.
/// </summary>
public sealed class NewsSource : IDataSource
{
    private const int MaxItems = 30;
    private static readonly XNamespace AtomNs = "http://www.w3.org/2005/Atom";
    private static readonly Regex TagRx = new("<[^>]*>", RegexOptions.Compiled);
    private static readonly Regex SpacesRx = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex GmtRx = new(@"\s+(GMT|UTC|Z)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex OffsetRx = new(@"([+-]\d{2})(\d{2})$", RegexOptions.Compiled);

    static NewsSource()
    {
        // XmlReader получает кодировку через Encoding.GetEncoding; windows-1251 без провайдера не находится.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private readonly string _id;
    private readonly string _label;
    private readonly string _url;
    private readonly string _lang;
    private readonly bool? _atom;
    private readonly string? _titleSuffix;

    public NewsSource(string id, string label, string url, string lang, TimeSpan interval, bool? atom)
    {
        _id = id;
        _label = label;
        _url = url;
        _lang = lang;
        Interval = interval;
        _atom = atom;
        _titleSuffix = id == "reuters" ? " - Reuters" : null;
    }

    public string Key => "news";

    // Двоеточие из "reddit:<sub>" недопустимо в имени файла кеша (NTFS), поэтому заменяем.
    public string Name => "news." + _id.Replace(':', '-');

    public TimeSpan Interval { get; }

    public async Task<DataSnapshot?> FetchAsync(HttpClient http, CancellationToken ct)
    {
        // Поток, а не строка: XDocument сам возьмёт кодировку из XML-декларации.
        using var stream = await http.GetStreamAsync(_url, ct).ConfigureAwait(false);
        var doc = XDocument.Load(stream);

        bool atom = _atom ?? (doc.Root?.Name == AtomNs + "feed");
        var entries = atom ? doc.Descendants(AtomNs + "entry") : doc.Descendants("item");
        var items = new List<NewsItem>();
        foreach (var e in entries)
        {
            if (items.Count >= MaxItems) break;
            var title = Clean(atom ? e.Element(AtomNs + "title")?.Value : e.Element("title")?.Value);
            if (title.Length == 0) continue;
            var published = ParseDate(atom
                ? (e.Element(AtomNs + "updated") ?? e.Element(AtomNs + "published"))?.Value
                : e.Element("pubDate")?.Value);
            items.Add(new NewsItem(_label, title, published, _lang));
        }

        if (items.Count == 0)
            throw new InvalidDataException($"{Name}: в ответе нет заголовков");

        return new NewsSnapshot(items, DateTimeOffset.Now, false);
    }

    private string Clean(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var s = WebUtility.HtmlDecode(raw);
        s = TagRx.Replace(s, "");
        s = SpacesRx.Replace(s, " ").Trim();
        if (_titleSuffix is not null && s.EndsWith(_titleSuffix, StringComparison.Ordinal))
            s = s[..^_titleSuffix.Length].TrimEnd();
        s = GlyphSet.Sanitize(s);
        return SpacesRx.Replace(s, " ").Trim();
    }

    /// <summary>RFC 822 из RSS ("+0300", "GMT") и ISO 8601 из Atom.</summary>
    private static DateTimeOffset? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var t = raw.Trim();
        t = GmtRx.Replace(t, " +00:00");
        t = OffsetRx.Replace(t, "$1:$2");
        return DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }
}

/// <summary>Каталог известных источников новостей и объединение их снимков.</summary>
public static class NewsCatalog
{
    private const int MaxMerged = 60;

    private static readonly (string Id, string Label, string Url, string Lang, int Minutes, bool Atom)[] Table =
    {
        ("tass", "TASS", "https://tass.ru/rss/v2.xml", "ru", 10, false),
        ("tass-en", "TASS", "https://tass.com/rss/v2.xml", "en", 10, false),
        ("ria", "RIA", "https://ria.ru/export/rss2/archive/index.xml", "ru", 10, false),
        ("interfax", "INTERFAX", "https://www.interfax.ru/rss.asp", "ru", 10, false),
        ("bbc", "BBC", "https://feeds.bbci.co.uk/news/world/rss.xml", "en", 10, false),
        ("reuters", "REUTERS", "https://news.google.com/rss/search?q=site:reuters.com&hl=en-US&gl=US&ceid=US:en", "en", 15, false),
        // Лёгкие ленты (наука, космос); проверены curl.exe, код 200, RSS 2.0.
        ("nplus1", "N+1", "https://nplus1.ru/rss", "ru", 30, false),
        ("habr", "HABR", "https://habr.com/ru/rss/best/", "ru", 30, false),
        ("naked", "NAKED", "https://www.naked-science.ru/rss", "ru", 30, false),
        ("nasa", "NASA", "https://www.nasa.gov/feed/", "en", 30, false),
        ("esa", "ESA", "https://www.esa.int/rssfeed/Our_Activities/Space_Science", "en", 30, false),
        ("hn", "HN", "https://hnrss.org/frontpage", "en", 30, false),
    };

    /// <summary>Фиксированные id из каталога. "reddit:&lt;sub&gt;" создаётся через Create по запросу.</summary>
    public static IReadOnlyList<string> Ids { get; } = Table.Select(t => t.Id).ToArray();

    /// <summary>Источник по id или HTTP(S)-адресу пользовательской ленты.</summary>
    public static NewsSource? Create(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (id.StartsWith("reddit:", StringComparison.Ordinal))
        {
            var sub = id["reddit:".Length..];
            if (!IsSub(sub)) return null;
            return new NewsSource(id, "R/" + sub.ToUpperInvariant(),
                $"https://www.reddit.com/r/{sub}/top/.rss?t=day&limit=15", "en", TimeSpan.FromMinutes(30), true);
        }

        foreach (var t in Table)
            if (t.Id == id)
                return new NewsSource(t.Id, t.Label, t.Url, t.Lang, TimeSpan.FromMinutes(t.Minutes), t.Atom);

        if (!Uri.TryCreate(id, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            uri.Host.Length == 0 || uri.UserInfo.Length != 0)
            return null;

        var url = uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)));
        var label = GlyphSet.Sanitize(uri.IdnHost.ToUpperInvariant());
        return new NewsSource("rss-" + hash, label, url, "", TimeSpan.FromMinutes(30), atom: null);
    }

    private static bool IsSub(string sub) =>
        sub.Length > 0 && sub.All(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');

    /// <summary>
    /// Объединение снимков новостей: свежие первыми; внутри одного часа источники чередуются;
    /// без даты — в конце; не больше 60 элементов. FetchedAt — максимум, FromCache — только если все из кеша.
    /// calm: выкинуть заголовки по CalmFilter (+ extraWords как основы) и не давать одной ленте идти больше 2 подряд.
    /// </summary>
    public static DataSnapshot? Merge(IReadOnlyList<DataSnapshot> perSource, bool calm = false, IReadOnlyList<string>? extraWords = null)
    {
        var snaps = perSource.OfType<NewsSnapshot>().ToList();
        if (snaps.Count == 0) return null;

        var sorted = snaps.SelectMany(s => s.Items)
            .OrderBy(i => i.Published is null)
            .ThenByDescending(i => i.Published)
            .ToList();

        string[]? stems = null;
        if (calm)
        {
            stems = extraWords?.Select(w => w.Trim().ToLowerInvariant()).Where(w => w.Length > 0).ToArray();
            sorted = sorted.Where(i => !CalmFilter.IsLoud(i.Title, stems)).ToList();
        }

        var result = new List<NewsItem>();
        foreach (var hour in sorted.GroupBy(i => i.Published is { } p ? p.UtcTicks / TimeSpan.TicksPerHour : (long?)null))
        {
            var queues = hour.GroupBy(i => (i.Source, i.Lang)).Select(g => new Queue<NewsItem>(g)).ToList();
            while (queues.Any(q => q.Count > 0))
                foreach (var q in queues)
                    if (q.Count > 0) result.Add(q.Dequeue());
        }

        if (calm) result = SpreadSources(result);
        if (result.Count > MaxMerged) result = result.GetRange(0, MaxMerged);

        return new NewsSnapshot(result, snaps.Max(s => s.FetchedAt), snaps.All(s => s.FromCache));
    }

    /// <summary>Порядок сохраняется; из одного источника не больше 2 подряд, пока есть другие.</summary>
    private static List<NewsItem> SpreadSources(List<NewsItem> items)
    {
        var pending = new List<NewsItem>(items);
        var result = new List<NewsItem>(items.Count);
        while (pending.Count > 0)
        {
            var pick = 0;
            if (result.Count >= 2 && SameFeed(result[^1], result[^2]) && SameFeed(pending[0], result[^1]))
            {
                var j = pending.FindIndex(i => !SameFeed(i, result[^1]));
                if (j > 0) pick = j;
            }
            result.Add(pending[pick]);
            pending.RemoveAt(pick);
        }
        return result;
    }

    private static bool SameFeed(NewsItem a, NewsItem b) => a.Source == b.Source && a.Lang == b.Lang;
}
