using System;
using System.Collections.Generic;
using CW4Archipelago.Core;
using UnityEngine;

namespace CW4Archipelago.Appliers;

/// <summary>
/// The helpful counterparts to TrapEffects: filler items that do something for
/// the mission you are in right now, rather than a permanent stat. Why boons
/// exist as a category: see BoonRules.
///
/// Two of them mirror a trap, writing the same game field:
///
///     Ammo Drain      -> Resupply
///     Energy Drain    -> EnergyCache
///
/// Pure side effects on live game objects, so there are no unit tests here;
/// tools/trapboon-test.sh fires them from a real server.
/// </summary>
public static class BoonEffects
{
    /// <summary>Default energy granted by one Energy Cache, as a fraction of the
    /// rift lab's CURRENT ceiling. A fraction rather than a flat number so it
    /// stays meaningful after storage upgrades raise the cap.</summary>
    private const float CacheFraction = 0.5f;

    /// <summary>Is this the rift lab, whose "ammo" is the ENERGY STORE rather
    /// than a weapon's magazine?
    ///
    /// Shared by Resupply and TrapEffects.Drain so both skip the rift lab the
    /// same way. proven: resupply-reaches-riftlab-and-ghosts
    /// (docs/proven-requirements.json)
    ///
    /// TryCast works even before GameSpace.commandBase is populated - a
    /// campaign mission starts with the lab in the player's hand, so that
    /// property is null until it is placed.</summary>
    public static bool IsEnergyStore(UnitManager u)
    {
        try { if (u.TryCast<CommandBase>() != null) return true; }
        catch { }
        try
        {
            var cb = GameSpace.instance?.commandBase;
            if (cb != null && cb.Pointer == u.Pointer) return true;
        }
        catch { }
        return false;
    }

    private static GameSpace? Live(string what)
    {
        var gs = GameSpace.instance;
        if (gs == null) ModCore.Log.LogWarning($"BOON {what}: no GameSpace");
        return gs;
    }

    /// <summary>Fill every player weapon's ammo to full, once.
    ///
    /// The inverse of TrapEffects.Drain, which empties them, except that this
    /// also reaches flying units (the airship) and Drain does not. Deliberately a
    /// one-shot: it helps a fight that is happening now and leaves no permanent
    /// change behind, which is the whole point of a temporary boon.</summary>
    public static void Resupply()
    {
        var gs = Live("resupply");
        if (gs == null) return;

        int n = 0, ghosts = 0, stores = 0; float added = 0f;
        foreach (var u in AllUnits(gs))
        {
            if (u == null) continue;
            try
            {
                if (!GameUtil.IsPlayerUnit(u)) continue;
                // Skip the rift lab: its ammo is the energy store. IsPlayerUnit
                // accepts it (GameUtil.ExtraPlayerKeys has "CommandBase").
                if (IsEnergyStore(u)) { stores++; continue; }
                // Skip units still under construction: they have a MAX_AMMO
                // but are not weapons yet.
                if (u.isBuilding) { ghosts++; continue; }
                float max = u.MAX_AMMO;
                if (max <= 0f) continue;          // not an ammo user
                float a = u.ammo;
                if (a >= max) continue;           // already full
                u.ammo = max;
                added += max - a;
                n++;
            }
            catch { }
        }
        // Log the skipped-store count: it is the only direct evidence the
        // rift-lab filter ran, since the store moves on its own.
        ModCore.Log.LogInfo($"BOON resupply: filled {n} weapon(s), {added:0.##} ammo added"
                    + (ghosts > 0 ? $" (skipped {ghosts} still under construction)" : "")
                    + $" [energy stores skipped: {stores}]");
    }

    /// <summary>Drop a slug of energy into the store immediately.
    ///
    /// The store IS commandBase.ammo and the ceiling is MAX_AMMO
    /// (docs/research-findings.md, "Energy: the store is the rift lab's ammo"),
    /// so this is the same field the Energy Drain trap empties. Clamped to the
    /// ceiling: energy above MAX_AMMO is not a thing the game keeps.</summary>
    public static void EnergyCache(float fraction)
    {
        var gs = Live("energy cache");
        if (gs == null) return;
        var cb = gs.commandBase;
        if (cb == null) { ModCore.Log.LogWarning("BOON energy cache: no rift lab"); return; }

        if (fraction <= 0f) fraction = CacheFraction;
        float before = cb.ammo;
        float grant = cb.MAX_AMMO * fraction;
        float after = Mathf.Min(before + grant, cb.MAX_AMMO);
        cb.ammo = after;
        ModCore.Log.LogInfo(
            $"BOON energy cache: +{fraction:P0} of {cb.MAX_AMMO:0.#} cap = {grant:0.#} granted; " +
            $"store {before:0.#} -> {after:0.#}" +
            (after < before + grant ? " (clamped at the ceiling)" : ""));
    }

