using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace NinjaPricer;

/// <summary>One item's day-by-day prices, as poe.ninja sends them.</summary>
public class ItemDetails
{
    [JsonProperty("pairs")]
    public List<PricePair> Pairs { get; set; } = [];
}

/// <summary>What one of the item cost in another currency ("divine", "exalted" or "chaos").</summary>
public class PricePair
{
    [JsonProperty("id")]
    public string Id { get; set; }

    [JsonProperty("history")]
    public List<PricePoint> History { get; set; } = [];
}

public class PricePoint
{
    [JsonProperty("timestamp")]
    public DateTime Timestamp { get; set; }

    [JsonProperty("rate")]
    public double Rate { get; set; }

    [JsonProperty("volumePrimaryValue")]
    public double Volume { get; set; }
}

/// <summary>One day of a unique's price. poe.ninja counts days back from the league's last day.</summary>
public class UniquePoint
{
    [JsonProperty("daysAgo")]
    public int DaysAgo { get; set; }

    [JsonProperty("value")]
    public double Value { get; set; }
}

public static class PriceHistory
{
    public const string Divine = "divine";

    public static int DayOf(DateTime date, DateTime start) => (date.Date - start.Date).Days + 1;

    /// <summary>A unique's daily price in Divine Orbs, by day of the league.</summary>
    public static Dictionary<int, double> OfUnique(IEnumerable<UniquePoint> points, int lastDay) =>
        points.Where(p => p.Value > 0 && lastDay - p.DaysAgo > 0).GroupBy(p => lastDay - p.DaysAgo).ToDictionary(g => g.Key, g => g.First().Value);

    public static DateTime? FirstDate(ItemDetails details) =>
        details.Pairs.SelectMany(p => p.History).Select(h => (DateTime?)h.Timestamp.Date).Min();

    /// <summary>Daily price in Divine Orbs, taken from whichever currency the item traded for most that day.</summary>
    /// <param name="unitInDivines">Daily Divine price of the other currencies, keyed like the pairs ("exalted", "chaos").</param>
    public static Dictionary<int, double> InDivines(ItemDetails details, DateTime start, IReadOnlyDictionary<string, Dictionary<int, double>> unitInDivines)
    {
        var best = new Dictionary<int, (double Price, double Volume)>();
        foreach (var pair in details.Pairs)
        foreach (var point in pair.History)
        {
            var day = DayOf(point.Timestamp, start);
            double unit = 1;
            if (pair.Id != Divine && !(unitInDivines.TryGetValue(pair.Id ?? "", out var units) && units.TryGetValue(day, out unit))) continue;
            var price = point.Rate * unit;
            if (price > 0 && (!best.TryGetValue(day, out var known) || point.Volume > known.Volume)) best[day] = (price, point.Volume);
        }

        return best.ToDictionary(x => x.Key, x => x.Value.Price);
    }
}
