using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Enums;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;
using ImGuiNET;
using Newtonsoft.Json;
using NinjaPricer.Enums;

namespace NinjaPricer;

public class NinjaPricerSettings : ISettings
{
    public DataSourceSettings DataSourceSettings { get; set; } = new();
    public DebugSettings DebugSettings { get; set; } = new();
    public StashValueSettings StashValueSettings { get; set; } = new();
    public InventoryValueSettings InventoryValueSettings { get; set; } = new();
    public GroundItemSettings GroundItemSettings { get; set; } = new();
    public UniqueIdentificationSettings UniqueIdentificationSettings { get; set; } = new();
    public TradeWindowSettings TradeWindowSettings { get; set; } = new();
    public HoveredItemSettings HoveredItemSettings { get; set; } = new();
    public PriceOverlaySettings PriceOverlaySettings { get; set; } = new();
    public LeagueSpecificSettings LeagueSpecificSettings { get; set; } = new();
    public VisualPriceSettings VisualPriceSettings { get; set; } = new();
    public SoundNotificationSettings SoundNotificationSettings { get; set; } = new();
    public ValuationDisablingSettings ValuationDisablingSettings { get; set; } = new();
    public SellNowSettings SellNowSettings { get; set; } = new();
    public HiddenLootSettings HiddenLootSettings { get; set; } = new();
    public TextSizeSettings TextSizeSettings { get; set; } = new();
    public ToggleNode Enable { get; set; } = new(true);
}

[Submenu(CollapsedByDefault = true)]
public class SellNowSettings
{
    [Menu(null, "Box items in your stash and inventory that fell in price soon after this point in past leagues")]
    public ToggleNode Show { get; set; } = new(true);

    [Menu(null, "Add what past leagues say the price will do next to the hover tooltip")]
    public ToggleNode ShowProjection { get; set; } = new(true);

    [Menu(null, "How many days ahead to look, for the tooltip and the boxes")]
    public RangeNode<int> DaysAhead { get; set; } = new(7, 1, 21);

    [Menu(null, "Say sell when past leagues kept no more than this percentage of the price")]
    public RangeNode<int> SellBelow { get; set; } = new(70, 10, 95);

    [Menu(null, "Say hold when every past league reached at least this percentage of the price")]
    public RangeNode<int> HoldAbove { get; set; } = new(125, 105, 300);

    [Menu(null, "How many past leagues must have data before it says sell or hold")]
    public RangeNode<int> PastLeaguesNeeded { get; set; } = new(2, 1, 4);

    [Menu(null, "Ignore stacks worth less than this, in Exalted Orbs")]
    public RangeNode<float> MinStackValue { get; set; } = new(5, 0, 1000);

    public ColorNode BoxColor { get; set; } = new(Color.FromArgb(0, 255, 70));
    public RangeNode<int> BoxThickness { get; set; } = new(3, 1, 10);
}

/// <summary>Text sizes in pixels, one per part. Prices on ground items have their own scale in the ground item settings.</summary>
[Submenu(CollapsedByDefault = true)]
public class TextSizeSettings
{
    internal const float Default = 22, Min = 10, Max = 60;

    public RangeNode<float> StashItemPrices { get; set; } = new(Default, Min, Max);
    public RangeNode<float> RitualAndShopPrices { get; set; } = new(Default, Min, Max);
    public RangeNode<float> CurrencyExchangePrices { get; set; } = new(Default, Min, Max);
    public RangeNode<float> HoverTooltip { get; set; } = new(Default, Min, Max);
    public RangeNode<float> StashTotal { get; set; } = new(Default, Min, Max);
    public RangeNode<float> InventoryTotal { get; set; } = new(Default, Min, Max);
    public RangeNode<float> TradeWindowTotals { get; set; } = new(Default, Min, Max);
    public RangeNode<float> HiddenLootWarning { get; set; } = new(Default, Min, Max);
}

[Submenu(CollapsedByDefault = true)]
public class HiddenLootSettings
{
    [Menu(null, "Warn when a valuable drop on screen has no label, so your loot filter is hiding it")]
    public ToggleNode Enabled { get; set; } = new(true);

    [Menu(null, "Only warn about drops worth at least this many Exalted Orbs")]
    public RangeNode<float> MinValue { get; set; } = new(10, 0, 10000);

    [Menu(null, "How long the label must be missing first")]
    public RangeNode<float> WaitSeconds { get; set; } = new(1.5f, 0.5f, 10);

    public ToggleNode PlaySound { get; set; } = new(true);
    public ColorNode TextColor { get; set; } = new(Color.FromArgb(255, 80, 80));
}

[Submenu(CollapsedByDefault = true)]
public class DebugSettings
{
    public ToggleNode EnableDebugLogging { get; set; } = new(false);
    public HotkeyNode InspectHoverHotkey { get; set; } = new(Keys.None);

