using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

public partial class WeaponStatsManager
{
    [Header("近战暴击（初始表 ID 93–94）")]
    [Range(0f, 1f)] public float meleeCriticalChance;
    [Min(1f)] public float meleeCriticalMultiplier = 2f;

    [Header("近战刀光（初始表 ID 95–100；数量为 0 时关闭）")]
    [Min(0)] public int meleeBladeCount;
    [Min(0f)] public float meleeBladeDamage = 10f;
    [Min(0f)] public float meleeBladeRange = 8f;
    [Min(0f)] public float meleeBladeSize = 1f;
    [Min(0.1f)] public float meleeBladeSpeed = 12f;
    [Range(0f, 180f)] public float meleeBladeSpreadAngle = 20f;

    // Skill levels belong to the persistent manager so rebuilding the UI keeps the same bonuses.
    private sealed class MeleeSkillContribution
    {
        public int level;
        public readonly Dictionary<int, double> values = new Dictionary<int, double>();
    }

    private readonly Dictionary<int, MeleeSkillContribution> meleeSkillContributions =
        new Dictionary<int, MeleeSkillContribution>();
    private readonly Dictionary<int, double> meleeBuffTotals = new Dictionary<int, double>();

    private static readonly Regex MeleeBuffPattern = new Regex(
        @"^\(\s*(\d+)\s*,\s*([+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)\s*\)$",
        RegexOptions.CultureInvariant);

    internal static bool IsMeleeBuffStat(int statId)
    {
        switch (statId)
        {
            case 72: case 73: case 74: case 75: case 76: case 77: case 78:
            case 80: case 81: case 82:
            case 93: case 94: case 95: case 96: case 97: case 98:
                return true;
            default:
                return false;
        }
    }

    public int GetMeleeSkillLevel(int skillId)
        => meleeSkillContributions.TryGetValue(skillId, out var source) ? source.level : 0;

    /// <summary>Replace one skill's per-level contributions and recompute the totals.</summary>
    public void SetMeleeSkillBuffs(int skillId, string effects, int level)
    {
        var source = new MeleeSkillContribution { level = Mathf.Max(0, level) };
        if (source.level > 0 && !string.IsNullOrWhiteSpace(effects))
        {
            foreach (string effect in effects.Split(';'))
            {
                Match match = MeleeBuffPattern.Match(effect.Trim());
                if (!match.Success ||
                    !int.TryParse(match.Groups[1].Value, out int statId) || !IsMeleeBuffStat(statId) ||
                    !float.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
                    float.IsNaN(value) || float.IsInfinity(value))
                    continue;

                source.values.TryGetValue(statId, out double previous);
                source.values[statId] = previous + value;
            }
        }

        if (source.values.Count == 0)
        {
            if (!meleeSkillContributions.Remove(skillId)) return;
        }
        else
        {
            meleeSkillContributions[skillId] = source;
        }

        meleeBuffTotals.Clear();
        foreach (var skill in meleeSkillContributions.Values)
        {
            foreach (var effect in skill.values)
            {
                meleeBuffTotals.TryGetValue(effect.Key, out double total);
                meleeBuffTotals[effect.Key] = total + effect.Value * skill.level;
            }
        }

        if (useMeleeLoadout && BattleValManager.Instance != null)
            BattleValManager.Instance.RefreshMeleeDurabilityMax(EffectiveMeleeDurabilityMax);
    }

    private float GetMeleeBuff(int statId)
    {
        if (!meleeBuffTotals.TryGetValue(statId, out double total)) return 0f;
        float value = (float)total;
        return float.IsInfinity(value) ? 0f : value;
    }

    private float ScaleMeleeStat(float baseValue, int statId)
    {
        float result = baseValue * (1f + GetMeleeBuff(statId));
        return Mathf.Max(0f, float.IsInfinity(result) ? baseValue : result);
    }

    public int EffectiveMeleeDurabilityMax => Mathf.Max(0, Mathf.RoundToInt(meleeDurabilityMax + GetMeleeBuff(75)));
    public float MeleeAttackRadius(int step) => step == 2 ? ScaleMeleeStat(meleeSlamRadius, 78) : ScaleMeleeStat(meleeRange, 76);
    public float MeleeSwingAngle => Mathf.Clamp(meleeArcAngle + GetMeleeBuff(77), 0f, 360f);
    public float EffectiveMeleeCriticalChance => Mathf.Clamp01(meleeCriticalChance + GetMeleeBuff(93));
    public float EffectiveMeleeCriticalMultiplier => Mathf.Max(1f, meleeCriticalMultiplier + GetMeleeBuff(94));
    public int EffectiveMeleeBladeCount => Mathf.Max(0, Mathf.RoundToInt(meleeBladeCount + GetMeleeBuff(95)));
    public float EffectiveMeleeBladeDamage => ScaleMeleeStat(meleeBladeDamage, 96);
    public float EffectiveMeleeBladeRange => ScaleMeleeStat(meleeBladeRange, 97);
    public float EffectiveMeleeBladeSize => ScaleMeleeStat(meleeBladeSize, 98);

    public float MeleeAttackDamage(int step)
        => MeleeAttackDamage(step, out _);

    internal float MeleeAttackDamage(int step, out bool critical)
        => RollMeleeCriticalDamage(MeleeDamage(step) * Mathf.Max(0f, meleeDamageMultiplier),
            EffectiveMeleeCriticalChance, EffectiveMeleeCriticalMultiplier, out critical);

    internal static float RollMeleeCriticalDamage(float damage, float chance, float multiplier, out bool critical)
    {
        critical = chance >= 1f || (chance > 0f && Random.value < chance);
        return Mathf.Max(0f, damage) * (critical ? Mathf.Max(1f, multiplier) : 1f);
    }
}
