using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;

namespace CW4DevTools;

/// <summary>
/// The dev cheats, each toggled by config, hotkey or set:. The unit cheats
/// (InstantBuild, InfiniteResources, Indestructible) touch only the player's
/// units, never map content. FreezeCreeper, GameSpeed and AllBuildings are
/// global, and the one-shots write fog and objectives.
///
/// TOGGLING A CHEAT OFF MUST UNDO IT. Changed parameters are snapshotted on
/// first apply and restored on release (AllBuildings, GameSpeed, Indestructible,
/// the InfiniteResources energy ceiling); FreezeCreeper restores 1.0 (see
/// CreeperMultiplierDefault). Snapshots are dropped on mission change so one
/// mission's values are never restored into another.
///
/// Grants (a finished build, ammo, health, energy) are not undone, so they
/// must be valid values, never invented ones (see TopUpUnit).
/// </summary>
public static class DevTools
{
    private static ManualLogSource _log = null!;
    private static DevCommands? _cmd;

    public static void Init(ManualLogSource log)
    {
        _log = log;
        _cmd = new DevCommands(log);
    }

    /// <summary>The Home-key diagnostic, reachable from the command channel too.</summary>
    public static void DumpUnitsNow()
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVTOOLS: no GameSpace to dump"); return; }
        DumpUnits(gs);
    }

    // Availability flags the game exposes on BuildUnitManager. This mirrors the
    // full set (26); "all buildings" simply forces every one true. Kept as its
    // own copy on purpose - this plugin must not depend on the randomizer.
    private static readonly List<Action<BuildUnitManager, bool>> Setters = new()
    {
        (b, v) => b.riftLabAvailable = v,       (b, v) => b.towerAvailable = v,
        (b, v) => b.pylonAvailable = v,         (b, v) => b.minerAvailable = v,
        (b, v) => b.factoryAvailable = v,       (b, v) => b.ernPortalAvailable = v,
        (b, v) => b.greenarRefineryAvailable = v, (b, v) => b.terpAvailable = v,
        (b, v) => b.porterAvailable = v,        (b, v) => b.cannonAvailable = v,
        (b, v) => b.mortarAvailable = v,        (b, v) => b.sprayerAvailable = v,
        (b, v) => b.sniperAvailable = v,        (b, v) => b.missileLauncherAvailable = v,
        (b, v) => b.nullifierAvailable = v,     (b, v) => b.runwayAvailable = v,
        (b, v) => b.bomberPadAvailable = v,     (b, v) => b.acBomberPadAvailable = v,
        (b, v) => b.rocketPadAvailable = v,     (b, v) => b.platformAvailable = v,
        (b, v) => b.shieldAvailable = v,        (b, v) => b.microRiftAvailable = v,
        (b, v) => b.chronatAvailable = v,       (b, v) => b.airshipAvailable = v,
        (b, v) => b.berthaAvailable = v,        (b, v) => b.sweeperAvailable = v,
    };

    // Read side of Setters, in the same order, so AllBuildings can restore the
    // mission's own flags.
    private static readonly List<Func<BuildUnitManager, bool>> Getters = new()
    {
        b => b.riftLabAvailable,
        b => b.towerAvailable,
        b => b.pylonAvailable,
        b => b.minerAvailable,
        b => b.factoryAvailable,
        b => b.ernPortalAvailable,
        b => b.greenarRefineryAvailable,
        b => b.terpAvailable,
        b => b.porterAvailable,
        b => b.cannonAvailable,
        b => b.mortarAvailable,
        b => b.sprayerAvailable,
        b => b.sniperAvailable,
        b => b.missileLauncherAvailable,
        b => b.nullifierAvailable,
        b => b.runwayAvailable,
        b => b.bomberPadAvailable,
        b => b.acBomberPadAvailable,
        b => b.rocketPadAvailable,
        b => b.platformAvailable,
        b => b.shieldAvailable,
        b => b.microRiftAvailable,
        b => b.chronatAvailable,
        b => b.airshipAvailable,
        b => b.berthaAvailable,
        b => b.sweeperAvailable
    };

    /// <summary>Build-pane keys for Getters, in the SAME ORDER. DumpAvailability
    /// checks the count, not the order, so an entry that slips by one reports
    /// every mission wrongly and looks fine.
    ///
    /// The spelling matches BuildUnitManager.SetAvailable and the randomizer's
    /// UnitRules.</summary>
    private static readonly string[] AvailabilityNames =
    {
        "riftlab", "tower", "pylon", "miner", "factory", "ernportal",
        "greenarrefinery", "terp", "porter", "cannon", "mortar", "sprayer",
        "sniper", "missilelauncher", "nullifier", "runway", "bomberpad",
        "acbomberpad", "rocketpad", "platform", "shield", "microrift",
        "chronat", "airship", "bertha", "sweeper"
    };

    /// <summary>What THIS mission makes available, as the mission set it.
    ///
    /// The point is the negative: a map that does not offer a Terp cannot
    /// require one.
    ///
    /// TWO LIMITS:
    ///   - This is the set AT BOOT. Some missions grant units on player
    ///     progress, so a unit absent here may still arrive later.
    ///   - The randomizer's UnitGate rewrites all 26 flags every frame, so with
    ///     it installed this reports the AP-allowed set instead. Park it.
    /// Reports whether AllBuildings is forcing the flags, because that would
    /// make every mission look identical and the reading worthless.
    /// proven: buildings-dump-reports-real-availability (docs/proven-requirements.json)</summary>
    public static void DumpAvailability()
    {
        var gs = GameSpace.instance;
        var bum = gs?.buildUnitManager;
        if (bum == null) { _log.LogWarning("DEVBUILD: no BuildUnitManager - boot a mission first"); return; }
        if (Getters.Count != AvailabilityNames.Length)
        {
            _log.LogWarning($"DEVBUILD: {Getters.Count} getters but {AvailabilityNames.Length} " +
                            "names - the lists have drifted, refusing to report");
            return;
        }

        var on = new System.Text.StringBuilder();
        var off = new System.Text.StringBuilder();
        int n = 0;
        for (int i = 0; i < Getters.Count; i++)
        {
            bool v;
            try { v = Getters[i](bum); }
            catch (Exception e) { _log.LogWarning($"DEVBUILD {AvailabilityNames[i]}: {e.Message}"); continue; }
            if (v) { on.Append(on.Length > 0 ? "," : "").Append(AvailabilityNames[i]); n++; }
            else { off.Append(off.Length > 0 ? "," : "").Append(AvailabilityNames[i]); }
        }

        string spec = ""; try { spec = GameSpace.specifierToApply ?? ""; } catch { }
        _log.LogWarning($"DEVBUILD mission='{spec}' forcedByCheat={_forcedAll} available={n}/{Getters.Count}");
        _log.LogWarning($"DEVBUILD ON : {on}");
        _log.LogWarning($"DEVBUILD OFF: {off}");
    }

    private static bool[]? _savedAvail;
    private static bool _forcedAll;


    // Data names (GetDataName, matched case-insensitively) that are the
    // player's. A whitelist on purpose: missing a player building is an
    // annoyance, but missing a HOSTILE type would make an emitter
    // indestructible. Neither UnitManager.enemy nor UnitConstants.ENEMY tells
    // player from enemy (proven: enemy-flags-do-not-identify-hostiles,
    // docs/proven-requirements.json).
    //
    // Only registry names match. GetDataName never returns a build-pane key,
    // and CMOD units report a GUID, so these entries match nothing: riftlab,
    // pylon, miner, ernportal, porter (pane keys) and Airship, Bertha, Sweeper
    // (CMODs, caught by IsPlayerCmod); see also proven:
    // unit-registry-lacks-pane-keys (docs/proven-requirements.json). If a
    // building is skipped, DumpUnits (Home) prints its real name.
    // See docs/research-findings.md "Unit naming: build-pane keys vs unit names".
    // Own copy of GameUtil's list: this plugin must not depend on the randomizer.
    private static readonly HashSet<string> PlayerKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        // Core base
        "CommandBase", "riftlab", "Tower", "SuperTower", "TowerBridge", "pylon",
        // Economy
        "Collector", "CollectorPanel3", "CollectorPanel5", "miner",
        "Factory", "GreenarRefinery", "ERNInterface", "ernportal", "ERN",
        "StoragePad", "Stash", "DeliveryPad", "DeliveryDrone", "porter", "Reactor",
        // Weapons
        "Cannon", "Mortar", "Sprayer", "Sniper", "MissileLauncher", "Nullifier",
        "Bertha", "Sweeper",
        // Air
        "Runway", "BomberPad", "Bomber", "ACBomberPad", "ACBomber",
        "RocketPad", "Rocket", "Airship",
        // Utility
        "Terp", "TerpDrone", "GreenarDrone", "Platform", "Shield", "Microrift", "Chronat",
    };

    internal static bool IsPlayerUnit(UnitManager u)
    {
        try
        {
            if (u == null) return false;
            var key = u.GetDataName();
            if (key == null) return false;
            if (PlayerKeys.Contains(key)) return true;

            // CMOD units (airship, bertha, sweeper and any custom unit) report a
            // GUID as their data name, so no name list matches them. A CMod
            // with a non-empty playerMenuUnitName is in the PLAYER's build
            // menu, so it is the player's.
            return IsPlayerCmod(key);
        }
        catch { return false; }
    }

    /// <summary>Both unit collections. Flying units are NOT in gs.units.</summary>
    private static IEnumerable<UnitManager> AllUnits(GameSpace gs)
    {
        foreach (var u in gs.units) yield return u;
        var fly = gs.flyingUnits;
        if (fly != null)
            foreach (var f in fly) yield return f;
    }

    private static int CountPlayerCmods(GameSpace gs)
    {
        int n = 0;
        try
        {
            var cmods = gs.cmods;
            if (cmods != null)
                foreach (var kv in cmods)
                {
                    try { if (!string.IsNullOrEmpty(kv.Value?.playerMenuUnitName)) n++; } catch { }
                }
        }
        catch { }
        return n;
    }

    // Unit pointers present at mission start: the map's own content.
    private static readonly HashSet<IntPtr> PreExisting = new();
    private static bool _preExistingCaptured;

    private static bool IsPreExisting(UnitManager u)
    {
        try { return PreExisting.Contains(u.Pointer); }
        catch { return false; }
    }

    /// <summary>Snapshot the map's units once per mission, so everything built
    /// afterwards is known to be the player's.</summary>
    private static void CapturePreExisting(GameSpace gs)
    {
        PreExisting.Clear();
        try
        {
            foreach (var u in AllUnits(gs))
            {
                if (u == null) continue;
                try { PreExisting.Add(u.Pointer); } catch { }
            }
        }
        catch { }
        _preExistingCaptured = true;
        _log.LogInfo($"DEVTOOLS: {PreExisting.Count} pre-existing map unit(s) will not be touched");
    }

    private static bool IsPlayerCmod(string guid)
    {
        try
        {
            var cmods = GameSpace.instance?.cmods;
            if (cmods == null) return false;
            if (!cmods.ContainsKey(guid)) return false;
            var cmod = cmods[guid];
            if (cmod == null) return false;
            var menuName = cmod.playerMenuUnitName;
            return !string.IsNullOrEmpty(menuName);
        }
        catch { return false; }
    }

    public static void SafeTick()
    {
        try { Tick(); }
        catch (Exception e) { _log.LogError($"dev tick failed: {e.Message}"); }
    }

    private static IntPtr _lastGameSpace = IntPtr.Zero;
    private static int _captureCountdown;

    private static void Tick()
    {
        _cmd?.Tick();
        Hotkeys();
        if (DevConfig.ShowOverlay.Value) DevOverlay.Tick();

        var gs = GameSpace.instance;
        if (gs == null) { _lastGameSpace = IntPtr.Zero; return; }
        if (GameSpace.editMode) return;

        if (gs.Pointer != _lastGameSpace)
        {
            _lastGameSpace = gs.Pointer;
            // Drop every snapshot: restoring one mission's values into another
            // would be worse than not restoring at all.
            _forcedAll = false;
            _savedAvail = null;
            _savedSpeed = -1;
            _savedMaxAmmo = -1f;
            _frozen = false;
            _toughApplied = false;
            _savedTough.Clear();
            _preExistingCaptured = false;
            _captureCountdown = 120;   // ~2s: let the map finish spawning its units
            // Per-mission diagnostics, so each mission reports afresh.
            _completed.Clear();
            _skipped.Clear();
            _log.LogInfo($"DEVTOOLS: new mission - {DevConfig.Summary()}");
            if (DevConfig.DumpUnitsOnStart.Value) DumpUnits(gs);
        }

        if (!_preExistingCaptured)
        {
            if (--_captureCountdown > 0) return;   // nothing applied until the map settles
            CapturePreExisting(gs);
        }

        ApplyAllBuildings(gs);   // handles both on and the off transition
        if (DevConfig.InfiniteResources.Value) TopUpEnergy(gs); else ReleaseEnergy(gs);
        ApplyGenerationBonus(gs);
        ApplyGameSpeed(gs);
        ApplyCreeperFreeze(gs);

        bool build = DevConfig.InstantBuild.Value;
        bool res = DevConfig.InfiniteResources.Value;
        bool tough = DevConfig.Indestructible.Value;
        // Indestructible sets flags ON units, so turning it off needs one more
        // pass to restore them; without this term the early return below would
        // skip that pass.
        bool releaseTough = !tough && _toughApplied;
        if (!build && !res && !tough && !releaseTough) return;

        try
        {
            foreach (var u in AllUnits(gs)) Apply(u, build, res, tough);
        }
        catch { }

        if (releaseTough)
        {
            _toughApplied = false;
            _savedTough.Clear();
            _log.LogInfo("DEVTOOLS: Indestructible off - unit damage flags restored");
        }
    }

    private static void Apply(UnitManager u, bool build, bool res, bool tough)
    {
        if (u == null) return;
        try
        {
            // Never touch map content. PlayerKeys cannot tell a player's
            // SuperTower or Stash from one the map placed, and an indestructible
            // map object can make a mission unwinnable. Units present at
            // mission start are the map's; later ones are the player's.
            if (IsPreExisting(u)) return;

            if (!IsPlayerUnit(u))
            {
                ReportSkippedBuild(u);
                return;
            }

            if (build) FinishBuild(u);
            if (res) TopUpUnit(u);
            if (tough) MakeTough(u);
            else if (_toughApplied) ReleaseTough(u);
        }
        catch { /* unit mid-teardown */ }
    }

    // What each unit's damage flags were before Indestructible touched them.
    // Keyed by pointer and cleared on release and on mission change, so a dead
    // unit's entry can never be restored onto a live one.
    private static readonly Dictionary<IntPtr, (bool Impervious, bool Uneven)> _savedTough = new();
    private static bool _toughApplied;

    /// <summary>Keep one of the player's units alive: set impervious, clear
    /// DESTROY_ON_UNEVEN_TERRAIN, and clamp health. Health alone misses the
    /// destroy paths that never touch it (docs/research-findings.md "How a unit
    /// dies: health is only one of the paths"). The clamp stays because
    /// impervious only stops NEW damage.
    /// proven: indestructible-needs-impervious-not-health (docs/proven-requirements.json)</summary>
    private static void MakeTough(UnitManager u)
    {
        try
        {
            var key = u.Pointer;
            if (!_savedTough.ContainsKey(key))
                _savedTough[key] = (u.impervious, u.DESTROY_ON_UNEVEN_TERRAIN);
            _toughApplied = true;

            if (!u.impervious) u.impervious = true;
            if (u.DESTROY_ON_UNEVEN_TERRAIN) u.DESTROY_ON_UNEVEN_TERRAIN = false;

            float max = u.MAX_HEALTH;
            if (max > 0f && u.health < max) u.health = max;
        }
        catch { }
    }

    /// <summary>Put back exactly what MakeTough changed. Health is deliberately
    /// left where it is: a grant cannot be un-granted, and re-damaging a unit on
    /// release would be a surprise rather than a revert.</summary>
    private static void ReleaseTough(UnitManager u)
    {
        try
        {
            if (!_savedTough.TryGetValue(u.Pointer, out var saved)) return;
            u.impervious = saved.Impervious;
            u.DESTROY_ON_UNEVEN_TERRAIN = saved.Uneven;
        }
        catch { }
    }

    /// <summary>Finish a unit under construction. CompleteTheBuild(force) skips
    /// the remaining cost as well as the wait.
    ///
    /// isBuilding is the only signal: HasBuildBar/BuildBarCubes describe the
    /// bar, not progress, and are true on finished units too.
    /// proven: hasbuildbar-true-on-finished-units (docs/proven-requirements.json)
    /// </summary>
    private static void FinishBuild(UnitManager u)
    {
        bool building;
        try { building = u.isBuilding; } catch { return; }
        if (!building) return;

        try { u.CompleteTheBuild(true); } catch { }

        // One line per unit type, so the log shows which buildings InstantBuild
        // reached. proven: instantbuild-reaches-pylon-and-miner
        // (docs/proven-requirements.json)
        try
        {
            var key = u.GetDataName() ?? "?";
            if (_completed.Add(key)) _log.LogInfo($"DEVTOOLS: instant-built '{key}'");
        }
        catch { }
    }

    private static readonly HashSet<string> _completed = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _skipped = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A unit that is under construction but fails the player filter is
    /// usually (Pod also builds, so not always) a player building missing from
    /// PlayerKeys. Keyed on isBuilding, not HasBuildBar.
    ///
    /// A porter is DeliveryPad plus DeliveryDrone, both in PlayerKeys.
    /// proven: porter-is-deliverypad-and-drone (docs/proven-requirements.json)
    ///
    /// Strider, Workall, Transformer and Max are map/editor units and trip this
    /// when spawned.
    /// proven: strider-workall-transformer-max-not-player (docs/proven-requirements.json)</summary>
    private static void ReportSkippedBuild(UnitManager u)
    {
        try
        {
            if (!u.isBuilding) return;
            var key = u.GetDataName() ?? "?";
            if (!_skipped.Add(key)) return;
            _log.LogWarning(
                $"DEVTOOLS: '{key}' ({u.GetIl2CppType().Name}) is building but is not in the " +
                "player list, so the cheats are skipping it. If it is yours, add that name to " +
                "DevTools.PlayerKeys and GameUtil.ExtraPlayerKeys - see " +
                "docs/research-findings.md, 'Unit naming'.");
        }
        catch { }
    }

    /// <summary>Top up what this unit holds: fill each slot in AMMO_WARES to the
    /// amount it asks for, then set u.ammo LAST. Weapon ammo is ware-backed, so
    /// the final assignment corrects whatever the ware writes did. This covers
    /// factories and weapons without telling them apart.</summary>
    private static void TopUpUnit(UnitManager u)
    {
        // Never above AMMO_WARES (ware type -> required amount): a unit over
        // capacity believes it is full, refuses deliveries, and stays that way
        // after the cheat is off.
        // proven: ware-overfill-blocks-deliveries (docs/proven-requirements.json)
        Il2CppSystem.Collections.Generic.Dictionary<int, int>? wants = null;
        try { wants = u.AMMO_WARES; } catch { }

        bool changed = false;
        if (wants != null)
        {
            foreach (var kv in wants)
            {
                try
                {
                    int slot = kv.Key;
                    float want = kv.Value;
                    if (want <= 0f) continue;
                    if (u.GetWareHeld(slot) >= want) continue;
                    u.SetWareHeld(slot, want);
                    changed = true;
                }
                catch { }
            }
        }

        if (changed)
        {
            try { u.UpdateBarsFromWaresHeld(-1); } catch { }
        }

        // LAST, deliberately: the ware writes above can disturb ware-backed ammo.
        try
        {
            float maxAmmo = u.MAX_AMMO;
            if (maxAmmo > 0f && u.ammo < maxAmmo) u.ammo = maxAmmo;
        }
        catch { }
    }

    private const int WareSlots = 16;

    /// <summary>The rift lab's MAX_AMMO before InfiniteResources raised it; -1
    /// when not raised.</summary>
    private static float _savedMaxAmmo = -1f;

    /// <summary>Extra energy per second, set by energy:gen and added to the rift
    /// lab's ammo by ApplyGenerationBonus.</summary>
    public static float GenerationBonus;

    /// <summary>Adds GenerationBonus per second to the rift lab's ammo, where
    /// CW4's energy lives (docs/research-findings.md "Energy: the store is the
    /// rift lab's ammo"). The GEN readout is not written: the sim recomputes it.
    /// proven: energy-store-is-riftlab-ammo (docs/proven-requirements.json)</summary>
    private static void ApplyGenerationBonus(GameSpace gs)
    {
        if (GenerationBonus <= 0f) return;
        try
        {
            var cb = gs.commandBase;
            if (cb == null) return;
            cb.ammo = Mathf.Min(cb.ammo + GenerationBonus * Time.deltaTime, cb.MAX_AMMO);
        }
        catch { }
    }

    /// <summary>Infinite energy: raise the rift lab's MAX_AMMO to EnergyFloor
    /// and keep its ammo there. The store IS that ammo; energyStore and
    /// energyProduction are mirrors the sim recomputes, so they are not written
    /// (docs/research-findings.md "What is NOT the energy economy").
    /// ReleaseEnergy restores the ceiling.
    /// proven: energy-store-is-riftlab-ammo (docs/proven-requirements.json)</summary>
    private static void TopUpEnergy(GameSpace gs)
    {
        CommandBase? cb = null;
        try { cb = gs.commandBase; } catch { }
        if (cb == null) return;

        try
        {
            if (_savedMaxAmmo < 0f) _savedMaxAmmo = cb.MAX_AMMO;
            if (cb.MAX_AMMO < EnergyFloor) cb.MAX_AMMO = EnergyFloor;
            if (cb.ammo < EnergyFloor) cb.ammo = EnergyFloor;
        }
        catch { }
    }

    /// <summary>Put the rift lab's energy ceiling back. The energy itself is a
    /// grant and is left alone - it drains on its own, and yanking a player's
    /// stored energy mid-mission would read as a bug rather than a revert.</summary>
    private static void ReleaseEnergy(GameSpace gs)
    {
        if (_savedMaxAmmo < 0f) return;
        CommandBase? cb = null;
        try { cb = gs.commandBase; } catch { }
        if (cb != null)
        {
            try
            {
                cb.MAX_AMMO = _savedMaxAmmo;
                if (cb.ammo > _savedMaxAmmo) cb.ammo = _savedMaxAmmo;
            }
            catch { }
        }
        _log.LogInfo($"DEVTOOLS: InfiniteResources off - rift lab energy ceiling restored to {_savedMaxAmmo:0}");
        _savedMaxAmmo = -1f;
    }

    private const float EnergyFloor = 100000f;

    /// <summary>Forces every building available while on, and RESTORES what the
    /// mission had when switched off. The snapshot is taken on the first force and
    /// dropped on mission change, so a restore never writes another mission's
    /// values. The build panes are rebuilt afterwards or the sidebar keeps showing
    /// the removed buildings.</summary>
    private static void ApplyAllBuildings(GameSpace gs)
    {
        BuildUnitManager? bum = null;
        try { bum = gs.buildUnitManager; } catch { }
        if (bum == null) return;

        bool want = DevConfig.AllBuildings.Value;

        if (want)
        {
            if (!_forcedAll)
            {
                var snap = new bool[Getters.Count];
                for (int i = 0; i < Getters.Count; i++)
                {
                    try { snap[i] = Getters[i](bum); } catch { }
                }
                _savedAvail = snap;
                _forcedAll = true;
                _log.LogInfo("DEVTOOLS: AllBuildings on - saved the mission's own availability");
            }
            // Re-applied every frame: the game rewrites these itself.
            foreach (var set in Setters)
            {
                try { set(bum, true); } catch { }
            }
            return;
        }

        if (!_forcedAll) return;

        var saved = _savedAvail;
        if (saved != null)
            for (int i = 0; i < Setters.Count && i < saved.Length; i++)
            {
                try { Setters[i](bum, saved[i]); } catch { }
            }
        _forcedAll = false;
        _savedAvail = null;
        RefreshPanes(gs);
        _log.LogInfo("DEVTOOLS: AllBuildings off - restored the mission's availability");
    }

    /// <summary>Rebuild the build strip so removed buildings actually disappear.</summary>
    private static void RefreshPanes(GameSpace gs)
    {
        try { gs.leftPane?.RefreshUnitBuildPanes(); }
        catch (Exception e) { _log.LogWarning($"DEVTOOLS: pane refresh failed: {e.Message}"); }
    }

    private static int _savedSpeed = -1;

    /// <summary>The in-game buttons cap at 4x; GAME_SPEED itself does not.
    /// Snapshots the game's own speed on the first force and puts it back on
    /// release - see docs/developing.md "Two invariants the cheats must keep".</summary>
    private static void ApplyGameSpeed(GameSpace gs)
    {
        int want = DevConfig.GameSpeed.Value;

        if (want <= 0)
        {
            if (_savedSpeed < 0) return;
            try { gs.GAME_SPEED = _savedSpeed; } catch { }
            _log.LogInfo($"DEVTOOLS: GameSpeed off - restored the game's speed ({_savedSpeed})");
            _savedSpeed = -1;
            return;
        }

        if (_savedSpeed < 0)
        {
            try { _savedSpeed = gs.GAME_SPEED; } catch { _savedSpeed = 1; }
        }
        try { if (gs.GAME_SPEED != want) gs.GAME_SPEED = want; } catch { }
    }

    // Only written on a transition: the multiplier is a sim parameter, and
    // hammering it every frame would fight the game's own bookkeeping.
    private static bool _frozen;

    // World has SetCreeperTransferMultiplier but NO getter, so the pre-freeze
    // value cannot be read back. Release restores 1.0, assumed to be the
    // game's default.
    private const float CreeperMultiplierDefault = 1f;

    /// <summary>Stops creeper and anti-creeper moving, so a map can be studied
    /// without losing it. Emitters keep producing - the fluid just does not
    /// flow, which is the point: the map stays as authored.</summary>
    private static void ApplyCreeperFreeze(GameSpace gs)
    {
        bool want = DevConfig.FreezeCreeper.Value;
        if (want == _frozen) return;
        var w = gs.world;
        if (w == null) return;
        try
        {
            w.SetCreeperTransferMultiplier(want ? 0f : CreeperMultiplierDefault);
            _frozen = want;
            _log.LogInfo($"DEVTOOLS: creeper flow {(want ? "FROZEN" : "restored")}");
        }
        catch (Exception e) { _log.LogWarning($"DEVTOOLS: freeze failed: {e.Message}"); }
    }

    /// <summary>One-shot: clears the fog layer so the whole map is visible.</summary>
    private static void RevealFog(GameSpace gs)
    {
        var w = gs.world;
        if (w == null) return;
        int fog = 0, done = 0;
        try
        {
            for (int x = 0; x < World.WORLD_CELL_WIDTH; x++)
                for (int y = 0; y < World.WORLD_CELL_HEIGHT; y++)
                {
                    // fogTerrain is the map's fog DEFINITION; isFogTerrain is the
                    // derived "currently dark" flag and goes false as soon as a
                    // cell is revealed, so keying off it would find nothing.
                    short f = w.GetFogTerrain(x, y);
                    if (f <= 0) continue;
                    fog++;
                    w.SetDeFogTerrain(x, y, f);
                    done++;
                }
        }
        catch (Exception e) { _log.LogWarning($"DEVTOOLS: reveal failed: {e.Message}"); return; }
        _log.LogWarning(fog == 0
            ? "DEVTOOLS: this mission has no fog"
            : $"DEVTOOLS: revealed {done}/{fog} fog cell(s)");
    }

    /// <summary>One-shot: marks every objective complete, to leave a mission
    /// early once you know what it needed.</summary>
    private static void CompleteObjectives(GameSpace gs)
    {
        var w = gs.world;
        var mo = w?.missionObjectives;
        if (w == null || mo == null) { _log.LogWarning("DEVTOOLS: no objectives"); return; }
        int n = 0;
        for (int i = 0; i < mo.Length; i++)
        {
            try { w.AcquireMissionObjective(i, false); n++; } catch { }
        }
        _log.LogWarning($"DEVTOOLS: marked {n} objective slot(s) complete");
    }

    // --- hotkeys ----------------------------------------------------------

    private static void Hotkeys()
    {
        Toggle(DevConfig.KeyInstantBuild.Value, DevConfig.InstantBuild, "InstantBuild");
        Toggle(DevConfig.KeyAllBuildings.Value, DevConfig.AllBuildings, "AllBuildings");
        Toggle(DevConfig.KeyInfiniteResources.Value, DevConfig.InfiniteResources, "InfiniteResources");
        Toggle(DevConfig.KeyIndestructible.Value, DevConfig.Indestructible, "Indestructible");
        Toggle(DevConfig.KeyFreezeCreeper.Value, DevConfig.FreezeCreeper, "FreezeCreeper");

        if (Pressed(DevConfig.KeyGameSpeed.Value))
        {
            int[] cycle = { 0, 2, 4, 8, 16 };
            int i = Array.IndexOf(cycle, DevConfig.GameSpeed.Value);
            DevConfig.GameSpeed.Value = cycle[(i < 0 ? 0 : i + 1) % cycle.Length];
            _log.LogWarning($"DEVTOOLS: GameSpeed {(DevConfig.GameSpeed.Value == 0 ? "left to the game" : "x" + DevConfig.GameSpeed.Value)}");
        }

        // One-shot actions need a live mission.
        bool fog = Pressed(DevConfig.KeyRevealFog.Value);
        bool win = Pressed(DevConfig.KeyWinMission.Value);
        bool dump = Pressed(DevConfig.KeyDumpUnits.Value);
        if (!fog && !win && !dump) return;
        var gs = GameSpace.instance;
        if (gs == null || GameSpace.editMode) return;
        if (fog) RevealFog(gs);
        if (win) CompleteObjectives(gs);
        if (dump) DumpUnits(gs);
    }

    /// <summary>Why a cheat might skip a building: if a unit's DATA name is not
    /// in PlayerKeys, IsPlayerUnit rejects it and every cheat passes it over.
    /// The rift lab already proved the build-pane key and the data name can
    /// differ ("riftlab" vs "CommandBase"), so this prints both the game's own
    /// name registry and the live verdict per unit.</summary>
    private static void DumpUnits(GameSpace gs)
    {
        try
        {
            var ud = gs.unitData;
            var consts = ud?.unitConstants;
            if (consts != null)
            {
                // Grouped by UnitConstants.ENEMY for reference only: it reads
                // false for every type, so it does not tell player from enemy.
                // proven: enemy-flags-do-not-identify-hostiles
                // (docs/proven-requirements.json)
                var friendly = new List<string>();
                var hostile = new List<string>();
                foreach (var kv in consts)
                {
                    bool e;
                    try { e = kv.Value.ENEMY; } catch { continue; }
                    (e ? hostile : friendly).Add(kv.Key);
                }
                friendly.Sort(); hostile.Sort();
                _log.LogWarning($"DEVTOOLS ENEMY=false ({friendly.Count}): {string.Join(",", friendly)}");
                _log.LogWarning($"DEVTOOLS ENEMY=true ({hostile.Count}): {string.Join(",", hostile)}");
            }
            else _log.LogWarning("DEVTOOLS: unitConstants unavailable");
        }
        catch (Exception e) { _log.LogWarning($"DEVTOOLS: name dump failed: {e.Message}"); }

        // CMOD registry: GUID -> menu names. playerMenuUnitName being non-empty is
        // what marks a custom unit as the PLAYER's (airship/bertha/sweeper), which
        // is how IsPlayerUnit classifies them - they have no usable data name.
        try
        {
            var cmods = gs.cmods;
            if (cmods != null)
            {
                var mine = new List<string>();
                var others = 0;
                foreach (var kv in cmods)
                {
                    string pm = "", em = "";
                    try { pm = kv.Value?.playerMenuUnitName ?? ""; em = kv.Value?.editMenuUnitName ?? ""; }
                    catch { }
                    if (!string.IsNullOrEmpty(pm)) mine.Add($"{pm}[{kv.Key.Substring(0, 8)}]");
                    else others++;
                }
                mine.Sort();
                _log.LogWarning($"DEVTOOLS cmods: {mine.Count} player-buildable: {string.Join(" ", mine)}");
                _log.LogWarning($"DEVTOOLS cmods: {others} with no player menu name (map/editor only)");
            }
        }
        catch (Exception e) { _log.LogWarning($"DEVTOOLS: cmod dump failed: {e.Message}"); }

        // Every build button owns a UnitBuildGhost. The ghost NAMES are registry
        // names and worth logging; the prefab carries no UnitManager, so it gives
        // no data name (docs/research-findings.md "Two oracles that do NOT work",
        // under "Unit naming"). unitConstants lists 88 names, none of them pylon,
        // miner or porter.
        try
        {
            var pairs = new List<string>();
            foreach (var g in Resources.FindObjectsOfTypeAll<UnitBuildGhost>())
            {
                if (g == null) continue;
                string ghost = "?", data = "?";
                try { ghost = g.gameObject.name; } catch { }
                try
                {
                    var pf = g.prefab;
                    var um = pf?.GetComponent<UnitManager>();
                    data = um == null ? "(no UnitManager)" : (um.GetDataName() ?? "(null)");
                }
                catch (Exception e) { data = $"(err {e.Message})"; }
                pairs.Add($"{ghost}->{data}");
            }
            pairs.Sort();
            _log.LogWarning($"DEVTOOLS build ghosts ({pairs.Count}): {string.Join("  ", pairs)}");
        }
        catch (Exception e) { _log.LogWarning($"DEVTOOLS: ghost dump failed: {e.Message}"); }

        try
        {
            var seen = new Dictionary<string, int>();
            foreach (var u in gs.units)
            {
                if (u == null) continue;
                string line;
                try
                {
                    line = $"{u.GetIl2CppType().Name}/{u.GetDataName()}" +
                           $"{(IsPlayerUnit(u) ? "=MINE" : "=other")}" +
                           $"{(u.isBuilding ? ",building" : "")}" +
                           $"{(u.impervious ? ",impervious" : "")}";
                }
                catch { continue; }
                seen[line] = seen.TryGetValue(line, out var c) ? c + 1 : 1;
            }
            var parts = new List<string>();
            foreach (var kv in seen) parts.Add($"{kv.Key}x{kv.Value}");
            _log.LogWarning($"DEVTOOLS units on map: {string.Join(" ", parts)}");

            // DEVSTATE: every cheat's observable effect in one line; grepped by
            // tools/devtools-test.sh and tools/span-survey.sh.
            int mine = 0, building = 0, withAmmo = 0, withWares = 0, fullHealth = 0;
            // Reported separately from fullHealth because they are different
            // protections: the clamp only covers damage, impervious covers the
            // destroy paths that never touch health. A platform can sit at
            // impervious=false with fullHealth counted and still be destroyed.
            int impervious = 0, uneven = 0;
            float ammoTotal = 0f, wareTotal = 0f;
            foreach (var u in AllUnits(gs))
            {
                if (u == null || !IsPlayerUnit(u)) continue;
                mine++;
                try { if (u.isBuilding) building++; } catch { }
                try { if (u.ammo > 0f) { withAmmo++; ammoTotal += u.ammo; } } catch { }
                try { if (u.MAX_HEALTH > 0f && u.health >= u.MAX_HEALTH) fullHealth++; } catch { }
                try { if (u.impervious) impervious++; } catch { }
                try { if (u.DESTROY_ON_UNEVEN_TERRAIN) uneven++; } catch { }
                for (int w = 0; w < WareSlots; w++)
                {
                    try { var h = u.GetWareHeld(w); if (h > 0f) { withWares++; wareTotal += h; } }
                    catch { }
                }
            }
            _log.LogWarning(
                $"DEVSTATE mine={mine} building={building} withAmmo={withAmmo} ammoTotal={ammoTotal:0} " +
                $"withWares={withWares} wareTotal={wareTotal:0} fullHealth={fullHealth} " +
                $"impervious={impervious} uneven={uneven} " +
                $"energyStore={gs.energyStore:0} energyProduction={gs.energyProduction:0} " +
                $"cmodsPlayer={CountPlayerCmods(gs)}");
        }
        catch (Exception e) { _log.LogWarning($"DEVTOOLS: unit dump failed: {e.Message}"); }
    }

    /// <summary>True on key-down while DevConfig.HotkeyModifier is held (see
    /// its description for why a modifier is needed).</summary>
    private static bool Pressed(KeyCode key)
    {
        if (key == KeyCode.None) return false;
        try
        {
            var mod = DevConfig.HotkeyModifier.Value;
            if (mod != KeyCode.None && !Input.GetKey(mod)) return false;
            return Input.GetKeyDown(key);
        }
        catch { return false; }
    }

    private static void Toggle(KeyCode key, BepInEx.Configuration.ConfigEntry<bool> entry, string name)
    {
        if (!Pressed(key)) return;
        entry.Value = !entry.Value;
        _log.LogWarning($"DEVTOOLS: {name} {(entry.Value ? "ON" : "OFF")}");
    }
}