    [JsonIgnore]
    public ButtonNode ResetInspectedItem { get; set; } = new();
}

[Submenu(CollapsedByDefault = true)]
public class DataSourceSettings
{
    [IgnoreMenu]
    public DateTime LastUpdateTime { get; set; } = DateTime.Now;

    public RangeNode<int> ItemUpdatePeriodMs { get; set; } = new(250, 1, 2000);

    public ListNode League { get; set; } = new();

    public ToggleNode SyncCurrentLeague { get; set; } = new(true);

    [JsonIgnore]
    public ButtonNode ReloadPrices { get; set; } = new();

    [JsonProperty("AutoReload_v2")]
    public ToggleNode AutoReload { get; set; } = new(true);

    [Menu(null, "Minutes")]
    public RangeNode<int> ReloadPeriod { get; set; } = new(15, 1, 60);
}

[Submenu(CollapsedByDefault = true)]
public class LeagueSpecificSettings
{
    public ToggleNode ShowRitualWindowPrices { get; set; } = new(true);
    public ToggleNode ShowPurchaseWindowPrices { get; set; } = new(true);

    [Menu(null, "Display chaos equivalent price for items with artifact costs")]
    [JsonProperty("ShowArtifactChaosPricesv2")]
    public ToggleNode ShowArtifactChaosPrices { get; set; } = new(false);
}

[Submenu(CollapsedByDefault = true)]
public class InventoryValueSettings
{
    [Menu(null, "Calculate value for the inventory")]
    public ToggleNode Show { get; set; } = new(true);

    [Menu(null, "Horizontal position of where the value should be drawn")]
    public RangeNode<int> PositionX { get; set; } = new(100, 0, 5000);

    [Menu(null, "Vertical position of where the value should be drawn")]
    public RangeNode<int> PositionY { get; set; } = new(800, 0, 5000);
}

[Submenu(CollapsedByDefault = true)]
public class TradeWindowSettings
{
    public ToggleNode Show { get; set; } = new(true);
    public RangeNode<int> OffsetX { get; set; } = new(0, -2000, 2000);
    public RangeNode<int> OffsetY { get; set; } = new(0, -2000, 2000);
}

[Submenu(CollapsedByDefault = true)]
public class HoveredItemSettings
{
    public ToggleNode Show { get; set; } = new(true);
}

[Submenu(CollapsedByDefault = true)]
public class GroundItemSettings
{
    public ToggleNode PriceHeistRewards { get; set; } = new(true);
    public ToggleNode PriceItemsOnGround { get; set; } = new(true);
    public ToggleNode OnlyPriceUniquesOnGround { get; set; } = new(false);
    public ToggleNode OnlyPriceItemsAboveThreshold { get; set; } = new(false);
    public RangeNode<int> ValueThreshold { get; set; } = new(50, 0, 1000);
    public RangeNode<float> GroundPriceTextScale { get; set; } = new(2, 0, 10);
    public ColorNode GroundPriceBackgroundColor { get; set; } = new(Color.Black);
}

[Submenu(CollapsedByDefault = true)]
public class UniqueIdentificationSettings
{
    [JsonIgnore]
    public ButtonNode RebuildUniqueItemArtMappingBackup { get; set; } = new();

    [Menu(null, "Use if you want to ignore what's in game memory and rely only on your custom/builtin file")]
    public ToggleNode IgnoreGameUniqueArtMapping { get; set; } = new(false);

    public ToggleNode ShowRealUniqueNameOnGround { get; set; } = new(true);
    public ToggleNode OnlyShowRealUniqueNameForValuableUniques { get; set; } = new(false);
    public ToggleNode ShowWarningTextForUnknownUniques { get; set; } = new(true);
    public RangeNode<float> UniqueLabelSize { get; set; } = new(0.8f, 0.1f, 1);

    [Menu(null, "Draw the name background over the whole item label instead of only behind the text")]
    public ToggleNode BackgroundCoversWholeLabel { get; set; } = new(false);
    public ColorNode UniqueItemNameTextColor { get; set; } = new(Color.Black);
    public ColorNode UniqueItemNameBackgroundColor { get; set; } = new(Color.FromArgb(175, 96, 37));
    public ColorNode ValuableUniqueItemNameTextColor { get; set; } = new(Color.FromArgb(175, 96, 37));
    public ColorNode ValuableUniqueItemNameBackgroundColor { get; set; } = new(Color.White);
    public ContentNode<TextNode> ExcludedUniques { get; set; } = new ContentNode<TextNode> { EnableControls = true, UseFlatItems = true, ItemFactory = () => new TextNode("") };
}