    // --- Resource caches --------------------------------------------------
    //
    // A factory's mined OUTPUT stock is Factory.producedWareCounts, reached
    // through GetProducedWares / SetProducedWares. UnitManager.waresHeld (what
    // GetWareHeld reads) is its AMMO_WARES input slots - different storage.

    /// <summary>Default stock one cache grants, per factory.</summary>
    internal const int CacheWareAmount = 10;

    /// <summary>The ware ids, read from the game rather than hard-coded. They
    /// read the same on every mission measured (proven: ware-ids-same-across-missions
    /// (docs/proven-requirements.json)). Returns -1 for an unrecognised name or
    /// if the game throws.</summary>
    internal static int WareId(string which)
    {
        try
        {
            switch (which)
            {
                case "bluite": return WaresManager.WARE_BLUITE;
                case "redon":  return WaresManager.WARE_REDON;
                case "liftic": return WaresManager.WARE_LIFTIC;
                case "greenar": return WaresManager.WARE_GREENAR;
            }
        }
        catch { }
        return -1;
    }

    /// <summary>Add stock to every player factory, once, for every ware the
    /// factory has a channel for on this mission.
    ///
    /// Whiffs with no factory, or when no factory has a channel with room for
    /// any ware - allowed for a boon;
    /// see BoonRules.ResourceCache for why it is one item covering every ware.
    /// proven: resource-cache-stacks-and-clamps (docs/proven-requirements.json)</summary>
    public static void ResourceCache()
    {
        var gs = Live("resource cache");
        if (gs == null) return;

        // One summary line per grant, not one per ware.
        var paid = new List<string>();
        var dry = new List<string>();
        foreach (var w in new[] { "bluite", "redon", "greenar", "liftic" })
        {
            int got = ResourceCacheOne(gs, w);
            if (got > 0) paid.Add($"{w} +{got}");
            else dry.Add(w);
        }
        if (paid.Count > 0)
            ModCore.Log.LogInfo(
                $"BOON resource cache: {string.Join(", ", paid)}"
                + (dry.Count > 0 ? $" (nothing added: {string.Join("/", dry)} - no channel this mission, or no channelled factory has room)" : ""));
        else
            ModCore.Log.LogInfo(
                "BOON resource cache: whiffed - no factory, or "
                + $"{string.Join("/", dry)} has no channel this mission or no room (allowed)");
    }

    /// <summary>One ware. Returns how much was actually granted, so the caller
    /// can summarise instead of every ware logging for itself.</summary>
    private static int ResourceCacheOne(GameSpace gs, string which)
    {
        int ware = WareId(which);
        if (ware < 0)
            return 0;

        int cap = int.MaxValue;
        try { cap = Factory.MAX_WARES; } catch { }

        int factories = 0, granted = 0;
        foreach (var u in AllUnits(gs))
        {
            if (u == null) continue;
            try
            {
                if (!GameUtil.IsPlayerUnit(u)) continue;
                var f = u.TryCast<Factory>();
                if (f == null) continue;
                factories++;

                // Skip wares this factory has no channel for on this mission;
                // writing one would read back as a silent "0 -> 0".
                int channel = -1;
                try { channel = f.GetChannelForWare(ware); } catch { }
                if (channel < 0)
                    continue;

                int before = f.GetProducedWares(ware);
                int want = before + CacheWareAmount;
                if (want > cap) want = cap;
                if (want <= before)
                    continue;

                f.SetProducedWares(ware, want);

                int after = f.GetProducedWares(ware);
                granted += after - before;
                // Read back, always. A write that does not land must be visible
                // as before == after rather than assumed to have worked, and a
                // failed write is never noise.
                if (after == before)
                    ModCore.Log.LogInfo(
                        $"BOON resource cache: {which} on factory {factories} ch{channel}: " +
                        $"{before} -> {after} (asked for {want}, cap {cap}, SetProducedWares)" +
                        "  <- WRITE DID NOT LAND");
            }
            catch (Exception e)
            {
                ModCore.Log.LogWarning($"BOON resource cache: factory threw {e.Message}");
            }
        }
        return granted;
    }

    // --- Field Shield: temporary invincibility ----------------------------
    //
    // Sets impervious and clears DESTROY_ON_UNEVEN_TERRAIN rather than writing
    // health, because health is only one of CW4's kill paths: see
    // docs/research-findings.md "How a unit dies: health is only one of the
    // paths". CAN_NULLIFY is deliberately NOT touched: a unit with it cleared
    // leaves GameSpace.nullifiableUnits for the rest of the mission.

