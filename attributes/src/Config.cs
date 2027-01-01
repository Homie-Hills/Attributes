using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace GawdAwful.Attributes;

public sealed class AttributeConfig
{
    public double MaximumPoints { get; set; } = 100;
    public double StartingPoints { get; set; } = 0;
    public double GainRate { get; set; } = 1;
    public double ExponentialCurve { get; set; } = 2;
    public double DeathPenalty { get; set; } = 0.10;
    public double HungryBelowSatietyPercent { get; set; } = 25;
    public double HungryGainLossPercent { get; set; } = 50;
    public bool EnableIntelligenceRecipeGates { get; set; }
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public Dictionary<string, double> IntelligenceRecipes { get; set; } = new()
    {
        ["game:quern-*"] = 15,
        ["game:windmillrotor-*"] = 20,
        ["game:transmission-*"] = 25,
        ["game:helvehammer-*"] = 30,
        ["game:helvehammerbase-*"] = 30,
        ["game:pulverizerframe-*"] = 35,
        ["game:waterwheel-*"] = 40
    };

    // Action weights are experience per completed action, or per block travelled for movement.
    public ActionExperience Experience { get; set; } = new();
    public AttributeBonuses Bonuses { get; set; } = new();

    internal static double Limit(double value, double fallback, double min, double max) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    internal void Normalize()
    {
        MaximumPoints = Limit(MaximumPoints, 100, 1, 10000);
        StartingPoints = Limit(StartingPoints, 0, 0, MaximumPoints);
        GainRate = Limit(GainRate, 1, 0, 1000);
        ExponentialCurve = Limit(ExponentialCurve, 2, 0, 20);
        DeathPenalty = Limit(DeathPenalty, 0.10, 0, 100);
        HungryBelowSatietyPercent = Limit(HungryBelowSatietyPercent, 25, 0, 100);
        HungryGainLossPercent = Limit(HungryGainLossPercent, 50, 0, 100);
        IntelligenceRecipes ??= new();
        foreach (string code in new List<string>(IntelligenceRecipes.Keys))
            IntelligenceRecipes[code] = Limit(IntelligenceRecipes[code], MaximumPoints, 0, MaximumPoints);
        Experience ??= new();
        Bonuses ??= new();
    }

    internal double Gain(double points, double experience)
    {
        double xp = Limit(experience, 0, 0, 10000) * GainRate;
        if (ExponentialCurve < 0.000001) return Math.Min(MaximumPoints, points + xp);
        double scale = ExponentialCurve / MaximumPoints;
        return Math.Min(MaximumPoints, Math.Log(Math.Exp(points * scale) + xp * scale) / scale);
    }

    internal double AfterDeath(double points)
    {
        double loss = DeathPenalty < 1 ? DeathPenalty * points : DeathPenalty * MaximumPoints / 100;
        return Math.Max(0, points - loss);
    }
}

public sealed class ActionExperience
{
    public double MeleeHit { get; set; } = 0.40;
    public double RangedHit { get; set; } = 0.60;
    public double HuntingKill { get; set; } = 1.25;
    public double Mining { get; set; } = 0.22;
    public double Woodcutting { get; set; } = 0.35;
    public double Digging { get; set; } = 0.12;
    public double Building { get; set; } = 0.04;
    public double Injured { get; set; } = 0.25;
    public double SprintingPerBlock { get; set; } = 0.015;
    public double TravelPerBlock { get; set; } = 0.004;
    public double WildernessPerBlock { get; set; } = 0.012;
    public double GridCraft { get; set; } = 0.30;
    public double Smithing { get; set; } = 1.5;
    public double Casting { get; set; } = 0.85;
    public double MachineryPlacement { get; set; } = 0.45;
    public double ManualGrinding { get; set; } = 0.25;
    public double PoweredGrinding { get; set; } = 0.14;
    public double Foraging { get; set; } = 0.35;
    public double Planting { get; set; } = 0.08;
    public double CropHarvest { get; set; } = 0.30;
    public double Butchering { get; set; } = 0.85;
    public double Feeding { get; set; } = 0.25;
    public double Milking { get; set; } = 0.50;
}

public sealed class AttributeBonuses
{
    // Relative changes at the cap, except for the explicitly named max health points.
    public float MeleeDamage { get; set; } = 0.25f;
    public float StrengthWorkSpeed { get; set; } = 0.20f;
    public float RangedDamage { get; set; } = 0.25f;
    public float MovementSpeed { get; set; } = 0.15f;
    public float WeaponAttackSpeed { get; set; } = 0.25f;
    public float StaminaRegen { get; set; } = 0.25f;
    public float MaxHealthPoints { get; set; } = 8;
    public float HungerReduction { get; set; } = 0.25f;
    public float StaminaReduction { get; set; } = 0.25f;
    public float Healing { get; set; } = 0.30f;
    public float EnvironmentalDamageReduction { get; set; } = 0.30f;
    public float PoweredQuernSpeed { get; set; } = 0.35f;
    public float AnimalLoot { get; set; } = 0.30f;
    public float ForageYield { get; set; } = 0.30f;
    public float CropYield { get; set; } = 0.25f;
    public float MilkYield { get; set; } = 0.25f;
    public float WildernessMovementSpeed { get; set; } = 0.08f;
    public float ThirstReduction { get; set; } = 0.25f;
}
