using System;
using System.Collections.Generic;
using CW4Archipelago.Core;
using HarmonyLib;
using UnityEngine;

namespace CW4Archipelago.Appliers;

/// <summary>
/// Applies the two ERN port upgrade items to CW4's own upgrade system.
///
/// What the two items mean: see ErnUpgradeRules. Efficiency is the game's
/// per-upgrade ramp: docking an ERN into one of a port's (ERNInterface) six
/// upgrade slots ramps it from nothing to full over EFFICIENCY_TIME:
///
///     eff(i) = (GameSpace.tickCount - dockedTimes[i]) / EFFICIENCY_TIME
///
/// dockedTimes[i] is the docking TICK, not a counter. proven:
/// ern-docked-times-is-timestamp (docs/proven-requirements.json)
///
///     Progressive ERN Efficiency Rate: &lt;upgrade&gt;   fills faster   -> retreat dockedTimes[i]
///     Progressive ERN Efficiency Cap:  &lt;upgrade&gt;   higher ceiling -> cap UNCLAMPED elapsed time
///
/// Rate: to fill at multiplier M, the timestamp retreats (M - 1) ticks per
/// tick. Cap: see Effective. See docs/ern-upgrade-measurements.md
/// "The mechanism" and "The ramp shape - FIXED".
/// </summary>
public sealed class ErnUpgrades
{
    /// <summary>Per port, the fractional part of the dockedTimes retreat still
    /// owed to each slot.</summary>
    private sealed class PortState
    {
        public float[] Carry = new float[ErnUpgradeRules.UpgradeNames.Length];
    }

    // Keyed by the port's pointer.
    private readonly Dictionary<IntPtr, PortState> _ports = new();
    private IntPtr _lastGameSpace = IntPtr.Zero;
    private bool _orderChecked;
    private int _lastTick = -1;

    /// <summary>Per upgrade, the efficiency a boosted slot should report, or -1
    /// for "leave the game's own value alone". Recomputed every tick and read by
    /// the efficiency patches (ErnCeiling).
    ///
    /// Unclamped elapsed time capped at the ceiling: the first 100 percent
    /// arrives on the game's own schedule and the extra accrues over a further
    /// EFFICIENCY_TIME per 100 percent, so Cap lengthens the ramp and Rate
    /// still speeds it. proven: ern-cap-extends-ramp
    /// (docs/proven-requirements.json)
    ///
    /// Computed here rather than in the patch because the STATIC
    /// ERNInterface.GetEfficiency has no port to read dockedTimes from.</summary>
    public static readonly float[] Effective = new float[ErnUpgradeRules.UpgradeNames.Length];

    /// <summary>Forget every override. Called when a mission changes, so one
    /// mission's ramp cannot leak into the next.</summary>
    public static void ClearEffective()
    {
        for (int i = 0; i < Effective.Length; i++) Effective[i] = -1f;
    }

    /// <summary>Per upgrade, the tick a temporary surge expires on, or 0. What
    /// a surge is: see BoonRules.SurgePrefix.
    ///
    /// Applied AFTER Tick's per-tick ClearEffective, because that clears the
    /// whole override array every tick - a surge written before the clear would
    /// last exactly one frame - and BEFORE ComputeEffective, whose MAX can then
    /// raise it further.</summary>
    private static readonly int[] SurgeUntil = new int[ErnUpgradeRules.UpgradeNames.Length];

    /// <summary>Sim ticks a surge lasts. 3600 is one full EFFICIENCY_TIME, so a
    /// surge is worth about as much as ramping an ERN from nothing - a taste of
    /// the upgrade, not a replacement for owning it.</summary>
    public const int SurgeTicks = 3600;

    public static void StartSurge(int index)
    {
        if (!ErnUpgradeRules.IsValidIndex(index)) return;
        var gs = GameSpace.instance;
        if (gs == null)
        {
            ModCore.Log.LogWarning("BOON ern surge: no mission running, nothing to boost");
            return;
        }
        int tick = 0;
        try { tick = gs.tickCount; } catch { }
        SurgeUntil[index] = tick + SurgeTicks;
        ModCore.Log.LogInfo(
            $"BOON ern surge: {ErnUpgradeRules.UpgradeNames[index]} at 100 percent "
            + $"until tick {SurgeUntil[index]}");
    }

