using System.Net;
using System.Text.RegularExpressions;
using Phosphor.Core;

namespace Phosphor.Data;

/// <summary>Склейка страниц всех каналов телетекста в один снимок.</summary>
public static class TeletextCatalog
{
    public static DataSnapshot? Merge(IReadOnlyList<DataSnapshot> perSource)
    {
        var parts = perSource.OfType<TeletextSnapshot>().ToList();
        if (parts.Count == 0) return null;
        var pages = parts.SelectMany(p => p.Pages).ToList();
        return new TeletextSnapshot(pages, parts.Max(p => p.FetchedAt), parts.All(p => p.FromCache));
    }
}

public sealed partial class TeletextSource
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly Regex WebLinks = new(
        """<a\b[^>]*\bhref=["']/(?:mobil/|teletexto/(?:[\w-]+/)?)([1-8][0-9]{2})/?["'][^>]*>(.*?)</a>""",
        RegexOptions.Singleline | RegexOptions.IgnoreCase, MatchTimeout);
    private static readonly Regex Blocks = new(
        """<(h2|p|tr)\b[^>]*>(.*?)</\1>""", RegexOptions.Singleline | RegexOptions.IgnoreCase, MatchTimeout);

    private static string Plain(string html)
    {
        string text = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", " ", RegexOptions.None, MatchTimeout));
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private TeletextPage ParseWeb(string html, int number)
    {
        bool ard = _channel == "ard";
        string id = ard ? "ARD" : "RTVE";
        string expected = ard ? $"placeholder=\"{number}\"" : $" - {number} | RTVE.es";
        if (!html.Contains(expected, StringComparison.Ordinal)) throw new InvalidDataException();

        // Обрезаем навигацию и подвал. Указатели разделов и статьи размечены по-разному.
        string marker = ard ? "class=\"master\"" : number == 100 ? "class=\"list_scroll\"" : "class=\"container_txt";
        int start = html.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException();
        string terminator = ard ? "class=\"refresh\"" : number == 100 ? "</ul>" : "class=\"list_footer";
        int end = html.IndexOf(terminator, start, StringComparison.Ordinal);
        string main = html[start..(end < 0 ? html.Length : end)];
        var links = new Dictionary<int, string>();
        foreach (Match m in WebLinks.Matches(main))
        {
            int n = int.Parse(m.Groups[1].Value);
            if (n == number) continue;
            _numbers.Add(n);
            string label = Plain(m.Groups[2].Value);
            if (label.EndsWith($" {n}")) label = label[..^4];
            if (label.Any(char.IsLetter)) links.TryAdd(n, label);
        }

        var grid = new Grid();
        void Line(int row, string text, byte fg, byte bg = 0)
        {
            for (int i = 0; i < Cols; i++)
                grid.Put(row, i, i < text.Length ? text[i] : ' ', fg, bg, 0);
        }
        Line(0, $" P{number}   {id}   {(ard ? "TEXT" : "TELETEXTO")}", White, 4);
        int row = 2;
        int detail = main.IndexOf(ard ? "<h2>" : "block_detail", StringComparison.Ordinal);
        if (ard && main.Contains("broadcastTable")) detail = -1;
        if (detail >= 0)
        {
            string article = main[detail..];
            int stop = article.IndexOf(ard ? "</div>" : "class=\"block_bt\"", StringComparison.Ordinal);
            if (stop >= 0) article = article[..stop];
            foreach (Match m in Blocks.Matches(article))
            {
                if (m.Value.Contains("class=\"more\"")) break;
                if (m.Value.Contains("class=\"ghost\"")) continue;
                string text = Plain(m.Groups[2].Value);
                if (!text.Any(char.IsLetterOrDigit)) continue;
                byte color = row == 2 ? (byte)3 : White;
                while (text.Length > 0 && row < Rows)
                {
                    int count = text.Length <= Cols ? text.Length : text.LastIndexOf(' ', Cols);
                    if (count <= 0) count = Cols;
                    Line(row++, text[..count], color);
                    text = text[count..].TrimStart();
                }
                if (text.Length > 0)
                    for (int i = Cols - 3; i < Cols; i++) grid.Put(Rows - 1, i, '.', 6, Black, 0);
                if (row >= Rows) break;
                if (m.Groups[1].Value != "tr") row++;
            }
        }

        if (row <= 4)
        {
            foreach (var (n, label) in links.Take(Rows - row))
            {
                Line(row, $" {n}  {label}", row % 2 == 0 ? (byte)6 : White);
                row++;
            }
            if (row <= 4 && links.Count < 2) throw new InvalidDataException();
        }
        return grid.ToPage(id, ard ? "de" : "es", number);
    }
}