[Submenu(CollapsedByDefault = true)]
public class StashValueSettings
{
    private static readonly string[] VerticalLabels = ["Top", "Bottom"];
    private static readonly string[] EdgeLabels = ["Outside", "Inside"];

    public StashValueSettings()
    {
        PriceOverlayStashTabsUi = new CustomNode
        {
            DrawDelegate = () =>
            {
                if (!ImGui.TreeNode("Stash Tab Overlay Types"))
                {
                    return;
                }

                foreach (var typeName in Enum.GetNames<InventoryType>())
                {
                    var layout = EffectivePriceOverlayLayout(typeName);
                    var enabled = layout.Enabled;
                    if (ImGui.Checkbox($"##stash_overlay_{typeName}", ref enabled))
                    {
                        layout.Enabled = enabled;
                        StashTabPriceOverlayPerType[typeName] = layout;
                    }

                    ImGui.SameLine();

                    var v = (int)layout.Vertical;
                    ImGui.SetNextItemWidth(90);
                    if (ImGui.Combo($"##stash_overlay_v_{typeName}", ref v, VerticalLabels, VerticalLabels.Length))
                    {
                        layout.Vertical = (PriceOverlayVertical)v;
                        StashTabPriceOverlayPerType[typeName] = layout;
                    }

                    ImGui.SameLine();
                    var e = (int)layout.Edge;
                    ImGui.SetNextItemWidth(90);
                    if (ImGui.Combo($"##stash_overlay_e_{typeName}", ref e, EdgeLabels, EdgeLabels.Length))
                    {
                        layout.Edge = (PriceOverlayEdge)e;
                        StashTabPriceOverlayPerType[typeName] = layout;
                    }

                    ImGui.SameLine();
                    ImGui.TextUnformatted(typeName);
                }

                ImGui.TreePop();
            }
        };
    }


    [Menu(null, "Calculate value for the current visible stash tab")]
    public ToggleNode Show { get; set; } = new(true);

    [Menu(null, "Horizontal position of where the value should be drawn")]
    public RangeNode<int> PositionX { get; set; } = new(100, 0, 5000);

    [Menu(null, "Vertical position of where the value should be drawn")]
    public RangeNode<int> PositionY { get; set; } = new(100, 0, 5000);

    public RangeNode<int> TopValuedItemCount { get; set; } = new(3, 0, 10);
    public ToggleNode EnableBackground { get; set; } = new(true);
    public ToggleNode IgnoreChatPanel { get; set; } = new(false);
    public Dictionary<string, StashPriceOverlayLayout> StashTabPriceOverlayPerType { get; set; } = [];

    private StashPriceOverlayLayout GetDefaultLayout(string type)
    {
        if (type is nameof(InventoryType.BlightStash)
            or nameof(InventoryType.CurrencyStash)
            or nameof(InventoryType.FragmentStash)
            or nameof(InventoryType.DelveStash)
            or nameof(InventoryType.DeliriumStash))
        {
            return new StashPriceOverlayLayout { Vertical = PriceOverlayVertical.Top, Edge = PriceOverlayEdge.Outside };
        }

        return new StashPriceOverlayLayout { Vertical = PriceOverlayVertical.Bottom, Edge = PriceOverlayEdge.Inside };
    }

    private StashPriceOverlayLayout EffectivePriceOverlayLayout(string typeName)
    {
        return StashTabPriceOverlayPerType.TryGetValue(typeName, out var layout) && layout != null ? layout : GetDefaultLayout(typeName);
    }

    public StashPriceOverlayLayout GetPriceOverlayLayout(InventoryType? inventoryType)
    {
        if (inventoryType == null)
        {
            return GetDefaultLayout(null);
        }

        var key = inventoryType.Value.ToString();
        return EffectivePriceOverlayLayout(key);
    }

    [JsonIgnore]
    [Menu(null, CollapsedByDefault = true)]
    public CustomNode PriceOverlayStashTabsUi { get; set; }

}

[Submenu(CollapsedByDefault = true)]
public class ValuationDisablingSettings
{
    private static readonly Dictionary<string, bool> DefaultValuationDisabledByItemType = new(StringComparer.OrdinalIgnoreCase)
    {
    };

    private static bool DefaultValuationDisabledFor(string typeName) =>
        DefaultValuationDisabledByItemType.TryGetValue(typeName, out var on) && on;

    public ValuationDisablingSettings()
    {
        ItemTypesValuationUi = new CustomNode
        {
            DrawDelegate = () =>
            {
                if (!ImGui.TreeNode("Item types"))
                {
                    return;
                }

                foreach (var type in Enum.GetValues(typeof(ItemTypes)).Cast<ItemTypes>().Where(t => t != ItemTypes.None))
                {
                    var name = type.ToString();
                    var disabled = EffectiveValuationDisabled(name);
                    if (ImGui.Checkbox($"##valuation_off_{name}", ref disabled))
                    {
                        UserTouchedValuationDisabledByItemType[name] = disabled;
                    }

                    ImGui.SameLine();
                    ImGui.TextUnformatted(name);
                }

                ImGui.TreePop();
            }
        };
    }

