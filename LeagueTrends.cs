using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NinjaPricer.API.PoeNinja;
using NinjaPricer.API.PoeNinja.Models;

namespace NinjaPricer;

/// <summary>
/// Learns what each item's price did in past leagues, and records this league's prices so it can be learned from next time.
/// Prices of finished leagues never change, so each is downloaded once and kept in config\NinjaPricer\trends.
/// </summary>
public sealed class LeagueTrends : IDisposable
{
    private const string BaseUrl = "https://poe.ninja/poe2/api";
    private const string ExaltedId = "exalted-orb", ChaosId = "chaos-orb", CurrencyType = "Currency";
    private const int MaxFailuresInARow = 5;
    private static readonly TimeSpan BetweenDownloads = TimeSpan.FromSeconds(2); // be gentle: poe.ninja blocks heavy users
    private static readonly TimeSpan IdleWait = TimeSpan.FromSeconds(1);
    private static readonly string[] EndlessLeagues = ["Standard", "Hardcore", "Early Access", "HC Early Access"];

    private const string UniqueMark = "Unique";

    /// <summary>Marks a unique's number, so it can't be mixed up with a currency's name.</summary>
    public static string UniqueId(long number) => "u" + number.ToString(CultureInfo.InvariantCulture);

    private record StartDate(DateTime Date);

    private class KnownLeagues
    {
        public List<string> Seen { get; set; } = [];
        public Dictionary<string, DateTime> Starts { get; set; } = [];
    }

    private readonly string _folder;
    private readonly TrendTuning _tuning;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly HttpClient _web;
    private readonly ConcurrentQueue<(string Category, string Id)> _wanted = new();
    private readonly ConcurrentDictionary<string, byte> _asked = new();
    private readonly ConcurrentDictionary<string, Dictionary<int, double>> _prices = new();
    private readonly ConcurrentDictionary<string, (int Day, Trend Trend)> _answers = new();
    private readonly ConcurrentDictionary<string, byte> _loggedCalls = new();
    private readonly object _files = new();
    private volatile string _league;
    private volatile string[] _past = [];
    private KnownLeagues _known = new();
    private volatile StartDate _start;
    private DateTime _nextDownload = DateTime.MinValue;
    private int _failures;
    private Task _worker;

    public LeagueTrends(string folder, TrendTuning tuning, Action<string> log, HttpMessageHandler web = null)
    {
        _folder = folder;
        _tuning = tuning;
        _log = log;
        _web = new HttpClient(web ?? new HttpClientHandler { UseCookies = false });
        _web.DefaultRequestHeaders.UserAgent.ParseAdd("NinjaPricer-ExileCore2/1.0");
        _web.Timeout = TimeSpan.FromSeconds(20);
    }

    public int? Day => _start is { } start ? PriceHistory.DayOf(DateTime.UtcNow, start.Date) : null;

    /// <summary>Forgets today's answers, so they're worked out again after the settings change. Keeps the downloads.</summary>
    public void Rethink()
    {
        _answers.Clear();
        _asked.Clear();
    }

    public void Start(string league)
    {
        if (string.IsNullOrWhiteSpace(league) || league == _league) return;
        _league = league;
        _start = null;
        _past = [];
        _answers.Clear();
        _asked.Clear();
        _loggedCalls.Clear();
        _wanted.Clear();
        _worker ??= Task.Run(Work);
    }

    /// <summary>What this item did next in past leagues. Unknown until its history has been downloaded, so ask again later.</summary>
    public Trend Get(string category, string id)
    {
        if (category == null || string.IsNullOrEmpty(id) || _league == null || EndlessLeagues.Contains(_league)) return Trend.None;
        var key = category + "|" + id;
        if (Day is { } today && _answers.TryGetValue(key, out var known) && known.Day == today) return known.Trend;
        if (_asked.TryAdd(key, 0)) _wanted.Enqueue((category, id));
        return Trend.None;
    }

