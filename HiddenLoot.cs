using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;

namespace NinjaPricer;

/// <summary>Warns about valuable drops on screen that have no label, which means the loot filter is hiding them.</summary>
public class HiddenLoot(NinjaPricer plugin, string logPath)
{
    private const float ScreenMargin = 60f; // the game drops labels near the edges
    private static readonly TimeSpan CheckEvery = TimeSpan.FromMilliseconds(250);

    private class Drop
    {
        public CustomItem Item;
        public DateTime? MissingSince;
        public bool HadLabel, Alerted;
    }

    private readonly Dictionary<uint, Drop> _drops = new();
    private List<(Entity Entity, Drop Drop)> _hidden = [];
    private DateTime _nextCheck;

    public void Clear()
    {
        _drops.Clear();
        _hidden = [];
    }

    public void Draw()
    {
        var settings = plugin.Settings.HiddenLootSettings;
        var game = plugin.GameController;
        var ui = game.IngameState.IngameUi;
        if (!settings.Enabled || game.Area?.CurrentArea is null or { IsTown: true } or { IsHideout: true }) return;

        // Labels can't be trusted while a window covers the screen, so start the wait again
        if (ui.FullscreenPanels.Any(x => x.IsVisible) || ui.OpenLeftPanel is { IsVisible: true } || ui.OpenRightPanel is { IsVisible: true })
        {
            foreach (var drop in _drops.Values) drop.MissingSince = null;
            _hidden = [];
            return;
        }

        if (DateTime.Now >= _nextCheck)
        {
            _nextCheck = DateTime.Now + CheckEvery;
            Check();
        }

        using var size = plugin.UseTextSize(plugin.Settings.TextSizeSettings.HiddenLootWarning);
        foreach (var (entity, drop) in _hidden)
        {
            if (!entity.IsValid) continue;
            var text = $"FILTER HID THIS: {Describe(drop.Item)}";
            plugin.Graphics.DrawTextWithBackground(text, game.IngameState.Camera.WorldToScreen(entity.Pos), settings.TextColor, FontAlign.Center, Color.Black);
        }
    }

    private void Check()
    {
        var settings = plugin.Settings.HiddenLootSettings;
        var game = plugin.GameController;
        var labelled = game.IngameState.IngameUi.ItemsOnGroundLabelElement.VisibleGroundItemLabels.Where(l => l.Entity != null).Select(l => l.Entity.Id).ToHashSet();
        foreach (var id in labelled)
            if (_drops.TryGetValue(id, out var seen)) seen.HadLabel = true;
            else _drops[id] = new Drop { HadLabel = true };

        var hidden = new List<(Entity, Drop)>();
        if (!game.EntityListWrapper.ValidEntitiesByType.TryGetValue(EntityType.WorldItem, out var items)) { _hidden = hidden; return; }
        foreach (var entity in items.ToList())
        {
            if (_drops.TryGetValue(entity.Id, out var drop) && drop.HadLabel) continue;
            if (!entity.IsValid || !OnScreen(entity)) { if (drop != null) drop.MissingSince = null; continue; }
            if (drop == null)
            {
                if (!entity.TryGetComponent<WorldItem>(out var world) || world.AllocatedToSomeoneElse || world.ItemEntity is not { IsValid: true } inside) continue;
                drop = _drops[entity.Id] = new Drop { Item = plugin.PriceGroundItem(inside) };
            }

            if (drop.Item.PriceData.MaxChaosValue < settings.MinValue) continue;
            drop.MissingSince ??= DateTime.Now;
            if (DateTime.Now - drop.MissingSince < TimeSpan.FromSeconds(settings.WaitSeconds)) continue;
            hidden.Add((entity, drop));
            if (drop.Alerted) continue;
            drop.Alerted = true;
            if (settings.PlaySound) plugin.PlayDefaultSound();
            Log(drop.Item);
        }

        _hidden = hidden;
    }

    private bool OnScreen(Entity entity)
    {
        var window = plugin.GameController.Window.GetWindowRectangleTimeCache;
        Vector2 at = plugin.GameController.IngameState.Camera.WorldToScreen(entity.Pos);
        return at.X > ScreenMargin && at.Y > ScreenMargin && at.X < window.Width - ScreenMargin && at.Y < window.Height - ScreenMargin;
    }

    private static string Name(CustomItem item) => item.UniqueNameCandidates.Count > 0 ? string.Join(" / ", item.UniqueNameCandidates) : item.ToString();

    private static string Describe(CustomItem item) =>
        $"{Name(item)}{(item.CurrencyInfo.StackSize > 1 ? " x" + item.CurrencyInfo.StackSize : "")} ({item.PriceData.MaxChaosValue.ToString("0.#", CultureInfo.InvariantCulture)} ex)";

    private void Log(CustomItem item)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath));
            var row = string.Join(",", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), '"' + Name(item) + '"', '"' + item.BaseName + '"', item.ClassName, item.Rarity,
                item.CurrencyInfo.StackSize, item.PriceData.MaxChaosValue.ToString("0.##", CultureInfo.InvariantCulture));
            File.AppendAllLines(logPath, File.Exists(logPath) ? [row] : ["time,name,base,class,rarity,stack,exalts", row]);
        }
        catch (IOException e) { plugin.LogError($"Could not save the hidden loot log: {e.Message}"); }
    }
}