    [JsonProperty("ValuationDisabledByItemType")]
    public Dictionary<string, bool> UserTouchedValuationDisabledByItemType { get; set; } = [];

    private bool EffectiveValuationDisabled(string typeName) =>
        UserTouchedValuationDisabledByItemType != null && UserTouchedValuationDisabledByItemType.TryGetValue(typeName, out var o) ? o : DefaultValuationDisabledFor(typeName);

    public bool IsValuationDisabled(ItemTypes type) =>
        type != ItemTypes.None && EffectiveValuationDisabled(type.ToString());

    [JsonIgnore]
    [Menu(null, CollapsedByDefault = true)]
    public CustomNode ItemTypesValuationUi { get; set; }
}

public class StashPriceOverlayLayout
{
    public bool Enabled { get; set; } = true;
    public PriceOverlayVertical Vertical { get; set; } = PriceOverlayVertical.Top;
    public PriceOverlayEdge Edge { get; set; } = PriceOverlayEdge.Outside;
}

[Submenu(CollapsedByDefault = true)]
public class PriceOverlaySettings
{
    public ToggleNode Show { get; set; } = new(true);

    [JsonProperty("DoNotDrawWhileAnItemIsHovered2")]
    public ToggleNode DoNotDrawWhileAnItemIsHovered { get; set; } = new(false);

    public RangeNode<int> BoxHeight { get; set; } = new(15, 0, 100);
    
    public ToggleNode ShowUnitValue { get; set; } = new(false);
    
    public RangeNode<float> UnitValueHintThreshold { get; set; } = new(0.9f, 0, 100);

    public ToggleNode ShowAboveMinValueOnly { get; set; } = new(false);

    public RangeNode<float> MinValueForDisplay { get; set; } = new(1, 0, 15000);
}

[Submenu(CollapsedByDefault = true)]
public class VisualPriceSettings
{
    public RangeNode<int> SignificantDigits { get; set; } = new(2, 0, 2);

    [Menu(null, "Somewhat experimental")]
    public ToggleNode ShowPricesInChaos { get; set; } = new ToggleNode(false);
    public ColorNode FontColor { get; set; } = Color.FromArgb(216, 216, 216);
    public ColorNode BackgroundColor { get; set; } = Color.FromArgb(0, 0, 0);
    public RangeNode<int> SemiValuableColorThreshold { get; set; } = new(20, 0, 100000);
    public ColorNode SemiValuableColor { get; set; } = Color.FromArgb(0, 240, 56);
    public RangeNode<int> ValuableColorThreshold { get; set; } = new(50, 0, 100000);
    public ColorNode ValuableColor { get; set; } = Color.FromArgb(238, 130, 145);
    public RangeNode<int> ExtraValuableColorThreshold { get; set; } = new(500, 0, 100000);
    public ColorNode ExtraValuableColor { get; set; } = Color.FromArgb(255, 166, 0);
    public ColorNode ExtraValuableBackgroundColor { get; set; } = Color.FromArgb(89, 0, 255);

    [Menu(null, "Set to 0 to disable")]
    public RangeNode<float> MaximalValueForFractionalDisplay { get; set; } = new(0.2f, 0, 1);
}

[Submenu(CollapsedByDefault = true)]
public class SoundNotificationSettings
{
    [JsonIgnore]
    public CustomNode Information { get; set; } = new CustomNode(() =>
    {
        ImGui.Text($"By default, plays {NinjaPricer.DefaultWav} in the plugin's config directory.\nTo customize sounds per unique, create UniqueName.wav in the same directory");
    });

    [JsonIgnore]
    public ButtonNode OpenConfigDirectory { get; set; } = new ButtonNode();

    public ToggleNode Enabled { get; set; } = new ToggleNode(true);

    [JsonIgnore]
    public ButtonNode ReloadSoundList { get; set; } = new ButtonNode();

    [JsonIgnore]
    [Menu(null, "For debugging your alerts")]
    public ButtonNode ResetEntityNotificationFlags { get; set; } = new ButtonNode();

    public RangeNode<float> Volume { get; set; } = new(1, 0, 2);
    public RangeNode<int> ValueThreshold { get; set; } = new(50, 0, 100000);
    public ToggleNode PlayCustomSoundsIfBelowThreshold { get; set; } = new ToggleNode(true);
}

public enum PriceOverlayVertical
{
    Top,
    Bottom
}

public enum PriceOverlayEdge
{
    Outside,
    Inside
}