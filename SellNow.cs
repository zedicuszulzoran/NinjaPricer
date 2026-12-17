using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements.InventoryElements;
using ExileCore2.PoEMemory.Models;
using Newtonsoft.Json;
using NinjaPricer.Enums;

namespace NinjaPricer;

/// <summary>Green boxes around things whose price fell soon after this point in past leagues.</summary>
public partial class NinjaPricer
{
    private const string TuningFile = "trends.json";
    private const string ExaltedOrb = "Exalted Orb", ExaltedOrbId = "exalted-orb", DivineOrb = "Divine Orb";

    private LeagueTrends _trends;
    private TrendTuning _tuning;
    private HiddenLoot _hiddenLoot;

    private void InitialiseTrends()
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(TuningFile)
            ?? throw new FileNotFoundException(TuningFile + " is not built into the plugin"));
        var tuning = JsonConvert.DeserializeObject<TrendTuning>(reader.ReadToEnd());
        var folder = Path.Join(ConfigDirectory, "trends");
        _tuning = tuning;
        ReadTuning();
        _trends = new LeagueTrends(folder, tuning, LogMessage);
        var s = Settings.SellNowSettings;
        void Changed(object sender, int value) { ReadTuning(); _trends?.Rethink(); }
        s.DaysAhead.OnValueChanged += Changed;
        s.SellBelow.OnValueChanged += Changed;
        s.HoldAbove.OnValueChanged += Changed;
        s.PastLeaguesNeeded.OnValueChanged += Changed;
        _hiddenLoot = new HiddenLoot(this, Path.Join(folder, "log", "hidden_loot.csv"));
        _downloader.Updated = _trends.Record;
        GameController.PluginBridge.SaveMethod("NinjaPrice.GetTrendText", (BaseItemType type) => TrendText(new CustomItem(type)));
        GameController.PluginBridge.SaveMethod("NinjaPrice.GetSellNow", (string name, int count) => SellNowText(name, count));
        GameController.PluginBridge.SaveMethod("NinjaPrice.GetStashSquares", StashSquares);
        GameController.PluginBridge.SaveMethod("NinjaPrice.GetShareKept", (string name) => ShareKept(name));
        GameController.PluginBridge.SaveMethod("NinjaPrice.GetLeagueDay", () => _trends.Day ?? 0);
    }

    private void ReadTuning()
    {
        var s = Settings.SellNowSettings;
        _tuning.HorizonDays = s.DaysAhead.Value;
        _tuning.SellAtOrBelow = s.SellBelow.Value / 100d;
        _tuning.HoldAtOrAbove = s.HoldAbove.Value / 100d;
        _tuning.MinLeagues = s.PastLeaguesNeeded.Value;
    }

    // Plugins are unloaded and loaded again while the HUD runs, so the background downloads must stop with them
    public override void OnUnload()
    {
        _trends?.Dispose();
        base.OnUnload();
    }

    public override void Dispose()
    {
        _trends?.Dispose();
        base.Dispose();
    }

    private static string TrendCategory(ItemTypes type) => type switch
    {
        ItemTypes.Currency => "Currency",
        ItemTypes.Essence => "Essences",
        ItemTypes.Fragment => "Fragments",
        ItemTypes.SkillGem => "LineageSupportGems",
        ItemTypes.UncutGem => "UncutGems",
        ItemTypes.Omen => "Ritual",
        ItemTypes.Catalyst => "Breach",
        ItemTypes.Delirium => "Delirium",
        ItemTypes.Rune => "Runes",
        ItemTypes.Ultimatum => "SoulCores",
        ItemTypes.Idol => "Idols",
        ItemTypes.Expedition => "Expedition",
        ItemTypes.Abyss => "Abyss",
        ItemTypes.Verisium => "Verisium",
        ItemTypes.UniqueWeapon => "UniqueWeapons",
        ItemTypes.UniqueArmour => "UniqueArmours",
        ItemTypes.UniqueAccessory => "UniqueAccessories",
        ItemTypes.UniqueFlask => "UniqueFlasks",
        ItemTypes.UniqueJewel => "UniqueJewels",
        ItemTypes.UniqueCharm => "UniqueCharms",
        ItemTypes.Relic => "UniqueSanctumRelics",
        ItemTypes.UniqueTablet => "UniqueTablets",
        _ => null, // ordinary tablets: poe.ninja has no matching history
    };

    private Trend TrendOf(CustomItem item)
    {
        if (_trends == null || item.BaseName == DivineOrb) return Trend.None; // prices are measured in Divines, so they can't fall
        var category = TrendCategory(item.ItemType);
        bool unique = category?.StartsWith("Unique", StringComparison.Ordinal) == true;
        var id = unique ? item.PriceData.UniqueHistoryId : item.BaseName == ExaltedOrb ? ExaltedOrbId : item.PriceData.DetailsId;
        var trend = _trends.Get(category, id);
        if (DivinePrice > 0) _trends.RecordCall(id, trend, item.PriceData.MinChaosValue / item.CurrencyInfo.StackSize / DivinePrice);
        return trend;
    }

    /// <summary>"SELL|..." or "HOLD|..." with the reason, or an empty string when past leagues don't agree.</summary>
    private string TrendText(CustomItem item)
    {
        if (CollectedData == null) return "";
        GetValue(item);
        return Describe(TrendOf(item));
    }

    private Dictionary<string, BaseItemType> _basesByName;

    /// <summary>
    /// For ExchangeHelper: "value|share lost|why" when this many of an item would get a green box, or an empty string.
    /// The value is for all of them, in Exalted Orbs.
    /// </summary>
    private string SellNowText(string name, int count)
    {
        if (CollectedData == null || count <= 0 || ItemNamed(name) is not { } item) return "";
        double value = item.PriceData.MinChaosValue * count;
        var trend = TrendOf(item);
        return item.ItemType != ItemTypes.None && value >= Settings.SellNowSettings.MinStackValue && trend.Verdict == TrendVerdict.SellNow
            ? FormattableString.Invariant($"{value}|{1 - trend.Kept}|{Describe(trend).Split('|')[1]}") : "";
    }

    /// <summary>
    /// For ExchangeHelper: the share of its price, in Divine Orbs, that an item kept over the days ahead in past leagues.
    /// 0.6 means it fell 40%. 0 when too few leagues have data, or it's still downloading, so ask again later.
    /// </summary>
    private double ShareKept(string name)
    {
        if (name == DivineOrb) return 1;
        if (CollectedData == null || ItemNamed(name) is not { } item) return 0;
        var trend = TrendOf(item);
        return trend.Leagues >= _tuning.MinLeagues ? trend.Kept : 0;
    }

    private CustomItem ItemNamed(string name)
    {
        _basesByName ??= GameController.Files.BaseItemTypes.Contents.Values.Where(b => !string.IsNullOrEmpty(b.BaseName)).GroupBy(b => b.BaseName).ToDictionary(g => g.Key, g => g.First());
        if (!_basesByName.TryGetValue(name, out var type)) return null;
        var item = new CustomItem(type);
        GetValue(item);
        return item;
    }

    private string Describe(Trend trend) => trend.Verdict switch
    {
        TrendVerdict.SellNow => $"SELL|Fell about {1 - trend.Kept:P0} over {Ahead} in {trend.Agreeing} of {trend.Leagues} past leagues",
        TrendVerdict.Hold => $"HOLD|Rose about {trend.Kept - 1:P0} over {Ahead} in {trend.Agreeing} of {trend.Leagues} past leagues",
        _ => "",
    };

    private string Ahead => _tuning.HorizonDays == 7 ? "the next week" : $"the next {_tuning.HorizonDays} days";

    // For the price tooltip: what past leagues say this will be worth later
    private string ProjectionText()
    {
        if (!Settings.SellNowSettings.ShowProjection || TrendCategory(HoveredItem.ItemType) == null || HoveredItem.BaseName == DivineOrb) return null;
        return TrendRules.Forecast(TrendOf(HoveredItem), _tuning.HorizonDays, DivinePrice > 0 ? HoveredItem.PriceData.MinChaosValue / DivinePrice : 0);
    }

    // For the price tooltip
    private string HoveredTrendText()
    {
        if (!Settings.SellNowSettings.Show) return null;
        var parts = Describe(TrendOf(HoveredItem)).Split('|');
        return parts.Length < 2 ? null : $"\n{(parts[0] == "SELL" ? "SELL NOW" : "HOLD")}: {parts[1]}";
    }

    private void DrawSellNowBoxes()
    {
        if (!Settings.SellNowSettings.Show) return;
        if (StashPanel.IsVisible) DrawSellNowBoxes(ItemsToDrawList);
        if (InventoryPanel.IsVisible) DrawSellNowBoxes(InventoryItemsToDrawList);
    }

    // What the exchange pays. Shards are normally valued as a part of the full orb, but they sell for less than that on their own.
    // A shard that isn't listed comes back as an empty pair rather than null, so check the line itself
    private double SellValue(CustomItem item) =>
        item.CurrencyInfo.IsShard && CollectedData?.Currency?.LinesByName.GetValueOrDefault(item.BaseName) is { Line: not null } own
            ? item.CurrencyInfo.StackSize * own.Line.PrimaryValue * CollectedData.Currency.PrimaryToExaltedRate
            : item.PriceData.MinChaosValue;

    // The one place that decides what's green, so what's drawn and what ExchangeHelper sells are always the same
    private IEnumerable<CustomItem> Green(IEnumerable<CustomItem> items) =>
        items.Where(i => i.ItemType != ItemTypes.None && SellValue(i) >= Settings.SellNowSettings.MinStackValue && TrendOf(i).Verdict == TrendVerdict.SellNow);

    /// <summary>
    /// For ExchangeHelper: the green squares in the stash tab that's open. The value is for the whole stack, in Exalted Orbs.
    /// Counts are read fresh, because the prices are only worked out again every so often. Uniques can't go on the exchange.
    /// </summary>
    private List<(Element Square, string Name, int Count, double Value, double Lost, string Why)> StashSquares()
    {
        var squares = new List<(Element, string, int, double, double, string)>();
        if (CollectedData == null || !Settings.SellNowSettings.Show || StashPanel is not { IsVisible: true }) return squares;
        foreach (var item in Green(ItemsToDrawList))
        {
            if (TrendCategory(item.ItemType)?.StartsWith("Unique", StringComparison.Ordinal) == true) continue;
            if (item.Element is not NormalInventoryItem { IsVisible: true, Item: { } now } || now.Path != item.Path) continue;
            int count = now.TryGetComponent<Stack>(out var stack) ? stack.Size : 1;
            if (count <= 0) continue;
            var trend = TrendOf(item);
            squares.Add((item.Element, item.BaseName, count, SellValue(item) / Math.Max(1, item.CurrencyInfo.StackSize) * count, 1 - trend.Kept, Describe(trend).Split('|')[1]));
        }
        return squares;
    }

    private void DrawSellNowBoxes(IEnumerable<CustomItem> items)
    {
        foreach (var item in Green(items))
        {
            var box = item.Element.GetClientRect();
            if (HoveredItemTooltipRect?.Intersects(box) ?? false) continue;
            Graphics.DrawFrame(box, Settings.SellNowSettings.BoxColor, Settings.SellNowSettings.BoxThickness.Value);
        }
    }
}
