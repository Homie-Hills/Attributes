using System;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Common;

namespace GawdAwful.Attributes;

public sealed partial class AttributesMod
{
    const string StaminaCostStat = Id + ":staminaCost";
    const string StaminaRegenStat = Id + ":staminaRegen";
    VigorModifiers vigorModifiers;

    sealed record VigorModifiers(PropertyInfo Recovery, PropertyInfo Drain, PropertyInfo Jump,
        PropertyInfo MinDrain, PropertyInfo MinJump);

    void PatchVigor(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("vigor")) return;

        // Vigor's built-in actions bypass RegisterModifier. Both the server and the HUD
        // predictor refresh these multipliers from scratch after reading nutrition.
        try
        {
            var assembly = api.ModLoader.GetModSystem("Vigor.VigorModSystem")?.GetType().Assembly;
            var bonuses = assembly?.GetType("Vigor.Utils.VigorNutritionBonuses");
            var settings = assembly?.GetType("Vigor.Config.VigorConfig");
            if (bonuses == null || settings == null) throw new TypeLoadException();

            static PropertyInfo Modifier(Type type, string name, bool writable = false)
            {
                var property = type.GetProperty(name);
                if (property?.PropertyType != typeof(float) || !property.CanRead || (writable && !property.CanWrite))
                    throw new MissingMemberException(type.FullName, name);
                return property;
            }

            var modifiers = new VigorModifiers(Modifier(bonuses, "RecoveryRateModifier", true),
                Modifier(bonuses, "DrainRateModifier", true), Modifier(bonuses, "JumpCostModifier", true),
                Modifier(settings, "MinDrainRateModifier"), Modifier(settings, "MinJumpCostModifier"));
            var update = bonuses.GetMethod("Update", new[] { typeof(EntityPlayer), settings });
            if (update == null || update.IsStatic) throw new MissingMethodException(bonuses.FullName, "Update");
            string handler = api.Side == EnumAppSide.Server ? nameof(ServerVigorBonuses) : nameof(ClientVigorBonuses);
            harmony.Patch(update, postfix: new HarmonyMethod(typeof(AttributesMod), handler));
            vigorModifiers = modifiers;
        }
        catch (Exception ex)
        {
            api.Logger.Warning("[{0}] Vigor stamina bonuses unavailable ({1}).", Id, ex.Message);
        }
    }

    // In single-player both patches can share the same assembly. Apply the bonus only once.
    static void ServerVigorBonuses(object __instance, EntityPlayer __0, object __1) =>
        ApplyVigorBonuses(__instance, __0, __1, EnumAppSide.Server);

    static void ClientVigorBonuses(object __instance, EntityPlayer __0, object __1) =>
        ApplyVigorBonuses(__instance, __0, __1, EnumAppSide.Client);

    static void ApplyVigorBonuses(object bonuses, EntityPlayer player, object settings, EnumAppSide side)
    {
        if (player?.World?.Side != side || settings == null) return;
        var modifiers = player.Api.ModLoader.GetModSystem<AttributesMod>()?.vigorModifiers;
        if (modifiers == null) return;

        float recovery = player.Stats.GetBlended(StaminaRegenStat);
        if (recovery > 1)
            modifiers.Recovery.SetValue(bonuses, (float)modifiers.Recovery.GetValue(bonuses) * recovery);

        float factor = player.Stats.GetBlended(StaminaCostStat);
        if (factor >= 1) return;
        void Reduce(PropertyInfo cost, PropertyInfo minimum) =>
            cost.SetValue(bonuses, Math.Max((float)minimum.GetValue(settings), (float)cost.GetValue(bonuses) * factor));

        Reduce(modifiers.Drain, modifiers.MinDrain);
        Reduce(modifiers.Jump, modifiers.MinJump);
    }
}