    private async Task Work()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var league = _league;
                if (EndlessLeagues.Contains(league) || _failures >= MaxFailuresInARow) { await Task.Delay(IdleWait, _stop.Token); continue; }
                if (_start == null && !await Prepare(league)) { await Task.Delay(TimeSpan.FromMinutes(1), _stop.Token); continue; }
                if (!_wanted.TryDequeue(out var item)) { AskAgainTomorrow(); await Task.Delay(IdleWait, _stop.Token); continue; }
                await Answer(league, item.Category, item.Id);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                _log($"Past league prices: {e.Message}");
                try { await Task.Delay(TimeSpan.FromSeconds(30), _stop.Token); } catch (OperationCanceledException) { return; }
            }
        }
    }

    private int _askedOn;

    // Answers are for one day of the league, so let every item be asked about again when the day changes
    private void AskAgainTomorrow()
    {
        if (Day is not { } today || today == _askedOn) return;
        _askedOn = today;
        _asked.Clear();
        _loggedCalls.Clear();
    }

    private async Task<bool> Prepare(string league)
    {
        _known = Read<KnownLeagues>(KnownPath) ?? new KnownLeagues();
        var hardcore = IsHardcore(league);
        var names = _known.Seen.Concat(_tuning.PastLeagues).ToList();
        if (await Download("data/index-state") is { } json)
            names.AddRange(JsonConvert.DeserializeObject<LeagueRoot>(json)?.oldEconomyLeagues?.Select(l => l.name) ?? []);

        var details = await Download(DetailsUrl(league, CurrencyType, ExaltedId)) is { } now ? JsonConvert.DeserializeObject<ItemDetails>(now) : null;
        var start = (details == null ? null : PriceHistory.FirstDate(details)) ?? (_known.Starts.TryGetValue(league, out var saved) ? saved : null);
        if (start == null) return false;

        _known.Starts[league] = start.Value;
        _known.Seen = names.Append(league).Where(n => n != null && !EndlessLeagues.Contains(n)).Distinct().ToList();
        Write(KnownPath, _known);
        if (league != _league) return true; // changed while downloading: the next pass starts again

        _past = _known.Seen.Where(n => n != league && IsHardcore(n) == hardcore).ToArray();
        _askedOn = PriceHistory.DayOf(DateTime.UtcNow, start.Value);
        _start = new StartDate(start.Value);
        _log($"Day {Day} of {league}. Learning prices from: {string.Join(", ", _past)}");
        return true;
    }

    private async Task Answer(string league, string category, string id)
    {
        var histories = new List<Dictionary<int, double>>();
        foreach (var past in _past)
        {
            var prices = await Prices(past, category, id);
            if (prices == null) { _asked.TryRemove(category + "|" + id, out _); return; } // couldn't reach poe.ninja: try this item again later
            histories.Add(prices);
        }

        if (league != _league || Day is not { } today) return;
        var trend = TrendRules.Judge(histories, today, _tuning);
        _answers[category + "|" + id] = (today, trend);
    }

    // Null when poe.ninja couldn't be reached, empty when the item didn't exist in that league
    private async Task<Dictionary<int, double>> Prices(string league, string category, string id)
    {
        var key = league + "|" + id;
        if (_prices.TryGetValue(key, out var known)) return known;
        var path = Path.Join(_folder, Safe(league), Safe(id) + ".json");
        var prices = Read<Dictionary<int, double>>(path);
        if (prices == null)
        {
            if (category.StartsWith(UniqueMark, StringComparison.Ordinal)) prices = await UniquePrices(league, category, id);
            else
            {
                var (found, details) = await Details(league, category, id);
                if (!found) return null;
                prices = details == null ? FromOwnLog(league, id) : await Convert(league, id, details);
            }

            if (prices == null) return null;
            Write(path, prices);
        }

        return _prices[key] = prices;
    }

    private async Task<Dictionary<int, double>> UniquePrices(string league, string category, string id)
    {
        // The Exalted Orb traded every day, so its last price marks the league's last day
        var exalted = await Prices(league, CurrencyType, ExaltedId);
        if (exalted == null) return null;
        var json = await Download($"economy/stash/current/item/history?league={Uri.EscapeDataString(league)}&type={category}&id={id[1..]}");
        if (json == null) return null;
        var points = json == "" ? null : JsonConvert.DeserializeObject<List<UniquePoint>>(json);
        return points is { Count: > 0 } && exalted.Count > 0 ? PriceHistory.OfUnique(points, exalted.Keys.Max()) : FromOwnLog(league, id);
    }

    private async Task<Dictionary<int, double>> Convert(string league, string id, ItemDetails details)
    {
        if (!_known.Starts.TryGetValue(league, out var start))
        {
            if (_tuning.LeagueStarts.TryGetValue(league, out var fixedStart)) start = fixedStart;
            else
            {
                var first = id == ExaltedId ? details : (await Details(league, CurrencyType, ExaltedId)).Details;
                if ((first == null ? null : PriceHistory.FirstDate(first)) is not { } date) return null;
                start = date;
            }

            _known.Starts[league] = start;
            Write(KnownPath, _known);
        }

        var units = new Dictionary<string, Dictionary<int, double>>();
        if (id != ExaltedId && id != ChaosId)
        {
            units["exalted"] = await Prices(league, CurrencyType, ExaltedId);
            units["chaos"] = await Prices(league, CurrencyType, ChaosId);
            if (units.Values.Any(u => u == null)) return null;
        }

        return PriceHistory.InDivines(details, start, units);
    }

    // Found is false only when the site couldn't be reached. An item that didn't exist in that league is found with no details.
    private async Task<(bool Found, ItemDetails Details)> Details(string league, string category, string id)
    {
        var json = await Download(DetailsUrl(league, category, id));
        return json == null ? (false, null) : (true, json == "" ? null : JsonConvert.DeserializeObject<ItemDetails>(json));
    }

    private static string DetailsUrl(string league, string category, string id) =>
        $"economy/exchange/current/details?league={Uri.EscapeDataString(league)}&type={category}&id={Uri.EscapeDataString(id)}";

    // Null when it failed, empty when poe.ninja doesn't have it
    private async Task<string> Download(string url)
    {
        if (_failures >= MaxFailuresInARow) return null;
        var wait = _nextDownload - DateTime.UtcNow;
        if (wait > TimeSpan.Zero) await Task.Delay(wait, _stop.Token);
        _nextDownload = DateTime.UtcNow + BetweenDownloads;
        try
        {
            using var answer = await _web.GetAsync($"{BaseUrl}/{url}", _stop.Token);
            if (answer.StatusCode == HttpStatusCode.NotFound) { _failures = 0; return ""; }
            if (answer.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden) _failures = MaxFailuresInARow;
            else if (answer.IsSuccessStatusCode) { _failures = 0; return await answer.Content.ReadAsStringAsync(_stop.Token); }
            else _failures++;
        }
        catch (Exception) when (!_stop.IsCancellationRequested) { _failures++; }

        if (_failures >= MaxFailuresInARow) _log("Past league prices: poe.ninja isn't answering, so no more downloads until ExileCore2 restarts. Saved prices still work.");
        return null;
    }

    //~~~~~| THIS LEAGUE'S RECORD |~~~~~

    private const string PriceHeader = "date,day,category,id,name,divines,volume_divines";
    private const string CallHeader = "date,day,id,verdict,price_divines,expected_share_kept,past_leagues";

    private string LogPath(string league) => Path.Join(_folder, "log", Safe(league) + "_prices.csv");

    /// <summary>Saves every price once a day. This is what future leagues learn from if poe.ninja drops its history.</summary>
    public void Record(string league, CollectiveApiData data)
    {
        if (string.IsNullOrWhiteSpace(league) || EndlessLeagues.Contains(league) || league != _league || Day is not { } day) return;
        try
        {
            var date = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            lock (_files)
            {
                var path = LogPath(league);
                if (File.Exists(path) && File.ReadLines(path).Last().StartsWith(date, StringComparison.Ordinal)) return;
                var rows = Categories(data).Where(c => c.Data?.LinesByName != null).SelectMany(c => c.Data.LinesByName.Values.Select(x =>
                    string.Join(",", date, day, c.Name, x.Item.DetailsId, '"' + x.Item.Name + '"', Number(x.Line.PrimaryValue / DivineIn(c.Data)), Number(x.Line.VolumePrimaryValue / DivineIn(c.Data)))))
                    .Concat(Uniques(data).Where(c => c.Data?.Lines != null).SelectMany(c => c.Data.Lines.Select(x =>
                        string.Join(",", date, day, c.Name, UniqueId(x.Id), '"' + x.Name + '"', Number(x.PrimaryValue / (c.Data.Core.Primary == "exalted" ? data.DivineToExaltedRate : 1)), "0")))).ToList();
                if (rows.Count > 0) Append(path, PriceHeader, rows);
            }
        }
        catch (Exception e) { _log($"Could not save today's prices: {e.Message}"); }
    }

    /// <summary>Notes what was recommended, once per item per day, so it can be checked against what really happened.</summary>
    public void RecordCall(string id, Trend trend, double divines)
    {
        if (trend.Verdict is not (TrendVerdict.SellNow or TrendVerdict.Hold) || Day is not { } day || !_loggedCalls.TryAdd(id, 0)) return;
        try
        {
            var date = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            lock (_files)
            {
                var path = Path.Join(_folder, "log", Safe(_league) + "_advice.csv");
                var prefix = $"{date},{day},{id},";
                if (File.Exists(path) && File.ReadLines(path).Any(l => l.StartsWith(prefix, StringComparison.Ordinal))) return;
                Append(path, CallHeader, [prefix + string.Join(",", trend.Verdict, Number(divines), Number(trend.Kept), trend.Leagues)]);
            }
        }
        catch (Exception e) { _log($"Could not save the advice log: {e.Message}"); }
    }

    private Dictionary<int, double> FromOwnLog(string league, string id)
    {
        var path = LogPath(league);
        if (!File.Exists(path)) return [];
        var found = new Dictionary<int, double>();
        lock (_files)
        {
            foreach (var line in File.ReadLines(path).Skip(1))
            {
                var start = line.Split(',', 5);
                if (start.Length < 5 || start[3] != id || !int.TryParse(start[1], out var day)) continue;
                var end = line[(line.LastIndexOf('"') + 1)..].Split(',');
                if (end.Length > 1 && double.TryParse(end[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var price) && price > 0) found[day] = price;
            }
        }

        return found;
    }

    private static double DivineIn(ExchangeOverview data) => data.Core.Primary == "exalted" ? data.Lines.FirstOrDefault(l => l.Id == PriceHistory.Divine)?.PrimaryValue ?? double.NaN : 1;

    private static (string Name, ExchangeOverview Data)[] Categories(CollectiveApiData d) =>
    [
        ("Currency", d.Currency), ("Breach", d.Breach), ("Delirium", d.Delirium), ("Essences", d.Essences), ("Runes", d.Runes), ("Ritual", d.Ritual),
        ("Fragments", d.Fragments), ("UncutGems", d.UncutGems), ("Abyss", d.Abyss), ("Expedition", d.Expedition), ("Verisium", d.Verisium),
        ("LineageSupportGems", d.LineageSupportGems), ("SoulCores", d.SoulCores), ("Idols", d.Idols),
    ];

    private static (string Name, StashOverview Data)[] Uniques(CollectiveApiData d) =>
    [
        ("UniqueWeapons", d.Weapons), ("UniqueArmours", d.Armour), ("UniqueAccessories", d.Accessories), ("UniqueFlasks", d.Flasks),
        ("UniqueJewels", d.Jewels), ("UniqueCharms", d.Charms), ("UniqueSanctumRelics", d.SanctumRelics), ("UniqueTablets", d.UniqueTablets),
    ];

    //~~~~~| FILES |~~~~~

    private string KnownPath => Path.Join(_folder, "leagues.json");
    private static bool IsHardcore(string league) => league.StartsWith("HC ", StringComparison.Ordinal);
    private static string Number(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);
    private static string Safe(string name) => string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or ' ' or '(' or ')' ? c : '_'));

    private static void Append(string path, string header, IEnumerable<string> rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.AppendAllLines(path, File.Exists(path) ? rows : rows.Prepend(header));
    }

    private static T Read<T>(string path) where T : class
    {
        try { return File.Exists(path) ? JsonConvert.DeserializeObject<T>(File.ReadAllText(path)) : null; }
        catch (Exception) { return null; } // a half-written file: download it again
    }

    private static void Write(string path, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonConvert.SerializeObject(value));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _web.Dispose();
    }
}
