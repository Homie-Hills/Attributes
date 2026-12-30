using System;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.Common;

namespace GawdAwful.Attributes;

public sealed partial class AttributesMod
{
    static readonly Action<InventoryCraftingGrid> FindRecipe =
        AccessTools.MethodDelegate<Action<InventoryCraftingGrid>>(
            AccessTools.Method(typeof(InventoryCraftingGrid), "FindMatchingRecipe"));

    ITreeAttribute previousGates;
    double previousIntelligence;

    static void EnforceRecipeGate(GridRecipe __instance, IPlayer forPlayer, ref bool __result)
    {
        if (__result) __result = AllowsRecipe(forPlayer, __instance);
    }

    static bool AllowsRecipe(IPlayer player, GridRecipe recipe)
    {
        if (player?.Entity == null || recipe?.Output?.Code == null
            || player.WorldData.CurrentGameMode == EnumGameMode.Creative) return true;
        var gates = player.Entity.WatchedAttributes.GetTreeAttribute(GatesKey);
        if (gates == null || gates.Count == 0) return true;
        var output = recipe.Output.ResolvedItemStack?.Collectible.Code ?? recipe.Output.Code;
        double intelligence = Points(player.Entity, Skill.Intelligence);
        foreach (var rule in gates)
        {
            if (rule.Value is DoubleAttribute threshold && intelligence < threshold.value
                && WildcardUtil.Match(new AssetLocation(rule.Key), output)) return false;
        }
        return true;
    }

    static void RefreshCrafting(IPlayer player)
    {
        var grid = player?.InventoryManager?.GetOwnInventory("craftinggrid") as InventoryCraftingGrid;
        if (grid != null && grid[grid.Count - 1] is ItemSlotCraftingOutput { hasLeftOvers: false })
            FindRecipe(grid);
    }

    void PatchCrafting()
    {
        Patch(typeof(InventoryCraftingGrid), nameof(InventoryCraftingGrid.ActivateSlot), prefix: nameof(ValidateGrid));
        Patch(typeof(ItemSlotCraftingOutput), nameof(ItemSlotCraftingOutput.TryPutIntoNoEvent), prefix: nameof(ValidateOutput));
        Patch(typeof(InventoryCraftingGrid), "ConsumeIngredients", postfix: nameof(Crafted));
    }

    static void ValidateGrid(InventoryCraftingGrid __instance, int slotId)
    {
        if (__instance.Api.Side == EnumAppSide.Server && slotId == __instance.Count - 1
            && __instance[slotId] is ItemSlotCraftingOutput { hasLeftOvers: false }
            && !AllowsRecipe(__instance.Player, __instance.MatchingRecipe))
            FindRecipe(__instance);
    }

    static bool ValidateOutput(ItemSlotCraftingOutput __instance)
    {
        var grid = (InventoryCraftingGrid)__instance.Inventory;
        return grid.Api.Side != EnumAppSide.Server || __instance.hasLeftOvers
            || AllowsRecipe(grid.Player, grid.MatchingRecipe);
    }

    static void Crafted(InventoryCraftingGrid __instance, GridRecipe __result)
    {
        var player = __instance.Player?.Entity;
        if (__result != null && Training(player))
        {
            var mod = ServerFor(player);
            mod.Gain(player, Skill.Intelligence, mod.config.Experience.GridCraft);
        }
    }

    void UpdateClient(EntityPlayer player)
    {
        if (player == null) return;
        var gates = player.WatchedAttributes.GetTreeAttribute(GatesKey);
        double points = Points(player, Skill.Intelligence);
        bool refresh = !ReferenceEquals(gates, previousGates);
        if (!refresh && gates != null && points != previousIntelligence)
        {
            foreach (var rule in gates)
            {
                if (rule.Value is DoubleAttribute threshold
                    && (previousIntelligence >= threshold.value) != (points >= threshold.value))
                {
                    refresh = true;
                    break;
                }
            }
        }
        previousGates = gates;
        previousIntelligence = points;
        if (refresh) RefreshCrafting(player.Player);
        if (dialog.IsOpened()) dialog.Update(player);
    }

    sealed class AttributeDialog : GuiDialog
    {
        readonly string[] last = new string[Skills.Length];
        string lastHunger;
        public override string ToggleKeyCombinationCode => null;

        internal AttributeDialog(ICoreClientAPI api) : base(api)
        {
            var bounds = ElementBounds.Fixed(0, 0, 452, 370).WithAlignment(EnumDialogArea.CenterMiddle);
            var content = api.Gui.CreateCompo(Id, bounds)
                .AddShadedDialogBG(ElementBounds.Fixed(0, 0, 452, 370))
                .AddDialogTitleBar(Lang.Get(Id + ":title"), () => TryClose(), bounds: ElementBounds.Fixed(0, 0, 452, 29));
            for (int i = 0; i < Skills.Length; i++)
            {
                string name = Skills[i].ToString().ToLowerInvariant();
                int y = 38 + 54 * i;
                content.AddDynamicText("", CairoFont.WhiteSmallishText(), ElementBounds.Fixed(16, y, 420, 26), "points-" + i);
                content.AddStaticText(Lang.Get(Id + ":" + name + "-actions"), CairoFont.WhiteSmallText(),
                    ElementBounds.Fixed(16, y + 25, 420, 24));
            }
            content.AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(16, 304, 420, 25), "hunger");
            content.AddStaticText(Lang.Get(Id + ":recipe-help"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(16, 330, 420, 25));
            SingleComposer = content.Compose();
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            if (capi.World.Player?.Entity is EntityPlayer player) Update(player);
        }

        internal void Update(EntityPlayer player)
        {
            for (int i = 0; i < Skills.Length; i++)
            {
                string text = DescribeSkill(player, Skills[i]);
                if (last[i] == text) continue;
                last[i] = text;
                SingleComposer.GetDynamicText("points-" + i).SetNewText(text);
            }
            double loss = player.WatchedAttributes.GetDouble(HungerLossKey);
            string hunger = loss > 0 && IsHungry(player, player.WatchedAttributes.GetDouble(HungerThresholdKey))
                ? Lang.Get(Id + ":hungry", loss.ToString("0.##"))
                : "";
            if (lastHunger == hunger) return;
            lastHunger = hunger;
            SingleComposer.GetDynamicText("hunger").SetNewText(hunger);
        }

        internal void Stop(long listener)
        {
            if (listener != 0) capi.Event.UnregisterGameTickListener(listener);
            Dispose();
        }
    }
}
