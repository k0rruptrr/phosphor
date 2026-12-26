using System.Collections.Concurrent;
using System.Drawing;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Phosphor.Core;

namespace Phosphor.Data;

/// <summary>
/// NOS и SVT передают разметку экрана, ARD и RTVE — текстовую веб-версию.
/// Каждый канал обновляется и кешируется независимо.
/// </summary>
public sealed partial class TeletextSource : IDataSource, IRestorable
{
    private const int Rows = 25, Cols = 40;
    private const byte White = 7, Black = 0;
    private const int MaxNewGifsPerUpdate = 24;
    private const int CacheSize = 12;
    private static readonly TimeSpan GifPause = TimeSpan.FromMilliseconds(100);

    private readonly string _channel;
    private readonly HashSet<int> _numbers;
    private TeletextPage[] _recent = [];
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(1500);
    public TimeSpan Timeout => TimeSpan.FromSeconds(7);

    private TeletextSource(string channel, int[] sections)
    {
        _channel = channel;
        _numbers = [.. sections];
    }

    // Стартовые указатели разделов. Остальные номера узнаём из ссылок самих страниц.
    public static TeletextSource? Create(string channel) => channel switch
    {
        "nos" => new(channel, [100, 101, 200, 501, 601, 702, 800]),
        "svt" => new(channel, [100, 101, 104, 300, 400, 700]),
        "ard" => new(channel, [100, 101, 200, 300, 401, 500, 600, 870]),
        "rtve" => new(channel, [100, 101, 300, 400, 460, 600, 800, 860]),
        _ => null,
    };

    public string Key => "teletext";
    public string Name => "teletext." + _channel;
    public TimeSpan Interval => TimeSpan.FromMinutes(6);

    public void Restore(DataSnapshot cached)
    {
        if (cached is TeletextSnapshot tt)
            _recent = tt.Pages.DistinctBy(p => p.Page).Take(CacheSize).ToArray();
    }

    private int Pick(HashSet<int> tried)
    {
        if (_recent.Length == 0 && tried.Count == 0) return 100;
        // Сначала новые номера, среди них — разделы, которых ещё не было в этой пачке.
        // Если новых нет, обновляем самую старую страницу.
        int Recency(int number)
        {
            int index = Array.FindIndex(_recent, p => p.Page == number);
            return index < 0 ? 0 : _recent.Length - index;
        }
        return _numbers.Except(tried)
            .OrderBy(Recency)
            .ThenBy(n => tried.Count(t => t / 100 == n / 100))
            .ThenBy(_ => Random.Shared.Next())
            .FirstOrDefault();
    }

    public async Task<DataSnapshot?> FetchAsync(HttpClient http, CancellationToken ct)
    {
        var pages = new List<TeletextPage>();
        var tried = new HashSet<int>();
        int newGifs = 0;
        while (tried.Count < 6 && pages.Count < 5)
        {
            ct.ThrowIfCancellationRequested();
            int number = Pick(tried);
            if (number == 0) break;
            if (tried.Count > 0) await Task.Delay(Delay, ct);
            tried.Add(number);
            try
            {
                var raw = await http.GetStringAsync(PageUrl(number), ct);
                TeletextPage page;
                if (_channel == "svt")
                {
                    using var doc = JsonDocument.Parse(raw);
                    if (doc.RootElement.GetArrayLength() == 0 ||
                        doc.RootElement[0].GetProperty("num").ToString() != number.ToString()) continue;
                    Discover(SvtHtml(raw), "href=\"/");
                    newGifs = await PrefetchGifsAsync(http, raw, newGifs, ct);
                    page = ParseSvt(raw, number, GifBitsFromCache);
                }
                else if (_channel == "nos")
                {
                    using var doc = JsonDocument.Parse(raw);
                    Discover(doc.RootElement.GetProperty("content").GetString() ?? "", "href=\"#");
                    page = ParseNos(raw, number);
                }
                else page = ParseWeb(raw, number);

                if (page.Chars.Skip(Cols).Count(char.IsLetterOrDigit) >= 12 &&
                    !pages.Any(p => p.Chars.SequenceEqual(page.Chars))) pages.Add(page);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                if (number != 100) _numbers.Remove(number);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                // При таймауте, 429 или недоступном узле сразу уступаем очередь следующему каналу.
                if (pages.Count == 0) throw;
                break;
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or KeyNotFoundException
                or InvalidOperationException or RegexMatchTimeoutException)
            {
                // Пустой ответ, заглушка или неожиданная разметка одной страницы.
            }
        }

        if (pages.Count == 0)
            throw new InvalidOperationException($"teletext.{_channel}: ни одна страница не загружена");

        _recent = pages.Concat(_recent).DistinctBy(p => p.Page).Take(CacheSize).ToArray();
        return new TeletextSnapshot(_recent, DateTimeOffset.Now, false);
    }

