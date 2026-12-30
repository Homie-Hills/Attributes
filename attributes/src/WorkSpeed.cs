using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace GawdAwful.Attributes;

public sealed partial class AttributesMod
{
    enum BreakWork { None, Mining, Woodcutting, Digging }

    static BreakWork ClassifyBreakWork(EnumTool? tool, EnumBlockMaterial material)
    {
        if (tool is EnumTool.Pickaxe or EnumTool.Drill && material is EnumBlockMaterial.Stone or EnumBlockMaterial.Ore or EnumBlockMaterial.Metal)
            return BreakWork.Mining;
        if (tool == EnumTool.Axe && material == EnumBlockMaterial.Wood)
            return BreakWork.Woodcutting;
        if (tool == EnumTool.Shovel && material is EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand or EnumBlockMaterial.Snow)
            return BreakWork.Digging;
        return BreakWork.None;
    }

    static bool IsBuildingMaterial(Block block) =>
        block.BlockMaterial is EnumBlockMaterial.Wood or EnumBlockMaterial.Stone or EnumBlockMaterial.Brick
            or EnumBlockMaterial.Soil or EnumBlockMaterial.Ceramic or EnumBlockMaterial.Metal;

    static bool IsMachinery(Block block, BlockEntity entity) =>
        block is BlockMPBase || entity is BlockEntityQuern || entity?.GetBehavior<BEBehaviorMPBase>() != null;

    static float WorkSpeed(EntityPlayer player) => Math.Max(1, player.Stats.GetBlended(StrengthWorkSpeedStat));

    static void StrengthBreakingSpeed(CollectibleObject __instance, IItemStack itemstack, BlockSelection blockSel, Block block,
        IPlayer forPlayer, ref float __result)
    {
        var player = forPlayer?.Entity;
        if (player?.World.Side != EnumAppSide.Client || forPlayer.WorldData.CurrentGameMode != EnumGameMode.Survival
            || itemstack is not ItemStack stack || blockSel == null || block == null || __result <= 0) return;

        float speed = WorkSpeed(player);
        if (speed <= 1) return;

        ItemSlot held = forPlayer.InventoryManager.ActiveHotbarSlot;
        var tool = __instance.GetTool(held?.Itemstack == stack ? held : new DummySlot(stack));
        var material = block.GetBlockMaterial(player.World.BlockAccessor, blockSel.Position);
        if (ClassifyBreakWork(tool, material) != BreakWork.None)
            __result *= speed;
    }

    sealed class SuccessfulPlacement { public long Time; }

    static readonly ConditionalWeakTable<SystemMouseInWorldInteractions, SuccessfulPlacement> Placements = new();
    static readonly AccessTools.FieldRef<SystemMouseInWorldInteractions, long> LastBuildTime =
        AccessTools.FieldRefAccess<SystemMouseInWorldInteractions, long>("lastbuildMilliseconds");

    static void RecordPlacement(SystemMouseInWorldInteractions __instance, ClientMain ___game, BlockSelection blockSelection,
        bool __result)
    {
        if (!__result || ___game.Player?.WorldData.CurrentGameMode != EnumGameMode.Survival) return;
        var accessor = ___game.BlockAccessor;
        var block = accessor.GetBlock(blockSelection.Position);
        // The shared repeat timer also gates right-click interactions. Only a completed build can shorten the next cycle.
        var placement = Placements.GetOrCreateValue(__instance);
        placement.Time = IsBuildingMaterial(block) && !IsMachinery(block, accessor.GetBlockEntity(blockSelection.Position))
            ? LastBuildTime(__instance)
            : -1;
    }

    static float ConstructionRepeatDelay(SystemMouseInWorldInteractions input, ClientMain game)
    {
        float delay = VanillaRepeatDelay(input, game);
        if (!game.InWorldMouseState.Right || game.InWorldMouseState.Left || game.InWorldMouseState.Middle
            || !Placements.TryGetValue(input, out var placement) || placement.Time != LastBuildTime(input)) return delay;
        var player = game.Player;
        if (player?.WorldData.CurrentGameMode != EnumGameMode.Survival
            || player.InventoryManager.ActiveHotbarSlot.Itemstack?.Block is not Block block
            || !IsBuildingMaterial(block) || IsMachinery(block, null)) return delay;
        return delay / WorkSpeed(player.Entity);
    }
}
