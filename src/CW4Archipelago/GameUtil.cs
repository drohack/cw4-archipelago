using System;
using System.Collections.Generic;
using UnityEngine;

namespace CW4Archipelago;

/// <summary>
/// Shared IL2CPP-safe helpers. After LoadGame destroys the previous mission
/// scene, Resources scans can return DESTROYED instances, so everything is
/// liveness-checked; interop wrappers are compared by .Pointer, never by
/// reference (proven: interop-wrappers-compare-by-pointer
/// (docs/proven-requirements.json)).
/// </summary>
public static class GameUtil
{
    private static HashSet<string>? _playerKeys;

    // Player-buildable unit names that Core.UnitRules does not hold as such:
    // UnitRules holds BUILD-PANE KEYS, and riftlab -> CommandBase,
    // pylon -> TowerBridge, miner -> Collector, ernportal -> ERNInterface and
    // porter -> DeliveryPad + DeliveryDrone (proven: porter-is-deliverypad-and-drone
    // (docs/proven-requirements.json)) have different unit names. Plus pads,
    // drones and units with no item. SuperTower, Reactor, StoragePad and Stash
    // are listed unverified (no player build of them is proven; the
    // SuperTowerButton is PYLON's and places a TowerBridge), and SuperTower is
    // also pre-placed on maps as a neutral tower that becomes the player's once
    // connected. Mapping and how to re-derive it: see docs/research-findings.md
    // "Unit naming: build-pane keys vs unit names (2026-08-28)".
    private static readonly string[] ExtraPlayerKeys =
    {
        "ern", "CommandBase", "TowerBridge",
        "Collector", "CollectorPanel3", "CollectorPanel5",
        "ERNInterface", "SuperTower", "Reactor",
        "DeliveryPad", "DeliveryDrone", "StoragePad", "Stash",
        "TerpDrone", "GreenarDrone", "Bomber", "ACBomber", "Rocket",
    };

    /// <summary>Whether a unit is the player's. UnitManager.enemy does not
    /// separate player from hostile units (proven:
    /// enemy-flags-do-not-identify-hostiles (docs/proven-requirements.json)), so
    /// this matches the unit names the player can build through
    /// UnitManager.GetDataName(), plus player CMODs.</summary>
    public static bool IsPlayerUnit(UnitManager u)
    {
        // ItemAlsoUnlocks too: the greenar refinery has no item of its own
        // (Factory unlocks it), but it is the player's building.
        _playerKeys ??= new HashSet<string>(
            System.Linq.Enumerable.Concat(
                System.Linq.Enumerable.Concat(Core.UnitRules.AlwaysAvailable, Core.UnitRules.ItemToUnit.Values),
                System.Linq.Enumerable.Concat(
                    System.Linq.Enumerable.SelectMany(Core.UnitRules.ItemAlsoUnlocks.Values, v => v),
                    ExtraPlayerKeys)),
            StringComparer.OrdinalIgnoreCase);
        try
        {
            if (u == null || u.enemy) return false;
            var key = u.GetDataName();
            if (key == null) return false;
            if (_playerKeys.Contains(key)) return true;
            // A CMOD unit's GetDataName() returns a GUID, never a name, so no
            // name list can match one - and airship, bertha and sweeper are
            // CMODs.
            //
            // The ownership test is data-driven on purpose, so a new custom unit
            // needs no code change: a non-empty playerMenuUnitName means the unit
            // is offered in the PLAYER's build menu, which cleanly separates the
            // three player CMODs from the map/editor-only ones.
            return IsPlayerCmod(key);
        }
        catch { return false; }
    }

    /// <summary>Whether a CMOD GUID belongs to a unit the player can build.
    /// Mirrors DevTools.IsPlayerCmod - kept as its own copy because the two
    /// plugins must not depend on each other.</summary>
    private static bool IsPlayerCmod(string guid)
    {
        try
        {
            var cmods = GameSpace.instance?.cmods;
            if (cmods == null || !cmods.ContainsKey(guid)) return false;
            var cmod = cmods[guid];
            if (cmod == null) return false;
            return !string.IsNullOrEmpty(cmod.playerMenuUnitName);
        }
        catch { return false; }
    }

