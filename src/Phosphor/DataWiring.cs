using Phosphor.Core;
using Phosphor.Data;

namespace Phosphor.App;

/// <summary>Сборка DataHub из конфига: какие источники включены и как сливать снимки одного ключа.</summary>
internal static class DataWiring
{
    internal static IReadOnlyList<string> NewsIds => NewsCatalog.Ids;
    internal static bool IsNewsSource(string value) => NewsCatalog.Create(value) is not null;

    public static DataHub CreateHub(PhosphorConfig config, bool online, Log log)
    {
        var net = config.Network;
        var sources = new List<IDataSource>();
        DataHub? hub = null;
        // Точка для спутника: координаты из конфига, иначе город из погоды хаба (уже геокодирован).
        Func<(double Lat, double Lon, string Name)?> where = () =>
        {
            if (net.Lat is double la && net.Lon is double lo) return (la, lo, net.City.ToUpperInvariant());
            if (hub is not null && hub.TryGet("weather", out var snap, out _)
                && snap is WeatherSnapshot w && double.IsFinite(w.Lat) && double.IsFinite(w.Lon))
                return (w.Lat, w.Lon, w.City.ToUpperInvariant());
            return null;
        };

        var newsNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in net.News)
        {
            if (id?.StartsWith("reddit:", StringComparison.OrdinalIgnoreCase) == true)
                log.Warn("data: Reddit прекратил поддержку RSS. Замените reddit:<sub> на адрес действующей RSS/Atom-ленты.");
            else if (NewsCatalog.Create(id ?? "") is not { } source)
                log.Warn("data: неверный источник новостей. Укажите id встроенной ленты или адрес HTTP(S).");
            else if (newsNames.Add(source.Name)) sources.Add(source);
        }
        if (!string.IsNullOrWhiteSpace(net.City)) sources.Add(new WeatherSource(net.City, net.Lat, net.Lon));
        // Пожары и самолёты — по городу (или координатам из конфига); без точки не создаются.
        if (!string.IsNullOrWhiteSpace(net.City) || (net.Lat is not null && net.Lon is not null))
        {
            sources.Add(new FireSource(where, net.FireRadiusKm));
            var stations = FlightSource.ParseStations(net.FlightStations, m => log.Warn($"data: {m}"));
            sources.Add(new FlightSource(where, net.FlightRadiusNm, stations));
        }
        foreach (var ch in net.Teletext.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (TeletextSource.Create(ch?.ToLowerInvariant() ?? "") is { } s) sources.Add(s);
            else log.Warn($"data: неизвестный канал телетекста '{ch}' (есть: nos, svt, ard, rtve)");
        }
        foreach (var id in net.Satellite)
        {
            if (SatelliteSource.Create(id, where) is { } s) sources.Add(s);
            else log.Warn($"data: неизвестный источник спутника '{id}'. Есть: {string.Join(", ", SatelliteSource.Ids)}");
        }
        // Сат-ТВ: пустой список в конфиге — спутники по умолчанию. Id — slug страницы KingOfSat (sat-<id>).
        var satTv = net.SatTv.Count > 0 ? net.SatTv : SatTvCatalog.DefaultIds.ToList();
        foreach (var id in satTv.Distinct())
        {
            if (SatTvSource.Create(id) is { } s) sources.Add(s);
            else log.Warn($"data: неправильный спутник сат-ТВ '{id}' (нужен id страницы KingOfSat, например astra1p)");
        }

        hub = new DataHub(sources, online, m => log.Info(m), (k, ps) => Merge(k, ps, net));
        hub.Start();
        log.Info($"data: {(online ? "онлайн" : "только кеш")}, источники: {string.Join(", ", sources.Select(s => s.Name))}");
        return hub;
    }

    private static DataSnapshot? Merge(string key, IReadOnlyList<DataSnapshot> perSource, NetworkConfig net) => key switch
    {
        "news" => NewsCatalog.Merge(perSource, net.CalmNews, net.CalmExtraWords),
        "teletext" => TeletextCatalog.Merge(perSource),
        "satellite" => SatelliteCatalog.Merge(perSource),
        "sattv" => SatTvCatalog.Merge(perSource),
        _ => perSource.MaxBy(s => s.FetchedAt),
    };
}