    /// <summary>How long a shield lasts, in SIM TICKS.
    ///
    /// Ticks, not wall-clock seconds: Time.time keeps running while the game is
    /// paused, so a player who pauses to think would lose the boon they were
    /// just given. About 30 seconds. proven: riftlab-stun-time-and-tick-rate
    /// (docs/proven-requirements.json)</summary>
    public const int ShieldTicks = 900;

    /// <summary>Per shielded unit, the two flags to put back.</summary>
    private static readonly Dictionary<IntPtr, (bool Impervious, bool Uneven)> Shielded = new();
    private static int _shieldExpiry = -1;
    private static IntPtr _shieldGameSpace = IntPtr.Zero;

    /// <summary>Both unit collections: gs.units plus gs.flyingUnits. The
    /// airship is only in the latter.</summary>
    private static IEnumerable<UnitManager> AllUnits(GameSpace gs)
    {
        foreach (var u in gs.units) yield return u;
        var fly = gs.flyingUnits;
        if (fly != null)
            foreach (var f in fly) yield return f;
    }

    /// <summary>Make every player unit impervious for ShieldTicks.
    ///
    /// Only units GameUtil.IsPlayerUnit accepts are shielded, because an
    /// indestructible map object can make a mission unwinnable. That filter also
    /// accepts SuperTower, a neutral tower that becomes the player's once
    /// connected, so shielding one is intended.</summary>
    public static void Shield()
    {
        var gs = Live("shield");
        if (gs == null) return;

        int tick;
        try { tick = gs.tickCount; } catch { return; }

        // Re-casting while active restores FIRST, so the snapshot always holds
        // the units' original flags rather than an already-shielded unit's.
        if (Shielded.Count > 0) RestoreShield("recast");

        Shielded.Clear();
        _shieldGameSpace = gs.Pointer;
        _shieldExpiry = tick + ShieldTicks;

        int shielded = 0, skipped = 0;
        foreach (var u in AllUnits(gs))
        {
            if (u == null) continue;
            try
            {
                if (!GameUtil.IsPlayerUnit(u)) { skipped++; continue; }
                var key = u.Pointer;
                if (Shielded.ContainsKey(key)) continue;
                Shielded[key] = (u.impervious, u.DESTROY_ON_UNEVEN_TERRAIN);
                if (!u.impervious) u.impervious = true;
                if (u.DESTROY_ON_UNEVEN_TERRAIN) u.DESTROY_ON_UNEVEN_TERRAIN = false;
                shielded++;
            }
            catch { }
        }

        ModCore.Log.LogInfo(
            $"BOON shield: {shielded} unit(s) impervious for {ShieldTicks} ticks " +
            $"(until tick {_shieldExpiry}); {skipped} non-player object(s) left alone");
    }

    /// <summary>Called every tick from ModCore. Expires the shield.</summary>
    public static void Tick()
    {
        if (Shielded.Count == 0) return;

        var gs = GameSpace.instance;
        if (gs == null || gs.Pointer != _shieldGameSpace)
        {
            // Mission torn down mid-shield: DROP the snapshot rather than
            // writing through stale IL2CPP pointers.
            ModCore.Log.LogInfo(
                $"BOON shield: mission changed, dropping {Shielded.Count} snapshot(s)");
            Shielded.Clear();
            _shieldExpiry = -1;
            return;
        }

        int tick;
        try { tick = gs.tickCount; } catch { return; }
        if (tick < _shieldExpiry) return;
        RestoreShield("expired");
    }

    /// <summary>Put back exactly what Shield changed.
    ///
    /// Iterates the LIVE unit list and looks each one up, rather than walking
    /// the snapshot: IL2CPP recycles pointers, so a dead unit's entry could
    /// otherwise be written onto a live one.
    ///
    /// No health is changed, so restoring the two flags leaves nothing
    /// behind.</summary>
    private static void RestoreShield(string why)
    {
        var gs = GameSpace.instance;
        int restored = 0;
        if (gs != null)
        {
            foreach (var u in AllUnits(gs))
            {
                if (u == null) continue;
                try
                {
                    if (!Shielded.TryGetValue(u.Pointer, out var saved)) continue;
                    u.impervious = saved.Impervious;
                    u.DESTROY_ON_UNEVEN_TERRAIN = saved.Uneven;
                    restored++;
                }
                catch { }
            }
        }
        int lost = Shielded.Count - restored;
        Shielded.Clear();
        _shieldExpiry = -1;
        ModCore.Log.LogInfo(
            $"BOON shield {why}: {restored} unit(s) restored" +
            (lost > 0 ? $", {lost} no longer on the map" : ""));
    }
}