    private void Discover(string html, string prefix)
    {
        foreach (Match m in Regex.Matches(html, Regex.Escape(prefix) + @"([1-8][0-9]{2})\b"))
            _numbers.Add(int.Parse(m.Groups[1].Value));
    }

    private string PageUrl(int page) => _channel switch
    {
        "nos" => $"https://teletekst-data.nos.nl/json/{page}",
        "svt" => $"https://api.texttv.nu/api/get/{page}?app=phosphor",
        "ard" => $"https://www.ard-text.de/mobil/{page}",
        "rtve" => $"https://www.rtve.es/teletexto/{page}/",
        _ => throw new InvalidOperationException()
    };

    // ───────────────────────── NOS ─────────────────────────

    /// <summary>Разбор JSON NOS: поле content — HTML, строки разделены '\n'.</summary>
    public static TeletextPage ParseNos(string json, int page)
    {
        using var doc = JsonDocument.Parse(json);
        var html = doc.RootElement.GetProperty("content").GetString() ?? "";
        var grid = new Grid();
        var lines = html.Split('\n');
        for (int r = 0; r < Rows && r < lines.Length; r++)
            ParseNosRow(lines[r], grid, r);
        return grid.ToPage("NOS", "nl", page);
    }

    private static void ParseNosRow(string html, Grid grid, int row)
    {
        var stack = new Stack<Style>();
        stack.Push(DefaultStyle);
        int col = 0;
        foreach (var t in Tokenize(html))
        {
            switch (t.Kind)
            {
                case TokKind.Open when t.Name is "span" or "a":
                {
                    var own = NosColours(ClassesOf(t.Attr), out bool any);
                    // span без цветов — по умолчанию (белый на чёрном); a без цветов — наследует текущий стиль.
                    stack.Push(any ? own : t.Name == "a" ? stack.Peek() : DefaultStyle);
                    break;
                }
                case TokKind.Close when t.Name is "span" or "a":
                    if (stack.Count > 1) stack.Pop();
                    break;
                case TokKind.Text:
                    foreach (var (ch, mosaic) in NosCells(t.Text))
                    {
                        var s = stack.Peek();
                        grid.Put(row, col++, ch, s.Fg, s.Bg, mosaic);
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// Текст строки NOS → ячейки. &#xF0NN; (NN 20..7F): 0x20..0x3F и 0x60..0x7F — мозаика,
    /// 0x40..0x5F — обычный символ. Прочий текст — WebUtility.HtmlDecode.
    /// </summary>
    private static IEnumerable<(char Ch, byte Mosaic)> NosCells(string raw)
    {
        int i = 0;
        while (i < raw.Length)
        {
            var m = MosaicEntityRe.Match(raw, i);
            if (m.Success && m.Index == i)
            {
                int nn = Convert.ToInt32(m.Groups[1].Value, 16);
                if ((nn >= 0x20 && nn <= 0x3F) || (nn >= 0x60 && nn <= 0x7F))
                    yield return (' ', (byte)((nn & 0x1F) | ((nn & 0x40) >> 1)));
                else if (nn >= 0x40 && nn <= 0x5F)
                    yield return ((char)nn, 0);
                else
                    yield return (' ', 0);
                i += m.Length;
                continue;
            }

            int end = m.Success ? m.Index : raw.Length;
            foreach (var ch in WebUtility.HtmlDecode(raw[i..end]))
                yield return (ch, 0);
            i = end;
        }
    }

    private static Style NosColours(HashSet<string> cls, out bool any)
    {
        byte? fg = null, bg = null;
        foreach (var c in cls)
        {
            if (NosColors.TryGetValue(c, out var f)) fg = f;
            else if (c.StartsWith("bg-", StringComparison.Ordinal) && NosColors.TryGetValue(c[3..], out var b)) bg = b;
        }
        any = fg is not null || bg is not null;
        return new Style(fg ?? White, bg ?? Black);
    }

    private static readonly Dictionary<string, byte> NosColors = new()
    {
        ["black"] = 0, ["red"] = 1, ["green"] = 2, ["yellow"] = 3,
        ["blue"] = 4, ["magenta"] = 5, ["cyan"] = 6, ["white"] = 7,
    };

    // ───────────────────────── SVT ─────────────────────────

    /// <summary>
    /// Разбор JSON texttv.nu: [0].content — массив HTML-строк; внутри span class="line" на каждую строку экрана.
    /// Классы фона bgXX, символа XX. Коды: Bl=чёрный, R, G, Y, B, M, C, W (bl как символ — тоже чёрный).
    /// class DH — строка с двойной высотой: растягивается ×2 по вертикали на строки k и k+1
    /// (текст — символ в k, пробел в k+1; мозаика — через StretchSextant). Строка k+1 в HTML — пустой placeholder.
    /// bgImg — мозаика: style=url(.../chars/&lt;id&gt;.gif) — одна ячейка, биты берутся у gifToBits(url, фон ячейки);
    /// null (неизвестный GIF) — пустая ячейка с фоном.
    /// </summary>
    public static TeletextPage ParseSvt(string json, int page, Func<string, byte, int?> gifToBits)
    {
        var html = SvtHtml(json);
        var grid = new Grid();
        var dh = new bool[Rows];
        var stack = new Stack<(Style S, bool Img)>();
        int row = -1, col = 0;

        foreach (var t in Tokenize(html))
        {
            if (t.Kind == TokKind.Open && t.Name == "span")
            {
                var cls = ClassesOf(t.Attr);
                if (cls.Contains("line"))
                {
                    row++;
                    col = 0;
                    if (row < Rows && cls.Contains("DH")) dh[row] = true;
                }

                var style = SvtStyle(cls);
                bool img = cls.Contains("bgImg");
                if (img && row >= 0 && row < Rows)
                {
                    var url = UrlOf(t.Attr);
                    int? bits = url is null ? null : gifToBits(url, style.Bg);
                    grid.Put(row, col, ' ', style.Fg, style.Bg, bits is int b ? (byte)(b & 63) : (byte)0);
                    col++;
                }
                stack.Push((style, img));
            }
            else if (t.Kind == TokKind.Close && t.Name == "span")
            {
                if (stack.Count > 0) stack.Pop();
            }
            else if (t.Kind == TokKind.Text && row >= 0 && row < Rows && stack.Count > 0 && !stack.Peek().Img)
            {
                var s = stack.Peek().S;
                foreach (var ch in WebUtility.HtmlDecode(t.Text))
                    grid.Put(row, col++, ch, s.Fg, s.Bg, 0);
            }
        }

        for (int r = 0; r < Rows - 1; r++)
            if (dh[r]) grid.StretchRow(r);

        return grid.ToPage("SVT", "sv", page);
    }

    /// <summary>
    /// Растяжение мозаичной ячейки ×2 по вертикали (DH). Ряды r0 (биты 0,1), r1 (2,3), r2 (4,5).
    /// Верхняя ячейка = ряды [r0, r0, r1], нижняя = [r1, r2, r2]; каждый ряд — 2 бита.
    /// </summary>
    public static (byte top, byte bottom) StretchSextant(byte bits)
    {
        int r0 = bits & 3, r1 = (bits >> 2) & 3, r2 = (bits >> 4) & 3;
        int top = r0 | (r0 << 2) | (r1 << 4);
        int bottom = r1 | (r2 << 2) | (r2 << 4);
        return ((byte)top, (byte)bottom);
    }

    private static string SvtHtml(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            throw new InvalidDataException("texttv: пустой ответ");
        var content = root[0].GetProperty("content");
        var sb = new StringBuilder();
        if (content.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in content.EnumerateArray())
                sb.Append(part.GetString()).Append('\n');
        }
        else
        {
            sb.Append(content.GetString());
        }
        return sb.ToString();
    }

    private static Style SvtStyle(HashSet<string> cls)
    {
        byte fg = White, bg = Black;
        foreach (var c in cls)
        {
            if (c.StartsWith("bg", StringComparison.Ordinal))
            {
                if (SvtBg.TryGetValue(c[2..], out var b)) bg = b;
            }
            else if (SvtFg.TryGetValue(c, out var f))
            {
                fg = f;
            }
        }
        return new Style(fg, bg);
    }

    private static readonly Dictionary<string, byte> SvtBg = new()
    {
        ["Bl"] = 0, ["R"] = 1, ["G"] = 2, ["Y"] = 3, ["B"] = 4, ["M"] = 5, ["C"] = 6, ["W"] = 7,
    };

    private static readonly Dictionary<string, byte> SvtFg = new()
    {
        ["bl"] = 0, ["Bl"] = 0, ["R"] = 1, ["G"] = 2, ["Y"] = 3, ["B"] = 4, ["M"] = 5, ["C"] = 6, ["W"] = 7,
    };

    private static string? UrlOf(string attr)
    {
        var m = UrlRe.Match(attr);
        return m.Success ? m.Groups[1].Value : null;
    }

    // ───────────────────────── GIF мозаики SVT ─────────────────────────

    /// <summary>
    /// Кеш битов: ключ — id GIF + цвет фона ячейки. Папка ttgif2 — версия формата: старый кеш в ttgif
    /// (фон = самый частый цвет) давал инвертированные ячейки и больше не читается.
    /// </summary>
    private static readonly ConcurrentDictionary<string, int> GifBitsCache = new();
    private static readonly Regex GifIdRe = new(@"/chars/(\d+)\.gif", RegexOptions.Compiled);

    private static string GifCacheDir => Environment.GetEnvironmentVariable("PHOSPHOR_CACHE_DIR") is { Length: > 0 } root
        ? Path.Combine(root, "ttgif2")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Phosphor", "cache", "ttgif2");

    /// <summary>Ключ кеша; null — URL не похож на GIF мозаики.</summary>
    private static string? GifKey(string url, byte bg)
    {
        var m = GifIdRe.Match(url);
        return m.Success ? m.Groups[1].Value + "-" + bg : null;
    }

    /// <summary>Биты мозаики по URL GIF и фону ячейки из памяти или с диска; null — пока неизвестно.</summary>
    private static int? GifBitsFromCache(string url, byte bg)
    {
        var key = GifKey(url, bg);
        if (key is null) return null;
        if (GifBitsCache.TryGetValue(key, out var mem)) return mem;
        try
        {
            var path = Path.Combine(GifCacheDir, key + ".bits");
            if (File.Exists(path) && int.TryParse(File.ReadAllText(path).Trim(), out var disk) && disk is >= 0 and <= 63)
            {
                GifBitsCache[key] = disk;
                return disk;
            }
        }
        catch (Exception)
        {
            // Битый или недоступный кеш — просто считаем, что GIF неизвестен.
        }
        return null;
    }

    /// <summary>Пары (URL GIF, фон ячейки) всех мозаичных ячеек страницы.</summary>
    private static List<(string Url, byte Bg)> SvtImageCells(string html)
    {
        var list = new List<(string Url, byte Bg)>();
        foreach (var t in Tokenize(html))
        {
            if (t.Kind != TokKind.Open || t.Name != "span") continue;
            var cls = ClassesOf(t.Attr);
            if (!cls.Contains("bgImg")) continue;
            var url = UrlOf(t.Attr);
            if (url is not null) list.Add((url, SvtStyle(cls).Bg));
        }
        return list;
    }

    /// <summary>Догружаем недостающую мозаику с общим лимитом для всей пачки.</summary>
    private static async Task<int> PrefetchGifsAsync(HttpClient http, string json, int newSoFar, CancellationToken ct)
    {
        foreach (var (url, bg) in SvtImageCells(SvtHtml(json)).Distinct())
        {
            var key = GifKey(url, bg);
            if (key is null || GifBitsFromCache(url, bg) is not null ||
                !url.StartsWith("https://l.texttv.nu/storage/chars/", StringComparison.OrdinalIgnoreCase)) continue;
            if (newSoFar >= MaxNewGifsPerUpdate) break;
            newSoFar++;
            try
            {
                await Task.Delay(GifPause, ct);
                var bytes = await http.GetByteArrayAsync(url, ct);
                if (DecodeGifBits(bytes, bg) is int bits)
                {
                    GifBitsCache[key] = bits;
                    SaveGifBits(key, bits);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Не задерживаем остальные каналы, если сервер мозаики недоступен.
                return MaxNewGifsPerUpdate;
            }
        }
        return newSoFar;
    }

    private static void SaveGifBits(string key, int bits)
    {
        try
        {
            Directory.CreateDirectory(GifCacheDir);
            File.WriteAllText(Path.Combine(GifCacheDir, key + ".bits"), bits.ToString());
        }
        catch (Exception)
        {
            // Кеш на диске — оптимизация; без него просто скачаем снова.
        }
    }

    /// <summary>Классическая палитра 0..7 в RGB; цвета пикселей GIF телетекста приводятся к ближайшему из них.</summary>
    private static readonly (int R, int G, int B)[] ClassicRgb =
    {
        (0, 0, 0), (255, 0, 0), (0, 255, 0), (255, 255, 0),
        (0, 0, 255), (255, 0, 255), (0, 255, 255), (255, 255, 255),
    };

    private static byte NearestColour(Color c)
    {
        int best = 0, bestD = int.MaxValue;
        for (int i = 0; i < ClassicRgb.Length; i++)
        {
            var (r, g, b) = ClassicRgb[i];
            int d = (c.R - r) * (c.R - r) + (c.G - g) * (c.G - g) + (c.B - b) * (c.B - b);
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }
        return (byte)best;
    }

    /// <summary>
    /// GIF одного символа → 6 бит секстелей. Фон ячейки bg (0..7, из класса bgXX в HTML) — ровно цвет фона в GIF:
    /// пиксель «включён», если его цвет отличается от фона (передний план). Область 2×3 включена, если больше
    /// 50% её пикселей включены. Бит r*2+c: 0 — верх-лево, 1 — верх-право, 2 — середина-лево, ...
    /// Для тестов и для PrefetchGifsAsync. null — картинку не удалось открыть.
    /// </summary>
    public static int? DecodeGifBits(byte[] gif, byte bg)
    {
        try
        {
            using var ms = new MemoryStream(gif);
            using var bmp = new Bitmap(ms);
            int w = bmp.Width, h = bmp.Height;
            if (w < 2 || h < 3) return null;

            var lit = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    lit[y * w + x] = NearestColour(bmp.GetPixel(x, y)) != bg;

            int bits = 0;
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 2; c++)
                {
                    int x0 = c * w / 2, x1 = (c + 1) * w / 2;
                    int y0 = r * h / 3, y1 = (r + 1) * h / 3;
                    int total = 0, on = 0;
                    for (int y = y0; y < y1; y++)
                        for (int x = x0; x < x1; x++)
                        {
                            total++;
                            if (lit[y * w + x]) on++;
                        }
                    if (total > 0 && on * 2 > total) bits |= 1 << (r * 2 + c);
                }
            return bits;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // ───────────────────────── Общее ─────────────────────────

    private readonly record struct Style(byte Fg, byte Bg);

    private static readonly Style DefaultStyle = new(White, Black);

    private static readonly Regex TagRe = new(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*)>", RegexOptions.Compiled);
    private static readonly Regex ClassRe = new(@"\bclass\s*=\s*""([^""]*)""", RegexOptions.Compiled);
    private static readonly Regex UrlRe = new(@"url\(\s*['""]?([^'"")\s]+)", RegexOptions.Compiled);
    private static readonly Regex MosaicEntityRe = new(@"&#[xX][Ff]0([0-9A-Fa-f]{2});", RegexOptions.Compiled);

    private enum TokKind { Open, Close, Text }

    private readonly record struct Tok(TokKind Kind, string Name, string Attr, string Text);

    private static IEnumerable<Tok> Tokenize(string html)
    {
        int pos = 0;
        foreach (Match m in TagRe.Matches(html))
        {
            if (m.Index > pos) yield return new Tok(TokKind.Text, "", "", html[pos..m.Index]);
            bool close = m.Groups[1].Length > 0;
            yield return new Tok(close ? TokKind.Close : TokKind.Open, m.Groups[2].Value.ToLowerInvariant(), m.Groups[3].Value, "");
            pos = m.Index + m.Length;
        }
        if (pos < html.Length) yield return new Tok(TokKind.Text, "", "", html[pos..]);
    }

    private static HashSet<string> ClassesOf(string attr)
    {
        var m = ClassRe.Match(attr);
        return m.Success
            ? new HashSet<string>(m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            : new HashSet<string>();
    }

    /// <summary>Символ → допустимый для рендерера (GlyphSet). NBSP — пробел, прочее — Sanitize.</summary>
    private static char SafeChar(char c)
    {
        if (c == ' ') return ' ';
        if (GlyphSet.Contains(c)) return c;
        var s = GlyphSet.Sanitize(c.ToString());
        return s.Length == 1 ? s[0] : '?';
    }

    private sealed class Grid
    {
        private readonly char[] _chars = Enumerable.Repeat(' ', Rows * Cols).ToArray();
        private readonly byte[] _fg = Enumerable.Repeat(White, Rows * Cols).ToArray();
        private readonly byte[] _bg = new byte[Rows * Cols];
        private readonly byte[] _mosaic = new byte[Rows * Cols];

        public void Put(int row, int col, char ch, byte fg, byte bg, byte mosaic)
        {
            if ((uint)row >= Rows || (uint)col >= Cols) return;
            int i = row * Cols + col;
            _chars[i] = mosaic != 0 ? ' ' : SafeChar(ch);
            _fg[i] = fg;
            _bg[i] = bg;
            _mosaic[i] = mosaic;
        }

        /// <summary>Растяжение DH-строки k на строки k и k+1: текст остаётся в k (в k+1 — пробел), фон и цвет одинаковые,
        /// мозаика делится через StretchSextant.</summary>
        public void StretchRow(int k)
        {
            int a = k * Cols, b = (k + 1) * Cols;
            for (int c = 0; c < Cols; c++)
            {
                int i = a + c, j = b + c;
                if (_mosaic[i] != 0)
                {
                    var (top, bottom) = StretchSextant(_mosaic[i]);
                    _chars[i] = ' ';
                    _mosaic[i] = top;
                    _chars[j] = ' ';
                    _mosaic[j] = bottom;
                }
                else
                {
                    _chars[j] = ' ';
                    _mosaic[j] = 0;
                }
                _fg[j] = _fg[i];
                _bg[j] = _bg[i];
            }
        }

        public TeletextPage ToPage(string channel, string lang, int page) =>
            new(channel, lang, page, 0, Rows, Cols, _chars, _fg, _bg, _mosaic);
    }
}
