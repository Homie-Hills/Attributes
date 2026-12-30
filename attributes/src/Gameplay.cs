using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace GawdAwful.Attributes;

public sealed partial class AttributesMod
{
    void Patch(Type type, string method, string prefix = null, string postfix = null, string finalizer = null)
    {
        HarmonyMethod Handler(string name) => name == null ? null : new HarmonyMethod(typeof(AttributesMod), name);
        harmony.Patch(AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.FullName, method),
            Handler(prefix), Handler(postfix), finalizer: Handler(finalizer));
    }

    void PatchGameplay()
    {
        Patch(typeof(EntityBehaviorHealth), nameof(EntityBehaviorHealth.OnEntityReceiveDamage), nameof(AdjustDamage), nameof(AfterDamage));
        Patch(typeof(EntityBehaviorHealth), "ApplyRegenAndHunger", nameof(BeforeRegen), nameof(AfterRegen));
        Patch(typeof(BlockCrop), nameof(BlockCrop.GetDrops), nameof(BoostCrops));
        Patch(typeof(BlockEntityFarmland), nameof(BlockEntityFarmland.TryPlant), postfix: nameof(Planted));
        Patch(typeof(BlockBehaviorHarvestable), nameof(BlockBehaviorHarvestable.OnBlockInteractStop), nameof(BeforeForage), nameof(Foraged));
        Patch(typeof(EntityBehaviorHarvestable), nameof(EntityBehaviorHarvestable.SetHarvested), nameof(BeforeButcher), nameof(Butchered));
        Patch(typeof(BlockEntityTrough), "OnInteract", postfix: nameof(FilledTrough));
        Patch(typeof(EntityBehaviorMilkable), nameof(EntityBehaviorMilkable.MilkingComplete), nameof(BeforeMilk), nameof(Milked), nameof(RestoreMilk));
        Patch(typeof(BlockEntityAnvil), nameof(BlockEntityAnvil.CheckIfFinished), nameof(BeforeSmith), nameof(Smithed));
        Patch(typeof(BlockEntityIngotMold), "TryTakeIngot", postfix: nameof(TookCasting));
        Patch(typeof(BlockEntityToolMold), "TryTakeContents", postfix: nameof(TookCasting));
        PatchMachinery();
    }

    static readonly MethodInfo RepeatDelayMethod =
        AccessTools.DeclaredMethod(typeof(SystemMouseInWorldInteractions), "BuildRepeatDelay");
    static readonly System.Func<SystemMouseInWorldInteractions, ClientMain, float> VanillaRepeatDelay =
        AccessTools.MethodDelegate<System.Func<SystemMouseInWorldInteractions, ClientMain, float>>(RepeatDelayMethod);

    void PatchRepeatSpeeds()
    {
        var inputType = typeof(SystemMouseInWorldInteractions);
        var replaceRepeatDelay = new HarmonyMethod(typeof(AttributesMod), nameof(ReplaceRepeatDelay));
        harmony.Patch(AccessTools.DeclaredMethod(inputType, "HandleMouseInteractionsNoBlockSelected"), transpiler: replaceRepeatDelay);
        harmony.Patch(AccessTools.DeclaredMethod(inputType, "HandleMouseInteractionsBlockSelected"), transpiler: replaceRepeatDelay);
        Patch(inputType, "OnBlockBuild", postfix: nameof(RecordPlacement));
    }

    static IEnumerable<CodeInstruction> ReplaceRepeatDelay(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        string handler = original.Name == "HandleMouseInteractionsNoBlockSelected"
            ? nameof(WeaponRepeatDelay)
            : nameof(ConstructionRepeatDelay);
        var replacement = AccessTools.DeclaredMethod(typeof(AttributesMod), handler);
        bool found = false;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(RepeatDelayMethod))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                found = true;
            }
            yield return instruction;
        }
        if (!found) throw new MissingMethodException(original.DeclaringType?.FullName, "BuildRepeatDelay");
    }

    static float WeaponRepeatDelay(SystemMouseInWorldInteractions input, ClientMain game)
    {
        float delay = VanillaRepeatDelay(input, game);
        if (!game.InWorldMouseState.Left || game.InWorldMouseState.Right
            || game.EntitySelection?.Entity?.Alive != true) return delay;
        var player = game.Player?.Entity;
        if (player?.Player.WorldData.CurrentGameMode != EnumGameMode.Survival) return delay;
        EnumTool? tool = player.Player.InventoryManager.ActiveTool;
        if (tool is EnumTool.Sword or EnumTool.Spear or EnumTool.Club or EnumTool.Mace or EnumTool.Warhammer
            or EnumTool.Pike or EnumTool.Polearm or EnumTool.Halberd or EnumTool.Poleaxe)
            return delay / Math.Max(1, player.Stats.GetBlended(AttackSpeedStat));
        return delay;
    }

    readonly record struct DamageBefore(float Health, EntityPlayer Attacker, bool Projectile);

    static void AdjustDamage(EntityBehaviorHealth __instance, Entity ___entity, DamageSource damageSource,
        ref float damage, out DamageBefore __state)
    {
        __state = new(__instance.Health, null, false);
        var mod = ServerFor(___entity);
        if (mod == null || damageSource == null || damage <= 0) return;
        var b = mod.config.Bonuses;
        if (damageSource.Type == EnumDamageType.Heal)
        {
            if (damageSource.Source != EnumDamageSource.Revive && ___entity is EntityPlayer patient)
                damage *= 1 + mod.Bonus(patient, Skill.Constitution, b.Healing);
            return;
        }
        if (___entity is EntityPlayer victim && IsEnvironmental(damageSource))
            damage *= 1 - mod.Bonus(victim, Skill.Constitution, b.EnvironmentalDamageReduction, 0.95f);
        if (damageSource.GetCauseEntity() is not EntityPlayer attacker || !Training(attacker) || attacker == ___entity) return;
        bool projectile = damageSource.SourceEntity is EntityProjectileBase;
        bool melee = damageSource.SourceEntity == attacker && damageSource.Source == EnumDamageSource.Player
            && damageSource.Type is EnumDamageType.BluntAttack or EnumDamageType.PiercingAttack or EnumDamageType.SlashingAttack;
        if (!projectile && !melee) return;
        if (projectile) damage *= 1 + mod.Bonus(attacker, Skill.Dexterity, b.RangedDamage);
        __state = new(__instance.Health, attacker, projectile);
    }

    static void BeforeRegen(EntityBehaviorHealth __instance, out float __state) => __state = __instance.Health;

    static void AfterRegen(EntityBehaviorHealth __instance, Entity ___entity, float __state)
    {
        if (___entity is not EntityPlayer player || !Training(player) || __instance.Health <= __state) return;
        var mod = ServerFor(player);
        float extra = (__instance.Health - __state) * mod.Bonus(player, Skill.Constitution, mod.config.Bonuses.Healing);
        if (extra > 0) __instance.Health = Math.Min(__instance.MaxHealth, __instance.Health + extra);
    }

    static bool IsEnvironmental(DamageSource damage) =>
        damage.Source is EnumDamageSource.Block or EnumDamageSource.Weather or EnumDamageSource.Fall or EnumDamageSource.Drown
        && damage.Type != EnumDamageType.Hunger;

    static void AfterDamage(EntityBehaviorHealth __instance, Entity ___entity, DamageBefore __state)
    {
        if (__instance.Health >= __state.Health) return;
        var mod = ServerFor(___entity);
        if (mod == null) return;
        var xp = mod.config.Experience;
        if (___entity is EntityPlayer victim) mod.Gain(victim, Skill.Constitution, xp.Injured);
        if (__state.Attacker == null) return;
        mod.Gain(__state.Attacker, __state.Projectile ? Skill.Dexterity : Skill.Strength, __state.Projectile ? xp.RangedHit : xp.MeleeHit);
        if (!___entity.Alive && ___entity is not EntityPlayer
            && ___entity.GetBehavior<EntityBehaviorHarvestable>() != null
            && ___entity.Properties.Attributes?["creatureDiet"].Exists == true)
            mod.Gain(__state.Attacker, Skill.Survival, xp.HuntingKill);
    }

    void OnBreakBlock(IServerPlayer byPlayer, int oldblockId, BlockSelection blockSel)
    {
        EntityPlayer player = byPlayer.Entity;
        if (!Training(player) || oldblockId == 0) return;
        Block block = server.World.GetBlock(oldblockId);
        if (block == null) return;
        var xp = config.Experience;
        EnumTool? tool = byPlayer.InventoryManager.ActiveTool;
        if (block is BlockCrop crop && crop.CurrentCropStage >= crop.CropProps.GrowthStages)
            Gain(player, Skill.Survival, xp.CropHarvest);
        else
        {
            double experience = ClassifyBreakWork(tool, block.GetBlockMaterial(server.World.BlockAccessor, blockSel.Position)) switch
            {
                BreakWork.Mining => xp.Mining,
                BreakWork.Woodcutting => xp.Woodcutting,
                BreakWork.Digging => xp.Digging,
                _ => 0
            };
            Gain(player, Skill.Strength, experience);
        }
    }

    void OnPlaceBlock(IServerPlayer byPlayer, int oldblockId, BlockSelection blockSel, ItemStack withItemStack)
    {
        if (!Training(byPlayer.Entity) || withItemStack?.Block is not Block placed || placed.BlockId == oldblockId) return;
        var terrain = server.World.BlockAccessor;
        Block actual = terrain.GetBlock(blockSel.Position);
        if (actual.BlockId == oldblockId || actual.BlockId == 0) return;
        var entity = terrain.GetBlockEntity(blockSel.Position);
        if (entity is BlockEntityQuern quern)
            RecordBuilder(quern, byPlayer);
        if (IsMachinery(placed, entity))
            Gain(byPlayer.Entity, Skill.Intelligence, config.Experience.MachineryPlacement);
        else if (IsBuildingMaterial(actual))
            Gain(byPlayer.Entity, Skill.Strength, config.Experience.Building);
    }

    static void BoostCrops(BlockCrop __instance, IPlayer byPlayer, ref float dropQuantityMultiplier)
    {
        var player = byPlayer?.Entity;
        if (Training(player) && __instance.CurrentCropStage >= __instance.CropProps.GrowthStages)
        {
            var mod = ServerFor(player);
            dropQuantityMultiplier *= 1 + mod.Bonus(player, Skill.Survival, mod.config.Bonuses.CropYield);
        }
    }

    static void Planted(bool __result, EntityAgent byEntity)
    {
        if (__result && byEntity is EntityPlayer player && Training(player))
        {
            var mod = ServerFor(player);
            mod.Gain(player, Skill.Survival, mod.config.Experience.Planting);
        }
    }

    static void BeforeForage(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel,
        float ___harvestTime, BlockDropItemStack[] ___harvestedStacks, out int __state)
    {
        __state = Training(byPlayer?.Entity) && secondsUsed > ___harvestTime - 0.05f && ___harvestedStacks != null
            ? world.BlockAccessor.GetBlock(blockSel.Position).BlockId : 0;
    }

    static void Foraged(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, int __state)
    {
        if (__state == 0 || world.BlockAccessor.GetBlock(blockSel.Position).BlockId == __state) return;
        var mod = ServerFor(byPlayer.Entity);
        mod.Gain(byPlayer.Entity, Skill.Survival, mod.config.Experience.Foraging);
    }

    static void BeforeButcher(EntityBehaviorHarvestable __instance, IPlayer byPlayer, out bool __state) =>
        __state = Training(byPlayer?.Entity) && !__instance.IsHarvested && !__instance.DropsGenerated;

    static void Butchered(EntityBehaviorHarvestable __instance, IPlayer byPlayer, bool __state)
    {
        if (!__state || !__instance.IsHarvested || !__instance.DropsGenerated) return;
        var mod = ServerFor(byPlayer.Entity);
        mod.Gain(byPlayer.Entity, Skill.Survival, mod.config.Experience.Butchering);
    }

    static void FilledTrough(IPlayer byPlayer, bool __result)
    {
        if (!__result || !Training(byPlayer?.Entity)) return;
        var mod = ServerFor(byPlayer.Entity);
        mod.Gain(byPlayer.Entity, Skill.Survival, mod.config.Experience.Feeding);
    }

    static void BeforeMilk(EntityAgent byEntity, ref float ___yieldLitres, Entity ___entity,
        out (float Litres, double Time) __state)
    {
        __state = (___yieldLitres, ___entity.WatchedAttributes.GetFloat("lastMilkedTotalHours"));
        if (byEntity is not EntityPlayer player || !Training(player)) return;
        var mod = ServerFor(player);
        ___yieldLitres *= 1 + mod.Bonus(player, Skill.Survival, mod.config.Bonuses.MilkYield);
    }

    static void Milked(EntityAgent byEntity, Entity ___entity, (float Litres, double Time) __state)
    {
        if (byEntity is not EntityPlayer player || !Training(player) || ___entity.WatchedAttributes.GetFloat("lastMilkedTotalHours") == __state.Time) return;
        var mod = ServerFor(player);
        mod.Gain(player, Skill.Survival, mod.config.Experience.Milking);
    }

    static void RestoreMilk(ref float ___yieldLitres, (float Litres, double Time) __state) => ___yieldLitres = __state.Litres;

    static void BeforeSmith(IPlayer byPlayer, ItemStack ___workItemStack, out bool __state) =>
        __state = Training(byPlayer?.Entity) && ___workItemStack != null;

    static void Smithed(IPlayer byPlayer, ItemStack ___workItemStack, bool __state)
    {
        if (!__state || ___workItemStack != null) return;
        var mod = ServerFor(byPlayer.Entity);
        mod.Gain(byPlayer.Entity, Skill.Intelligence, mod.config.Experience.Smithing);
    }

    static void TookCasting(IPlayer byPlayer, bool __result)
    {
        if (!__result || !Training(byPlayer?.Entity)) return;
        var mod = ServerFor(byPlayer.Entity);
        mod.Gain(byPlayer.Entity, Skill.Intelligence, mod.config.Experience.Casting);
    }
}