    private static void ApplySurges(int tick)
    {
        for (int i = 0; i < SurgeUntil.Length; i++)
        {
            if (SurgeUntil[i] <= 0) continue;
            if (tick >= SurgeUntil[i]) { SurgeUntil[i] = 0; continue; }
            if (Effective[i] < 1f) Effective[i] = 1f;
        }
    }

    private static void ClearSurges()
    {
        for (int i = 0; i < SurgeUntil.Length; i++) SurgeUntil[i] = 0;
    }

    public void Tick()
    {
        var gs = GameSpace.instance;
        if (gs == null) { _lastGameSpace = IntPtr.Zero; return; }
        if (GameSpace.editMode) return;

        // Per-mission reset. ERNInterface state is save data, so carrying one
        // mission's progress into another would both be wrong and leak.
        if (gs.Pointer != _lastGameSpace)
        {
            _lastGameSpace = gs.Pointer;
            _ports.Clear();
            _orderChecked = false;
            _lastTick = -1;
            ClearEffective();
            ClearSurges();
        }

        // Recomputed from scratch each tick: a slot that has just been released
        // must stop overriding immediately, and a stale value would keep a
        // released upgrade running at its old ceiling.
        ClearEffective();

        // Sim ticks since the last visit. Ticks, not seconds: dockedTimes and
        // EFFICIENCY_TIME are both in ticks, and a paused game advances neither.
        int tick = 0;
        try { tick = gs.tickCount; } catch { }
        int dt = _lastTick < 0 ? 0 : tick - _lastTick;
        _lastTick = tick;
        if (dt < 0) dt = 0;                       // mission restarted under us

        // SURGES FIRST, and independent of slot state.
        //
        // A surge is driven entirely by SurgeUntil - it needs no received items,
        // no port and no docked ERN - so it must not sit behind the state null
        // check below.
        try { ApplySurges(tick); } catch { }

        var state = ModCore.Client.State;
        if (state == null) return;

        foreach (var u in gs.units)
        {
            if (u == null) continue;
            ERNInterface? port = null;
            try { port = u.TryCast<ERNInterface>(); } catch { }
            if (port == null) continue;
            if (!_orderChecked) { CheckIndexOrder(); _orderChecked = true; }
            try { Advance(port, state, dt); } catch { /* mission tearing down */ }
            try { ComputeEffective(port, state, tick); } catch { }
        }
    }

    /// <summary>Speed up the ramp on every docked slot of one port.</summary>
    private void Advance(ERNInterface port, SlotState state, int dt)
    {
        if (dt <= 0) return;
        var docked = port.dockedTimes;
        if (docked == null) return;

        if (!_ports.TryGetValue(port.Pointer, out var ps))
        {
            ps = new PortState();
            _ports[port.Pointer] = ps;
        }

        int n = Math.Min(docked.Length, ErnUpgradeRules.UpgradeNames.Length);
        for (int i = 0; i < n; i++)
        {
            // -1 means nothing is docked in that slot; there is no ramp to speed.
            if (docked[i] < 0) { ps.Carry[i] = 0f; continue; }

            float mult = ErnUpgradeRules.RateMultiplier(state, i);
            if (mult <= 1f) continue;

            float retreat = (mult - 1f) * dt + ps.Carry[i];
            int whole = (int)retreat;
            ps.Carry[i] = retreat - whole;
            if (whole <= 0) continue;

            // Backwards: a docked time further in the past reads as more elapsed
            // time, which is what "fills faster" means here. Never below zero -
            // a negative timestamp is not a state the game produces.
            int next = docked[i] - whole;
            docked[i] = next < 0 ? 0 : next;
        }
    }

