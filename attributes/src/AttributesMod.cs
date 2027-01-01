using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace GawdAwful.Attributes;

public sealed partial class AttributesMod : ModSystem
{
    internal const string Id = "gaattributes";
    const string CapKey = Id + "-cap";
    const string GatesKey = Id + "-gates";
    const string HungerThresholdKey = Id + "-hunger-threshold";
    const string HungerLossKey = Id + "-hunger-loss";
    const string AttackSpeedStat = Id + ":weaponAttackSpeed";
    const string StrengthWorkSpeedStat = Id + ":strengthWorkSpeed";

    internal enum Skill { Strength, Dexterity, Constitution, Intelligence, Survival }
    static readonly Skill[] Skills = Enum.GetValues<Skill>();
    static readonly string[] SkillKeys = Array.ConvertAll(Skills, skill => Id + "-" + skill.ToString().ToLowerInvariant());
    static readonly int SurvivalMode = (int)EnumGameMode.Survival;

    readonly Dictionary<long, TravelSample> travel = new();
    ICoreServerAPI server;
    AttributeConfig config;
    Harmony harmony;
    AttributeDialog dialog;
    long travelListener;
    long dialogListener;
    bool hydrateLoaded;

    sealed record TravelSample(Vec3d Position, int Dimension, long Time, bool Wilderness);

    public override void Start(ICoreAPI api)
    {
        harmony = new Harmony(Id + "." + api.Side);
        Patch(typeof(GridRecipe), nameof(GridRecipe.Matches), postfix: nameof(EnforceRecipeGate));
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        server = api;
        try
        {
            config = api.LoadModConfig<AttributeConfig>(Id + ".json");
            if (config == null) api.StoreModConfig(config = new AttributeConfig(), Id + ".json");
        }
        catch (Exception ex)
        {
            api.Logger.Warning("[{0}] Could not read ModConfig/{0}.json, using defaults ({1}).", Id, ex.GetType().Name);
            config = new AttributeConfig();
        }
        config.Normalize();
        hydrateLoaded = api.ModLoader.IsModEnabled("hydrateordiedrate");
        PatchVigor(api);

        api.Event.PlayerNowPlaying += InitializePlayer;
        api.Event.PlayerRespawn += InitializePlayer;
        api.Event.PlayerDisconnect += player => travel.Remove(player.Entity.EntityId);
        api.Event.PlayerDeath += OnDeath;
        api.Event.DidBreakBlock += OnBreakBlock;
        api.Event.DidPlaceBlock += OnPlaceBlock;
        travelListener = api.Event.RegisterGameTickListener(SampleTravel, 1000);
        PatchCrafting();
        PatchGameplay();

        var parsers = api.ChatCommands.Parsers;
        api.ChatCommands.Create("attributes")
            .WithDescription("Show your character attributes")
            .RequiresPlayer()
            .RequiresPrivilege(Privilege.chat)
            .HandleWith(args => TextCommandResult.Success(Describe(args.Caller.Player.Entity)))
            .BeginSubCommand("recipes")
                .WithDescription("List the Intelligence requirements for this world")
                .HandleWith(args => TextCommandResult.Success(DescribeRecipes(args.Caller.Player.Entity)))
            .EndSubCommand()
            .BeginSubCommand("set")
                .WithDescription("Set one of your own attributes")
                .RequiresPrivilege(Privilege.controlserver)
                .WithArgs(parsers.Word("attribute"), parsers.Double("points"))
                .HandleWith(SetCommand)
            .EndSubCommand();
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        PatchVigor(api);
        dialog = new AttributeDialog(api);
        api.Gui.RegisterDialog(dialog);
        api.Input.RegisterHotKey(Id, Lang.Get(Id + ":title"), GlKeys.P, HotkeyType.CharacterControls, ctrlPressed: true);
        api.Input.SetHotKeyHandler(Id, _ => dialog.IsOpened() ? dialog.TryClose() : dialog.TryOpen());
        dialogListener = api.Event.RegisterGameTickListener(_ => UpdateClient(api.World.Player?.Entity), 250);
        Patch(typeof(CollectibleObject), nameof(CollectibleObject.GetMiningSpeed), postfix: nameof(StrengthBreakingSpeed));
        PatchRepeatSpeeds();
    }

    public override void Dispose()
    {
        if (server != null && travelListener != 0) server.Event.UnregisterGameTickListener(travelListener);
        dialog?.Stop(dialogListener);
        harmony?.UnpatchAll(harmony.Id);
    }

    static double Points(EntityPlayer player, Skill skill) =>
        player.WatchedAttributes.GetDouble(SkillKeys[(int)skill]);
    static double Cap(EntityPlayer player) => player.WatchedAttributes.GetDouble(CapKey, 100);

