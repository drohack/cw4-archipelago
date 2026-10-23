using System;
using UnityEngine;

namespace CW4Archipelago.Appliers;

/// <summary>
/// Stopwatches that run INSIDE the game loop, where they can look every tick
/// and the interval is exact. The harness only starts a measurement and reads
/// one result line. Timing from outside through the file channel measures the
/// harness's own round trip (proven: outside-poll-timing-measures-harness
/// (docs/proven-requirements.json)).
/// </summary>
public static class MeasureProbe
{
    // --- build timing ----------------------------------------------------

    private static UnitManager? _watch;
    private static int _buildStart = -1;
    private static bool _sawBuilding;
    private static string _buildLabel = "";
    private static int _buildSeq;
    private static UnitManager? _lastBuilt;

    /// <summary>Spawn a unit and time it from placement to finished.</summary>
    public static void TimeBuild(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) { ModCore.Log.LogWarning("MEASURE build: need a unit key"); return; }
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("MEASURE build: no GameSpace"); return; }

        CommandBase? cb = null;
        try { cb = gs.commandBase; } catch { }
        if (cb == null || !GameUtil.IsAlive(cb)) { ModCore.Log.LogWarning("MEASURE build: no command base"); return; }

        // ONE known-good cell, cleared before reuse: indestructible keeps every
        // earlier unit standing, so the cell would otherwise be occupied, and
        // stepping to a fresh cell each time walks off the buildable area so
        // later spawns return null. Destroying the previous one keeps the cell
        // both free and known-good.
        if (_lastBuilt != null)
        {
            try { if (GameUtil.IsAlive(_lastBuilt)) _lastBuilt.DestroyUnit(false, false, false); }
            catch { }
            _lastBuilt = null;
        }

        _buildSeq++;
        var flat = cb.transform.position + new Vector3(6f, 0f, -10f);
        float ground = flat.y;
        try { ground = UnitManager.GetMinHeight(new Vector3(flat.x, 0f, flat.z), 0f, 0, false, false, false); }
        catch { }

        UnitManager? made = null;
        try { made = UnitManager.CreateUnitAtPosition(key.ToLowerInvariant(), new Vector3(flat.x, ground, flat.z)); }
        catch (Exception e) { ModCore.Log.LogWarning($"MEASURE build: spawn '{key}' threw {e.Message}"); return; }

        // Worded with "result=" so the harness greps ONE pattern for every
        // outcome, a refused placement included.
        if (made == null)
        {
            ModCore.Log.LogWarning($"MEASURE build: result=noplace '{key}' could not be placed");
            return;
        }
        _lastBuilt = made;

        _watch = made;
        _buildLabel = key;
        _sawBuilding = false;
        try { _buildStart = gs.tickCount; } catch { _buildStart = -1; }
        ModCore.Log.LogInfo(
            $"MEASURE build: watching '{key}' from tick {_buildStart} "
            + $"at ({flat.x:0.#},{flat.z:0.#})");
    }

    // --- move timing -----------------------------------------------------

    private static UnitManager? _mover;
    private static int _moveStart = -1;
    private static Vector3 _moveFrom;
    private static bool _sawMoving;

    /// <summary>Order a cannon (CAN_MOVE is true on one) to relocate and time
    /// the trip. Timed rather than read: unlike Fire Rate, which rewrites
    /// COOL_DOWN in place (proven: fire-rate-writes-cool-down), the Move Speed
    /// multiplier is never stored where a dump can see it (proven:
    /// move-speed-not-in-move-speed-field (docs/proven-requirements.json)).
    /// Results: docs/ern-upgrade-measurements.md.</summary>
    public static void TimeMove(float dist)
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("MEASURE move: no GameSpace"); return; }
        if (dist <= 0f) dist = 10f;

        UnitManager? pick = null;
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try
            {
                if (!GameUtil.IsPlayerUnit(u)) continue;
                if (!u.CAN_MOVE) continue;
                if (u.isBuilding) continue;
                var nm = u.GetDataName() ?? "";
                if (!string.Equals(nm, "cannon", StringComparison.OrdinalIgnoreCase)) continue;
                if (u.moveState != UnitManager.MOVE_STATE.LANDED) continue;
                pick = u;
                break;
            }
            catch { }
        }
        if (pick == null) { ModCore.Log.LogWarning("MEASURE move: result=nounit no landed movable cannon"); return; }

        // STEP-LABELLED, so a failure names the call that threw - the
        // exception message alone carries no stack.
        string step = "start";
        try
        {
            step = "position";
            var pos = pick.transform.position;
            // Cell coordinates, which is what the MoveTarget ctor takes.
            int cx = (int)pos.x, cy = (int)pos.z;
            int tx = cx + (int)dist;

            step = "clear";
            // Clear any stale targets BEFORE constructing anything. This does
            // not allocate a null moveTargets list - see the "list" step.
            try { pick.ClearMoveTargets(); } catch (Exception ce) { ModCore.Log.LogWarning($"MEASURE move: clear threw {ce.Message}"); }

            // The five-argument ctor MoveTarget(um, cellX, cellY, waypoint,
            // temp) throws on a debug-spawned cannon (proven:
            // movetarget-five-arg-ctor-throws (docs/proven-requirements.json)).
            // The one-argument ctor plus an explicit Init works.
            step = "ctor";
            var mt = new MoveTarget(pick);
            step = "init";
            mt.Init(pick, tx, cy, false, false, false);

            step = "islegal";
            bool legal;
            try { legal = mt.IsLegal(); }
            catch (Exception le)
            {
                // Treat an unanswerable legality check as "try it anyway"
                // rather than aborting: the move either starts or it does not,
                // and the tick watcher reports nomove if it does not.
                ModCore.Log.LogWarning($"MEASURE move: IsLegal threw {le.Message}, proceeding");
                legal = true;
            }

            if (!legal)
            {
                step = "ctor2";
                tx = cx - (int)dist;
                try { mt.DestroyMoveTarget(); } catch { }
                mt = new MoveTarget(pick);
                mt.Init(pick, tx, cy, false, false, false);
                step = "islegal2";
                bool legal2;
                try { legal2 = mt.IsLegal(); } catch { legal2 = true; }
                if (!legal2)
                {
                    ModCore.Log.LogWarning("MEASURE move: result=illegal no legal target either side");
                    return;
                }
            }

            step = "list";
            // moveTargets is genuinely null on a unit that has never been given
            // a move order - ClearMoveTargets() does not allocate it. The
            // property has a setter, so supply the list rather than giving up.
            var list = pick.moveTargets;
            if (list == null)
            {
                list = new Il2CppSystem.Collections.Generic.List<MoveTarget>();
                pick.moveTargets = list;
            }
            list.Add(mt);

            step = "setstate";
            pick.SetMoveState(UnitManager.MOVE_STATE.TAKINGOFF);

            _mover = pick;
            _moveFrom = pos;
            _sawMoving = false;
            _moveStart = gs.tickCount;
            ModCore.Log.LogInfo(
                $"MEASURE move: ordered cannon ({cx},{cy}) -> ({tx},{cy}) at tick {_moveStart}");
        }
        catch (Exception e)
        {
            ModCore.Log.LogWarning($"MEASURE move: result=threw at step '{step}': {e.Message}");
        }
    }

    // --- ware (mining) rate ----------------------------------------------

    private static int _wareUntil = -1;
    private static int _wareStart = -1;
    private static float _wareFrom;

    /// <summary>The ware types a resource node can yield, read from WaresManager
    /// rather than hard-coded (proven: ware-ids-same-across-missions
    /// (docs/proven-requirements.json)).</summary>
    private static int[] WareIds()
    {
        var ids = new System.Collections.Generic.List<int>();
        try { ids.Add(WaresManager.WARE_BLUITE); } catch { }
        try { ids.Add(WaresManager.WARE_REDON); } catch { }
        try { ids.Add(WaresManager.WARE_GREENAR); } catch { }
        return ids.ToArray();
    }

    /// <summary>Total ware held (GetWareHeld, bluite/redon/greenar) across
    /// every player unit. NOT a Mine Production observable: GetWareHeld reads a
    /// factory's input slots, not its mined output, and a total saturates. See
    /// docs/ern-upgrade-measurements.md "Mine Production: measured, and the
    /// three observables it took".</summary>
    private static float TotalWares(GameSpace gs)
    {
        float total = 0f;
        var ids = WareIds();
        try
        {
            foreach (var u in gs.units)
            {
                if (u == null) continue;
                try
                {
                    if (!GameUtil.IsPlayerUnit(u)) continue;
                    foreach (var w in ids)
                    {
                        try { total += u.GetWareHeld(w); } catch { }
                    }
                }
                catch { }
            }
        }
        catch { }
        return total;
    }

    public static void TimeWares(int ticks)
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("MEASURE ware: no GameSpace"); return; }
        if (ticks <= 0) ticks = 1800;
        try
        {
            _wareStart = gs.tickCount;
            _wareUntil = _wareStart + ticks;
            _wareFrom = TotalWares(gs);
            ModCore.Log.LogInfo(
                $"MEASURE ware: start tick={_wareStart} held={_wareFrom:0.###}, " +
                $"reporting at tick {_wareUntil}");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"MEASURE ware failed: {e.Message}"); }
    }

    // --- energy rate -----------------------------------------------------

    private static int _energyUntil = -1;
    private static int _energyStart = -1;
    private static float _storeStart;

    /// <summary>Measure energy accrual over an exact number of sim ticks.</summary>
    public static void TimeEnergy(int ticks)
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("MEASURE energy: no GameSpace"); return; }
        if (ticks <= 0) ticks = 900;
        try
        {
            _energyStart = gs.tickCount;
            _energyUntil = _energyStart + ticks;
            _storeStart = gs.energyStore;
            ModCore.Log.LogInfo(
                $"MEASURE energy: start tick={_energyStart} store={_storeStart:0.##}, " +
                $"reporting at tick {_energyUntil}");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"MEASURE energy failed: {e.Message}"); }
    }

    /// <summary>Called every frame from DebugTick.SafeTick (Plugin.cs).</summary>
    public static void Tick()
    {
        var gs = GameSpace.instance;
        if (gs == null) return;

        int tick;
        try { tick = gs.tickCount; } catch { return; }

        if (_watch != null)
        {
            bool alive = false, building = false;
            try { alive = GameUtil.IsAlive(_watch); } catch { }
            try { building = _watch.isBuilding; } catch { }

            if (!alive)
            {
                ModCore.Log.LogWarning($"MEASURE build: result=died '{_buildLabel}' died before finishing");
                _watch = null;
            }
            else if (building)
            {
                _sawBuilding = true;
            }
            else if (_sawBuilding)
            {
                // Only a build seen in progress is reported; one never seen
                // building finished instantly (instantbuild left on) and is
                // handled below, not reported as a fast result.
                ModCore.Log.LogInfo(
                    $"MEASURE build: result=ok '{_buildLabel}' took {tick - _buildStart} ticks " +
                    $"(start={_buildStart} end={tick})");
                _watch = null;
            }
            else if (tick - _buildStart > 20)
            {
                ModCore.Log.LogWarning(
                    $"MEASURE build: result=instant '{_buildLabel}' never showed isBuilding - " +
                    "instantbuild is probably still on, so there was nothing to time");
                _watch = null;
            }
        }

        if (_mover != null)
        {
            var st = UnitManager.MOVE_STATE.LANDED;
            bool alive = false;
            try { alive = GameUtil.IsAlive(_mover); } catch { }
            try { st = _mover.moveState; } catch { }

            if (!alive)
            {
                ModCore.Log.LogWarning("MEASURE move: result=died the mover died");
                _mover = null;
            }
            else if (st != UnitManager.MOVE_STATE.LANDED)
            {
                _sawMoving = true;
            }
            else if (_sawMoving)
            {
                var now = _mover.transform.position;
                float travelled = Vector3.Distance(
                    new Vector3(_moveFrom.x, 0f, _moveFrom.z), new Vector3(now.x, 0f, now.z));
                int span = tick - _moveStart;
                // Distance AND time, because a move that was refused partway
                // would otherwise look like a very fast trip.
                ModCore.Log.LogInfo(
                    $"MEASURE move: result=ok travelled {travelled:0.##} cells in {span} ticks " +
                    $"= {(span > 0 ? travelled / span : 0f):0.#####} cells/tick");
                _mover = null;
            }
            else if (tick - _moveStart > 200)
            {
                ModCore.Log.LogWarning("MEASURE move: result=nomove never left LANDED");
                _mover = null;
            }
        }

        if (_wareUntil > 0 && tick >= _wareUntil)
        {
            float held = TotalWares(gs);
            int span = tick - _wareStart;
            float delta = held - _wareFrom;
            // Zero is a REAL possible answer here, so it is reported plainly
            // rather than suppressed.
            ModCore.Log.LogInfo(
                $"MEASURE ware: {delta:0.###} ware over {span} ticks " +
                $"= {(span > 0 ? delta / span : 0f):0.#####}/tick " +
                $"(held {_wareFrom:0.###} -> {held:0.###})");
            _wareUntil = -1;
        }

        if (_energyUntil > 0 && tick >= _energyUntil)
        {
            float store = 0f, use = 0f;
            try { store = gs.energyStore; } catch { }
            try { use = gs.energyUse; } catch { }
            int span = tick - _energyStart;
            float delta = store - _storeStart;

            // CONSUMPTION IS REPORTED: the store delta is production MINUS
            // use, so leftover consumers confound the rate (proven:
            // energy-rate-confounded-by-consumers (docs/proven-requirements.json)).
            ModCore.Log.LogInfo(
                $"MEASURE energy: {delta:0.###} energy over {span} ticks " +
                $"= {(span > 0 ? delta / span : 0f):0.#####}/tick " +
                $"(store {_storeStart:0.##} -> {store:0.##}, useAtEnd={use:0.###}, " +
                $"consumers={CountConsumers(gs)})");
            _energyUntil = -1;
        }
    }

    /// <summary>Anything that could be drawing energy while a rate is measured:
    /// a unit still building, or one that wants ammo. Reported beside every
    /// energy figure so a confounded reading is visible in the result itself
    /// rather than inferred a run later.</summary>
    private static int CountConsumers(GameSpace gs)
    {
        int n = 0;
        try
        {
            foreach (var u in gs.units)
            {
                if (u == null) continue;
                try
                {
                    if (!GameUtil.IsPlayerUnit(u)) continue;
                    if (u.isBuilding) { n++; continue; }
                    if (u.MAX_AMMO > 0f && u.ammo < u.MAX_AMMO) n++;
                }
                catch { }
            }
        }
        catch { }
        return n;
    }

    /// <summary>Drop every running measurement. Meant for mission teardown, but
    /// nothing calls it at present.</summary>
    public static void Reset()
    {
        _watch = null;
        _energyUntil = -1;
        _mover = null;
        _wareUntil = -1;
    }
}
