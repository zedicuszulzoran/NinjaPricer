using System;
using System.Collections.Generic;
using System.Linq;

namespace NinjaPricer;

public enum TrendVerdict
{
    Unknown,
    Steady,
    SellNow,
    Hold,
}

/// <summary>The numbers behind the green "sell now" boxes. Change them in trends.json.</summary>
public class TrendTuning
{
    /// <summary>How many days ahead to look.</summary>
    public int HorizonDays { get; set; } = 7;

    /// <summary>Sell when the average past league kept no more than this share of the price.</summary>
    public double SellAtOrBelow { get; set; } = 0.7;

    /// <summary>Never sell when any single past league kept more than this share.</summary>
    public double SellNoLeagueAbove { get; set; } = 0.9;

    /// <summary>Call it a hold when every past league grew to at least this share.</summary>
    public double HoldAtOrAbove { get; set; } = 1.25;

    /// <summary>How many past leagues must have data for that day.</summary>
    public int MinLeagues { get; set; } = 2;

    /// <summary>Leagues whose early prices are missing, so the first price isn't day 1. League name to start date.</summary>
    public Dictionary<string, DateTime> LeagueStarts { get; set; } = [];

    /// <summary>Past leagues to learn from even if poe.ninja stops listing them.</summary>
    public List<string> PastLeagues { get; set; } = [];
}

/// <param name="Kept">Average share of the price left after the horizon: 0.6 means it fell 40%.</param>
/// <param name="Low">The worst single league's share, and High the best.</param>
public record Trend(TrendVerdict Verdict, double Kept, int Leagues, int Agreeing, double Low = 1, double High = 1)
{
    public static readonly Trend None = new(TrendVerdict.Unknown, 1, 0, 0);
}

/// <summary>Works out what an item did next in past leagues. Knows nothing about the game, so it can be tested on its own.</summary>
public static class TrendRules
{
    /// <summary>Days either side of the target that are averaged, so one odd day can't decide it.</summary>
    private const int Smooth = 1;

    /// <param name="leagues">One price list per past league: day of the league to price in Divine Orbs.</param>
    public static Trend Judge(IEnumerable<IReadOnlyDictionary<int, double>> leagues, int day, TrendTuning tuning)
    {
        var kept = leagues.Select(prices => Kept(prices, day, tuning.HorizonDays)).Where(x => x != null).Select(x => x.Value).ToList();
        if (kept.Count == 0) return Trend.None;

        var average = Math.Exp(kept.Average(Math.Log));
        // Too few leagues to advise selling or holding, but still enough for an estimate that says what it rests on
        var verdict = kept.Count < tuning.MinLeagues ? TrendVerdict.Unknown
            : average <= tuning.SellAtOrBelow && kept.Max() <= tuning.SellNoLeagueAbove ? TrendVerdict.SellNow
            : kept.Min() >= tuning.HoldAtOrAbove ? TrendVerdict.Hold
            : TrendVerdict.Steady;
        return new Trend(verdict, average, kept.Count, kept.Count(x => x < 1 == average < 1), kept.Min(), kept.Max());
    }

    /// <summary>"Next 7 days: about -35% (2.1d to 1.4d)". Measured in Divine Orbs, because Exalted Orbs lose value themselves.</summary>
    public static string Forecast(Trend trend, int days, double divines)
    {
        if (trend.Leagues == 0) return $"Next {days} days: no past league data";
        static string Change(double kept) => $"{Math.Round((kept - 1) * 100):+#;-#;0}%";
        var price = divines >= 0.1 ? $" ({divines:0.##}d to {divines * trend.Kept:0.##}d)" : " in divines";
        var basis = trend.Leagues == 1 ? "From 1 past league only, so a rough guess" : $"From {trend.Leagues} past leagues: {Change(trend.Low)} to {Change(trend.High)}";
        return $"Next {days} days: about {Change(trend.Kept)}{price}\n{basis}";
    }

    private static double? Kept(IReadOnlyDictionary<int, double> prices, int day, int horizon)
    {
        double? now = Around(prices, day), later = Around(prices, day + horizon);
        return now > 0 && later > 0 ? later / now : null;
    }

    private static double? Around(IReadOnlyDictionary<int, double> prices, int day)
    {
        var near = Enumerable.Range(day - Smooth, Smooth * 2 + 1).Where(prices.ContainsKey).Select(d => prices[d]).Order().ToList();
        if (near.Count == 0) return null;
        var middle = near.Count / 2;
        return near.Count % 2 == 1 ? near[middle] : (near[middle - 1] + near[middle]) / 2;
    }
}
