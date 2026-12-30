using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace GawdAwful.Attributes;

public sealed partial class AttributesMod
{
    static readonly ConditionalWeakTable<BlockEntityQuern, QuernBuilder> Querns = new();
    sealed record QuernBuilder(string Uid, float SkillFraction);

    void PatchMachinery()
    {
        Patch(typeof(BlockEntityQuern), nameof(BlockEntityQuern.ToTreeAttributes), postfix: nameof(SaveQuern));
        Patch(typeof(BlockEntityQuern), nameof(BlockEntityQuern.FromTreeAttributes), postfix: nameof(LoadQuern));
        Patch(typeof(BlockEntityQuern), nameof(BlockEntityQuern.maxGrindingTime), postfix: nameof(PoweredGrindingTime));
        Patch(typeof(BlockEntityQuern), "Every100ms", prefix: nameof(ApplyManualGrindingSpeed));
        Patch(typeof(BlockEntityQuern), "grindInput", nameof(BeforeGrinding), nameof(Ground));
    }

    void RecordBuilder(BlockEntityQuern quern, IPlayer builder)
    {
        var information = new QuernBuilder(builder.PlayerUID,
            (float)Math.Clamp(Points(builder.Entity, Skill.Intelligence) / config.MaximumPoints, 0, 1));
        Querns.AddOrUpdate(quern, information);
        quern.MarkDirty();
    }

    static void SaveQuern(BlockEntityQuern __instance, ITreeAttribute tree)
    {
        if (!Querns.TryGetValue(__instance, out var builder)) return;
        tree.SetString(Id + "-builder", builder.Uid);
        tree.SetFloat(Id + "-engineering", builder.SkillFraction);
    }

    static void LoadQuern(BlockEntityQuern __instance, ITreeAttribute tree, IWorldAccessor worldForResolving)
    {
        if (worldForResolving.Side != EnumAppSide.Server) return;
        string builder = tree.GetString(Id + "-builder");
        if (!string.IsNullOrEmpty(builder))
            Querns.AddOrUpdate(__instance, new QuernBuilder(builder, tree.GetFloat(Id + "-engineering")));
    }

    static void PoweredGrindingTime(BlockEntityQuern __instance, bool ___automated, ref float __result)
    {
        if (!___automated || __instance.Api?.Side != EnumAppSide.Server || !Querns.TryGetValue(__instance, out var builder)) return;
        var mod = __instance.Api.ModLoader.GetModSystem<AttributesMod>();
        __result /= 1 + Math.Clamp(builder.SkillFraction, 0, 1)
            * (float)AttributeConfig.Limit(mod.config.Bonuses.PoweredQuernSpeed, 0, 0, 5);
    }

    static void ApplyManualGrindingSpeed(BlockEntityQuern __instance, bool ___automated,
        Dictionary<string, long> ___playersGrinding, ref float dt)
    {
        if (___automated || __instance.Api?.Side != EnumAppSide.Server || ___playersGrinding.Count == 0) return;
        var world = __instance.Api.World;
        float total = 0;
        int count = 0;
        foreach (var grinder in ___playersGrinding)
        {
            if (world.ElapsedMilliseconds - grinder.Value > 1000) continue;
            var player = world.PlayerByUid(grinder.Key)?.Entity;
            if (player?.Alive != true) continue;
            total += Training(player) ? WorkSpeed(player) : 1;
            count++;
        }
        if (count > 0) dt *= total / count;
    }

    static void BeforeGrinding(BlockEntityQuern __instance, out int __state) => __state = __instance.InputSlot.StackSize;

    static void Ground(BlockEntityQuern __instance, bool ___automated, Dictionary<string, long> ___playersGrinding, int __state)
    {
        if (__instance.Api.Side != EnumAppSide.Server || __instance.InputSlot.StackSize >= __state) return;
        var mod = __instance.Api.ModLoader.GetModSystem<AttributesMod>();
        var world = __instance.Api.World;
        if (___automated)
        {
            if (!Querns.TryGetValue(__instance, out var builder)) return;
            var owner = world.PlayerByUid(builder.Uid)?.Entity;
            if (Training(owner) && owner.Pos.Dimension == __instance.Pos.dimension
                && owner.Pos.XYZ.SquareDistanceTo(__instance.Pos.ToVec3d()) < 16 * 16)
                mod.Gain(owner, Skill.Intelligence, mod.config.Experience.PoweredGrinding);
            return;
        }
        foreach (string uid in ___playersGrinding.Keys)
        {
            var player = world.PlayerByUid(uid)?.Entity;
            mod.Gain(player, Skill.Strength, mod.config.Experience.ManualGrinding);
        }
    }
}