    internal static bool Training(EntityPlayer player) => player?.Alive == true && player.Player != null
        && player.World.Side == EnumAppSide.Server && (int)player.Player.WorldData.CurrentGameMode == SurvivalMode;

    static AttributesMod ServerFor(Entity entity) =>
        entity?.World?.Side == EnumAppSide.Server ? entity.Api.ModLoader.GetModSystem<AttributesMod>() : null;

    float Bonus(EntityPlayer player, Skill skill, float atCap, float max = 5) =>
        (float)(Math.Clamp(Points(player, skill) / config.MaximumPoints, 0, 1) * AttributeConfig.Limit(atCap, 0, 0, max));

    void InitializePlayer(IServerPlayer player)
    {
        EntityPlayer entity = player.Entity;
        if (entity == null) return;
        entity.WatchedAttributes.SetDouble(CapKey, config.MaximumPoints);
        entity.WatchedAttributes.SetDouble(HungerThresholdKey, config.HungryBelowSatietyPercent);
        entity.WatchedAttributes.SetDouble(HungerLossKey, config.HungryGainLossPercent);
        foreach (Skill skill in Skills)
        {
            double points = entity.WatchedAttributes.GetDouble(SkillKeys[(int)skill], config.StartingPoints);
            entity.WatchedAttributes.SetDouble(SkillKeys[(int)skill], AttributeConfig.Limit(points, config.StartingPoints, 0, config.MaximumPoints));
        }
        var gates = new TreeAttribute();
        if (config.EnableIntelligenceRecipeGates)
        {
            foreach (var rule in config.IntelligenceRecipes) gates.SetDouble(rule.Key, rule.Value);
        }
        entity.WatchedAttributes.SetAttribute(GatesKey, gates);
        travel.Remove(entity.EntityId);
        ApplyBonuses(entity, false);
        RefreshCrafting(player);
    }

    void Gain(EntityPlayer player, Skill skill, double experience)
    {
        if (!Training(player) || experience <= 0 || config.GainRate <= 0) return;
        if (IsHungry(player, config.HungryBelowSatietyPercent))
            experience *= 1 - config.HungryGainLossPercent / 100;
        double old = Points(player, skill);
        double points = config.Gain(old, experience);
        if (points > old + 0.0000001) SetPoints(player, skill, points);
    }

    static bool IsHungry(EntityPlayer player, double threshold)
    {
        if (threshold <= 0) return false;
        var hunger = player.WatchedAttributes.GetTreeAttribute("hunger");
        float maximum = hunger?.GetFloat("maxsaturation") ?? 0;
        return maximum > 0 && hunger.GetFloat("currentsaturation") * 100.0 / maximum < threshold;
    }

    void SetPoints(EntityPlayer player, Skill skill, double points)
    {
        double old = Points(player, skill);
        player.WatchedAttributes.SetDouble(SkillKeys[(int)skill], points);
        if (skill == Skill.Intelligence && GateCrossed(old, points))
        {
            // Crafting can level Intelligence from inside a grid transaction.
            server.Event.RegisterCallback(_ => RefreshCrafting(player.Player), 1);
        }
        ApplyBonuses(player, travel.TryGetValue(player.EntityId, out var sample) && sample.Wilderness);
    }

    bool GateCrossed(double old, double points)
    {
        if (!config.EnableIntelligenceRecipeGates) return false;
        foreach (double threshold in config.IntelligenceRecipes.Values)
            if ((old >= threshold) != (points >= threshold)) return true;
        return false;
    }

    void OnDeath(IServerPlayer player, DamageSource source)
    {
        EntityPlayer entity = player.Entity;
        if (entity == null) return;
        foreach (Skill skill in Skills)
            entity.WatchedAttributes.SetDouble(SkillKeys[(int)skill], config.AfterDeath(Points(entity, skill)));
        travel.Remove(entity.EntityId);
        ApplyBonuses(entity, false);
        RefreshCrafting(player);
    }

    void ApplyBonuses(EntityPlayer player, bool wilderness)
    {
        var b = config.Bonuses;
        SetStat(player, "meleeWeaponsDamage", Bonus(player, Skill.Strength, b.MeleeDamage));
        SetStat(player, StrengthWorkSpeedStat, Bonus(player, Skill.Strength, b.StrengthWorkSpeed));
        SetStat(player, "walkspeed", Bonus(player, Skill.Dexterity, b.MovementSpeed)
            + (wilderness ? Bonus(player, Skill.Survival, b.WildernessMovementSpeed) : 0));
        SetStat(player, AttackSpeedStat, Bonus(player, Skill.Dexterity, b.WeaponAttackSpeed, 1));
        SetStat(player, "hungerrate", -Bonus(player, Skill.Constitution, b.HungerReduction, 0.95f));
        if (vigorModifiers != null)
        {
            SetStat(player, StaminaRegenStat, Bonus(player, Skill.Dexterity, b.StaminaRegen));
            SetStat(player, StaminaCostStat, -Bonus(player, Skill.Constitution, b.StaminaReduction, 0.95f));
        }
        float health = Bonus(player, Skill.Constitution, b.MaxHealthPoints, 1000);
        if (SetStat(player, "maxhealthExtraPoints", health) && player.Alive)
            player.GetBehavior<EntityBehaviorHealth>()?.UpdateMaxHealth();
        SetStat(player, "animalLootDropRate", Bonus(player, Skill.Survival, b.AnimalLoot));
        SetStat(player, "forageDropRate", Bonus(player, Skill.Survival, b.ForageYield));
        if (hydrateLoaded)
            SetStat(player, "HoD:ThirstRateMul", -Bonus(player, Skill.Survival, b.ThirstReduction, 0.95f));
    }