    public static bool IsAlive(Component c)
    {
        try
        {
            if (c == null) return false;
            var go = c.gameObject;
            if (go == null) return false;
            return go.scene.IsValid();
        }
        catch { return false; }
    }

    public static LeftPane? FindLeftPane()
    {
        try
        {
            var lp = GameSpace.instance?.leftPane;
            if (IsAlive(lp)) return lp;
        }
        catch { }
        var all = Resources.FindObjectsOfTypeAll<LeftPane>();
        if (all == null) return null;
        foreach (var lp in all)
            if (IsAlive(lp)) return lp;
        return null;
    }

    public static List<UnitBuildPane> AllPanes(bool includeInactive)
    {
        var result = new List<UnitBuildPane>();
        var lp = FindLeftPane();
        if (lp != null)
        {
            foreach (var pn in new[] { lp.structUnitBuildPane, lp.weaponUnitBuildPane,
                                       lp.airUnitBuildPane, lp.specialUnitBuildPane,
                                       lp.customUnitBuildPane })
                if (IsAlive(pn) && (includeInactive || pn.gameObject.activeInHierarchy))
                    result.Add(pn);
            return result;
        }
        var all = includeInactive
            ? Resources.FindObjectsOfTypeAll<UnitBuildPane>()
            : UnityEngine.Object.FindObjectsOfType<UnitBuildPane>();
        if (all != null)
            foreach (var p in all)
                if (IsAlive(p)) result.Add(p);
        return result;
    }

    public static void NativeRefresh(LeftPane lp, bool pickTab)
    {
        lp.RefreshUnitBuildPanes();
        if (pickTab)
            lp.PickActiveTab();
    }

    /// <summary>Keep exactly one pane active - the selected tab's (or a forced target).</summary>
    public static void ResyncStrip(LeftPane lp, UnitBuildPane? forcedTarget = null)
    {
        UnitBuildPane? target = forcedTarget;
        if (target == null)
        {
            target = lp.structUnitBuildPane;
            if (lp.weaponTab != null && lp.weaponTab.isOn) target = lp.weaponUnitBuildPane;
            else if (lp.airTab != null && lp.airTab.isOn) target = lp.airUnitBuildPane;
            else if (lp.specialTab != null && lp.specialTab.isOn) target = lp.specialUnitBuildPane;
            else if (lp.customTab != null && lp.customTab.isOn) target = lp.customUnitBuildPane;
        }
        var targetPtr = target != null ? target.Pointer : IntPtr.Zero;
        foreach (var pn in new[] { lp.structUnitBuildPane, lp.weaponUnitBuildPane,
                                   lp.airUnitBuildPane, lp.specialUnitBuildPane,
                                   lp.customUnitBuildPane })
            if (pn != null)
                pn.gameObject.SetActive(pn.Pointer == targetPtr);
    }

    /// <summary>The surface height at a map position.
    ///
    /// CW4 terrain has height, so a world position is only meaningful once its
    /// Y comes from the ground UNDER it. Taking Y from some other unit puts the
    /// new one underground wherever the terrain rises (proven:
    /// spawn-at-anchor-height-buries-units (docs/proven-requirements.json)).
    ///
    /// Same call the trap effects use for their own placement
    /// (TrapEffects.CellToWorld). Returns the fallback if the game refuses.</summary>
    public static float GroundHeight(float x, float z, float fallback = 0f)
    {
        try
        {
            return UnitManager.GetMinHeight(
                new UnityEngine.Vector3(x, 0f, z), 0f, 0, false, false, false);
        }
        catch { return fallback; }
    }

    /// <summary>A position beside <paramref name="origin"/>, sitting ON the
    /// ground rather than at the origin's own height.</summary>
    public static UnityEngine.Vector3 OnGroundNear(UnityEngine.Vector3 origin, float dx, float dz)
    {
        float x = origin.x + dx, z = origin.z + dz;
        return new UnityEngine.Vector3(x, GroundHeight(x, z, origin.y), z);
    }
}