    /// <summary>Work out what each boosted slot's efficiency should be, from
    /// UNCLAMPED elapsed time capped at the ceiling.
    ///
    /// Only touches slots that actually hold a Cap item: with no items the
    /// override stays -1 and the game's own value passes through untouched,
    /// which keeps vanilla behaviour byte-identical.</summary>
    private static void ComputeEffective(ERNInterface port, SlotState state, int tick)
    {
        var docked = port.dockedTimes;
        if (docked == null) return;

        int effTime;
        try { effTime = ERNInterface.EFFICIENCY_TIME; } catch { return; }
        if (effTime <= 0) return;

        int n = Math.Min(docked.Length, ErnUpgradeRules.UpgradeNames.Length);
        for (int i = 0; i < n; i++)
        {
            if (docked[i] < 0) continue;                 // nothing docked here

            float ceiling = ErnUpgradeRules.EfficiencyCap(state, i);
            if (ceiling <= 1f) continue;                 // no boost held, no override

            // Unclamped on purpose: see Effective.
            float elapsed = (tick - docked[i]) / (float)effTime;
            if (elapsed < 0f) elapsed = 0f;
            float eff = elapsed < ceiling ? elapsed : ceiling;

            // Several ports could hold the same upgrade; the best one wins,
            // matching the game's own "is this upgrade available" behaviour.
            if (eff > Effective[i]) Effective[i] = eff;
        }
    }

    /// <summary>Confirm our name order still matches the game's constants.
    ///
    /// Not paranoia: the items are addressed BY INDEX, so a reordering in a game
    /// update would quietly apply Fire Rate items to Move Speed and every number
    /// would still look plausible.</summary>
    private static void CheckIndexOrder()
    {
        try
        {
            var expect = new (string Name, int Index)[]
            {
                ("Energy Production", ERNInterface.UPGRADE_ENERGY_PRODUCTION),
                ("Mine Production",   ERNInterface.UPGRADE_MINE_PRODUCTION),
                ("Build Speed",       ERNInterface.UPGRADE_BUILD_SPEED),
                ("Move Speed",        ERNInterface.UPGRADE_MOVE_SPEED),
                ("Fire Range",        ERNInterface.UPGRADE_FIRE_RANGE),
                ("Fire Rate",         ERNInterface.UPGRADE_FIRE_RATE),
            };
            foreach (var (name, index) in expect)
            {
                if (!ErnUpgradeRules.IsValidIndex(index)
                    || ErnUpgradeRules.UpgradeNames[index] != name)
                {
                    ModCore.Log.LogError(
                        $"ERN UPGRADE ORDER MISMATCH: the game puts '{name}' at index {index}, " +
                        $"we have '{(ErnUpgradeRules.IsValidIndex(index) ? ErnUpgradeRules.UpgradeNames[index] : "out of range")}'. " +
                        "ERN upgrade items are addressed by index and are now wrong.");
                    return;
                }
            }
            ModCore.Log.LogInfo("ERN upgrade indices match the game's constants");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"ERN index check failed: {e.Message}"); }
    }
}

/// <summary>The one place the ceiling is applied, so the two entry points below
/// cannot drift apart.</summary>
internal static class ErnCeiling
{
    public static void Scale(int index, ref float result)
    {
        try
        {
            if (!ErnUpgradeRules.IsValidIndex(index)) return;

            // The value computed from unclamped elapsed time (see
            // ErnUpgrades.Effective).
            float over = ErnUpgrades.Effective[index];
            if (over < 0f) return;                  // no Cap item or surge for this upgrade

            // MAX, never a replacement: our value must not be able to drag the
            // game's own efficiency DOWN, whatever the arithmetic does.
            if (over > result) result = over;
        }
        catch { /* never break the sim over a filler item */ }
    }
}

/// <summary>Raises the ceiling an upgrade's efficiency can reach, as the SIM
/// sees it. ERNInterface exposes efficiency twice:
///
///     GetEff(int)          instance, on one port - feeds the port UI
///     GetEfficiency(int)   STATIC, the global the units actually read
///
/// proven: ern-static-getefficiency-is-sim-read (docs/proven-requirements.json)
/// </summary>
[HarmonyPatch(typeof(ERNInterface), nameof(ERNInterface.GetEfficiency))]
public static class ErnEfficiencyPatch
{
    [HarmonyPostfix]
    public static void Postfix(int __0, ref float __result) => ErnCeiling.Scale(__0, ref __result);
}

/// <summary>The per-port instance accessor. Patched as well so the port's own
/// UI agrees with what the sim is doing.</summary>
[HarmonyPatch(typeof(ERNInterface), nameof(ERNInterface.GetEff))]
public static class ErnEffPatch
{
    [HarmonyPostfix]
    public static void Postfix(int __0, ref float __result) => ErnCeiling.Scale(__0, ref __result);
}