    static bool SetStat(EntityPlayer player, string stat, float value)
    {
        var stats = player.WatchedAttributes.GetTreeAttribute("stats")?.GetTreeAttribute(stat);
        if (Math.Abs((stats?.GetFloat(Id) ?? 0) - value) < 0.0001f) return false;
        player.Stats.Set(stat, Id, value);
        return true;
    }

    void SampleTravel(float dt)
    {
        foreach (IServerPlayer player in server.World.AllOnlinePlayers)
        {
            var entity = player.Entity;
            if (!Training(entity))
            {
                if (entity != null && travel.Remove(entity.EntityId)) ApplyBonuses(entity, false);
                continue;
            }
            var pos = entity.Pos.AsBlockPos;
            var terrain = server.World.BlockAccessor;
            var ground = terrain.GetBlock(pos.DownCopy()).BlockMaterial;
            bool wilderness = entity.MountedOn == null && terrain.GetRainMapHeightAt(pos) <= pos.Y
                && ground is EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand or EnumBlockMaterial.Snow or EnumBlockMaterial.Ice;
            travel.TryGetValue(entity.EntityId, out var previous);
            var sample = new TravelSample(entity.Pos.XYZ, pos.dimension, server.World.ElapsedMilliseconds, wilderness);
            travel[entity.EntityId] = sample;
            if (previous?.Wilderness != wilderness) ApplyBonuses(entity, wilderness);
            if (previous == null || previous.Dimension != sample.Dimension || entity.MountedOn != null || entity.IsTeleport) continue;
            double seconds = (sample.Time - previous.Time) / 1000.0;
            double distance = sample.Position.DistanceTo(previous.Position);
            if (distance < 0.25 || seconds <= 0 || seconds > 3 || distance > 9 * seconds) continue;
            Gain(entity, Skill.Dexterity, distance * config.Experience.TravelPerBlock);
            if (entity.ServerControls.Sprint && entity.OnGround)
                Gain(entity, Skill.Constitution, distance * config.Experience.SprintingPerBlock);
            if (wilderness && previous.Wilderness)
                Gain(entity, Skill.Survival, distance * config.Experience.WildernessPerBlock);
        }
    }

    TextCommandResult SetCommand(TextCommandCallingArgs args)
    {
        if (!Enum.TryParse((string)args[0], true, out Skill skill) || !Enum.IsDefined(skill))
            return TextCommandResult.Error("Choose Strength, Dexterity, Constitution, Intelligence or Survival.");
        double points = (double)args[1];
        if (!double.IsFinite(points) || points < 0 || points > config.MaximumPoints)
            return TextCommandResult.Error($"Points must be between 0 and {config.MaximumPoints}.");
        var entity = args.Caller.Player.Entity;
        SetPoints(entity, skill, points);
        return TextCommandResult.Success(DescribeSkill(entity, skill));
    }

    static string Describe(EntityPlayer player)
    {
        return string.Join(" · ", Array.ConvertAll(Skills, skill => DescribeSkill(player, skill)));
    }

    static string DescribeSkill(EntityPlayer player, Skill skill) =>
        Lang.Get(Id + ":points", Lang.Get(Id + ":" + skill.ToString().ToLowerInvariant()),
            Points(player, skill).ToString("0.00", CultureInfo.CurrentCulture),
            Cap(player).ToString("0.##", CultureInfo.CurrentCulture));

    string DescribeRecipes(EntityPlayer player)
    {
        if (!config.EnableIntelligenceRecipeGates || config.IntelligenceRecipes.Count == 0)
            return Lang.Get(Id + ":gates-off");

        var lines = new List<string>();
        double points = Points(player, Skill.Intelligence);
        foreach (var rule in config.IntelligenceRecipes)
            lines.Add(Lang.Get(Id + (points >= rule.Value ? ":gate-open" : ":gate-locked"), rule.Key, rule.Value.ToString("0.##")));
        return string.Join("\n", lines);
    }
}
