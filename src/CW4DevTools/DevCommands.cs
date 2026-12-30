using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace CW4DevTools;

/// <summary>
/// File-command channel so the dev tools can be driven without a keyboard:
/// write lines to &lt;game&gt;/BepInEx/cw4dev-commands.txt and they run at the
/// next poll (about twice a second).
///
/// Drives and diagnoses the dev tools only, so a cheat can be tested without
/// the Archipelago layer. Deliberately no Archipelago commands (no connect,
/// items or checks); those belong to CW4Archipelago.Debug.
/// </summary>
public sealed class DevCommands
{
    private static string FilePath => System.IO.Path.Combine(Paths.GameRootPath, "BepInEx", "cw4dev-commands.txt");

    private readonly ManualLogSource _log;
    private DateTime _lastWrite = DateTime.MinValue;
    private int _pollCountdown;

    public DevCommands(ManualLogSource log) => _log = log;

    public void Tick()
    {
        CapacityProbeTick();
        NullifyWatchTick();
        WatchTick();   // every frame: a readback must not wait on the poll
        MapShotTick();

        if (--_pollCountdown > 0) return;
        _pollCountdown = 30;   // ~twice a second; this is a test hook, not a hot path

        var path = FilePath;
        if (!File.Exists(path)) return;
        DateTime stamp;
        try { stamp = File.GetLastWriteTimeUtc(path); } catch { return; }
        if (stamp == _lastWrite) return;
        _lastWrite = stamp;

        string[] lines;
        try { lines = File.ReadAllLines(path); } catch { return; }
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            try { Handle(line); }
            catch (Exception e) { _log.LogWarning($"DEVCMD '{line}' failed: {e.Message}"); }
        }
    }

    private void Handle(string line)
    {
        var lower = line.ToLowerInvariant();

        if (lower.StartsWith("boot:")) { Boot(line.Substring(5).Trim()); return; }
        if (lower == "ada:close") { CloseAda(); return; }
        if (lower.StartsWith("sim:")) { Sim(line.Substring(4).Trim()); return; }
        if (lower.StartsWith("spawn:")) { Spawn(line.Substring(6).Trim()); return; }
        if (lower.StartsWith("build:")) { Build(line.Substring(6).Trim()); return; }
        if (lower.StartsWith("shot:")) { Shot(line.Substring(5).Trim()); return; }
        if (lower == "dump") { DevTools.DumpUnitsNow(); return; }
        if (lower == "story:open") { StoryOpen(); return; }
        if (lower == "planets:dump") { PlanetsDump(); return; }
        if (lower == "obj:dump") { ObjectiveDump(); return; }
        if (lower == "buildings:dump") { DevTools.DumpAvailability(); return; }
        if (lower.StartsWith("map:dump")) { MapDump(line.Substring(8).Trim()); return; }
        if (lower.StartsWith("map:shot")) { MapShot(line.Substring(8).Trim()); return; }
        if (lower == "totems:dump") { TotemWares(); return; }
        if (lower == "totems:state") { TotemState(); return; }
        if (lower == "creep:clear") { CreepClear(); return; }
        if (lower == "wares:names") { WareNames(); return; }
        if (lower.StartsWith("null:")) { Nullify(line.Substring(5).Trim()); return; }
        if (lower.StartsWith("energy:")) { Energy(line.Substring(7).Trim()); return; }
        if (lower == "span:open") { SpanOpen(); return; }
        if (lower == "span:list") { SpanList(); return; }
        if (lower.StartsWith("span:swap")) { SpanSwap(line.Substring(9).Trim()); return; }
        if (lower.StartsWith("span:icons")) { SpanIcons(line.Substring(10).Trim()); return; }
        if (lower.StartsWith("span:play")) { SpanPlay(line.Substring(9).Trim()); return; }
        if (lower == "save:auto") { SaveAuto(); return; }
        if (lower.StartsWith("span:boot")) { SpanBoot(line.Substring(9).Trim()); return; }
        if (lower.StartsWith("span:goto")) { SpanGoto(line.Substring(9).Trim()); return; }
        if (lower.StartsWith("set:")) { Set(line.Substring(4).Trim()); return; }
        if (lower == "overlay:dump") { OverlayDump(); return; }

        _log.LogWarning($"DEVCMD unknown: {line} " +
                        "(boot:storyN | ada:close | sim:run [speed] | sim:pause | " +
                        "spawn:<UnitName> [n] | build:[unit] <x> <y> | build:scan <unit> [x y] | build:chain [x y [hop]] | " +
                        "shot:<path> | dump | story:open | " +
                        "planets:dump | obj:dump | buildings:dump | map:dump <path> | map:shot <path.png> | " +
                        "totems:dump | totems:state | creep:clear | wares:names | save:auto | " +
                        "overlay:dump | " +
                        "null:* | energy:* | " +
                        "span:open | span:list | span:boot <guid> | " +
                        "span:swap <planet> <spanguid> [mask] | span:icons <planet> <slots> | " +
                        "span:play <planet> | span:goto <planet> | " +
                        "set:<cheat>=on|off)");
    }

    /// <summary>Places a unit the way a PLAYER does, at cell x,y: the held
    /// UnitBuildGhost's <c>SetPosition</c> then <c>Build()</c>, the same calls a
    /// mouse click makes, so the sim adopts the unit. <c>spawn:</c>
    /// (<c>CreateUnitAtPosition</c>) makes units the sim never adopts
    /// (docs/research-findings.md "The game's own build path, and a real cache
    /// pickup"). proven: spawned-units-not-adopted (docs/proven-requirements.json)
    ///
    /// <para><c>build:&lt;unit&gt; &lt;x&gt; &lt;y&gt;</c> first fills the hand
    /// through the pane's own handler (FillHand; <c>riftlab</c> presses the
    /// landing button). <c>build:&lt;x&gt; &lt;y&gt;</c> places whatever is
    /// already held.</para>
    ///
    /// <para>Logs what it achieved (legal, built, commandBase), every outcome on
    /// a line starting DEVCMD build.</para>
    /// </summary>
    private void Build(string arg)
    {
        var tok = arg.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length >= 1 && tok[0].Equals("chain", StringComparison.OrdinalIgnoreCase))
        {
            int cx2 = -1, cy2 = -1, hop = 0;
            if (tok.Length >= 3) { int.TryParse(tok[1], out cx2); int.TryParse(tok[2], out cy2); }
            if (tok.Length >= 4) int.TryParse(tok[3], out hop);
            Chain(cx2, cy2, hop);
            return;
        }
        if (tok.Length >= 2 && tok[0].Equals("scan", StringComparison.OrdinalIgnoreCase))
        {
            int tx = -1, ty = -1;
            if (tok.Length >= 4) { int.TryParse(tok[2], out tx); int.TryParse(tok[3], out ty); }
            Scan(tok[1], tx, ty);
            return;
        }

        string? unit = null;
        int x, y;
        if (tok.Length >= 3) { unit = tok[0]; }
        else if (tok.Length != 2) { _log.LogWarning("DEVCMD build: need <x> <y> or <unit> <x> <y>"); return; }
        if (!int.TryParse(tok[tok.Length - 2], out x) || !int.TryParse(tok[tok.Length - 1], out y))
        { _log.LogWarning("DEVCMD build: x and y must be whole cells"); return; }

        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVCMD build: no GameSpace"); return; }

        InputManager? im = null;
        try { im = gs.inputManager; } catch { }
        if (im == null) { _log.LogWarning("DEVCMD build: no InputManager"); return; }

        if (unit != null && !FillHand(unit)) return;

        UnitBuildGhost? ubg = null;
        try { ubg = im.unitToBuild; } catch { }
        if (ubg == null)
        {
            _log.LogWarning(unit == null
                ? "DEVCMD build: nothing in hand - name the unit (build:<unit> <x> <y>); " +
                  "at a landing prompt use build:riftlab <x> <y>, which presses the rift lab button"
                : $"DEVCMD build {unit}: the left pane handler ran but put nothing in hand");
            return;
        }

        bool legal = false;
        try { legal = ubg.IsLegal(x, y); } catch (Exception e) { _log.LogWarning($"DEVCMD build: IsLegal threw: {e.Message}"); }

        bool built = false;
        try
        {
            ubg.SetPosition(x, y, true);
            built = ubg.Build();
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD build: {e.Message}"); return; }

        bool haveLab = false;
        try { haveLab = gs.commandBase != null; } catch { }

        _log.LogInfo($"DEVCMD build {unit ?? "inhand"} at ({x},{y}): legal={legal} built={built} commandBase={(haveLab ? 1 : 0)}");

        // An illegal cell is the common failure and the least self-explanatory:
        // the ghost knows why, and says nothing. A footprint needs room and flat
        // ground, so the cell you picked off a terrain dump is often a cell or
        // two from one that works. Reporting the nearest legal cell turns a dead
        // end into the next command to send, and costs one scan only when the
        // build has already failed.
        if (!built && !legal) ReportNearestLegal(ubg, x, y);
    }

    /// <summary>Lands the rift lab (unless one is down) and walks a tower line to
    /// a target cell, by default the first outstanding info cache, so a harness
    /// needs no per-map coordinates.
    ///
    /// <para>Hops default to 6 and halve when a hop gets no closer; tower range
    /// counts height. proven: tower-range-is-3d (docs/proven-requirements.json)</para>
    ///
    /// <para>The lab goes on the legal cell nearest the target, because a lab
    /// needs a footprint. proven: home-riftlab-nearest-legal-cell
    /// (docs/proven-requirements.json)</para>
    ///
    /// <para>Towers are left UNBUILT: the caller chooses instant build, or lets
    /// the lab build them as proof they are connected.</para>
    /// </summary>
    private void Chain(int tx, int ty, int hop)
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVCMD build chain: no GameSpace"); return; }

        if (tx < 0 || ty < 0)
        {
            try
            {
                foreach (var u in gs.mustCollect)
                {
                    if (u == null) continue;
                    tx = u.cellX; ty = u.cellY; break;
                }
            }
            catch { }
            if (tx < 0 || ty < 0) { _log.LogWarning("DEVCMD build chain: nothing left to collect, and no target given"); return; }
            _log.LogInfo($"DEVCMD build chain: aiming at the outstanding cache ({tx},{ty})");
        }

        InputManager? im = null;
        try { im = gs.inputManager; } catch { }
        if (im == null) { _log.LogWarning("DEVCMD build chain: no InputManager"); return; }

        // LAND AT MOST ONE LAB. The rift lab button builds a lab every time it is
        // pressed, so a chain run on a mission that already has one - a second
        // call, or a mission that starts with one placed - quietly produces two.
        int lx, ly;
        bool already = false;
        try { already = gs.commandBase != null; } catch { }
        if (already)
        {
            lx = -1; ly = -1;
            try { lx = gs.commandBase.cellX; ly = gs.commandBase.cellY; } catch { }
            _log.LogInfo($"DEVCMD build chain: a lab is already down at ({lx},{ly}), not landing another");
        }
        else
        {
            if (!FillHand("riftlab")) return;
            UnitBuildGhost? lab = null;
            try { lab = im.unitToBuild; } catch { }
            if (lab == null) { _log.LogWarning("DEVCMD build chain: no lab ghost in hand"); return; }

            if (!NearestLegal(lab, tx, ty, out lx, out ly))
            { _log.LogWarning("DEVCMD build chain: the map has no legal cell for a rift lab"); return; }
            bool labBuilt = false;
            try { lab.SetPosition(lx, ly, true); labBuilt = lab.Build(); } catch (Exception e) { _log.LogWarning($"DEVCMD build chain: lab: {e.Message}"); return; }
            if (!labBuilt) { _log.LogWarning($"DEVCMD build chain: the lab refused ({lx},{ly})"); return; }
        }

        if (!FillHand("Tower")) return;
        UnitBuildGhost? tw = null;
        try { tw = im.unitToBuild; } catch { }
        if (tw == null) { _log.LogWarning("DEVCMD build chain: no tower ghost in hand"); return; }

        // Default hop 6: inside tower range (11 horizontal, 3D) over a terrain
        // step, and half the towers of a 3-cell hop, which matters when the lab
        // has to pay to build each one. The final placement below, not this
        // loop, sets the last tower's distance to the target.
        int HOP = hop > 0 ? hop : 6;
        int cx = lx, cy = ly, towers = 0;
        for (int guard = 0; guard < 200; guard++)
        {
            int dx = tx - cx, dy = ty - cy;
            int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
            // Stop within one hop: inside that, waypoints round onto refused
            // ground and the loop stops closing the gap. The final placement
            // below covers the rest.
            if (dist <= HOP) break;
            int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
            int wx = cx + (int)Math.Round((double)dx * HOP / steps);
            int wy = cy + (int)Math.Round((double)dy * HOP / steps);
            if (wx == cx && wy == cy) break;
            if (!NearestLegal(tw, wx, wy, out int px, out int py)) break;
            bool ok = false;
            try { tw.SetPosition(px, py, true); ok = tw.Build(); } catch { }
            if (!ok) break;
            towers++;
            int moved = Math.Max(Math.Abs(tx - px), Math.Abs(ty - py));
            cx = px; cy = py;

            // A hop that gets no closer was too long: once a lab is down a cell
            // must be network-reachable, so the nearest legal cell can lie
            // behind the waypoint. Halve the hop and retry; only a stall at
            // hop 1 is blocked.
            if (moved >= dist)
            {
                if (HOP > 1) { HOP = HOP > 2 ? HOP / 2 : 1; continue; }
                _log.LogWarning($"DEVCMD build chain: blocked at ({px},{py}), {moved} from target");
                break;
            }
            // The hand empties on a single-build ghost, so refill before the
            // next hop. Without this the chain silently stops after one tower.
            try { if (im.unitToBuild == null) { FillHand("Tower"); tw = im.unitToBuild; } } catch { }
            if (tw == null) break;
        }

        // FINISH ON THE TARGET: the loop stops within one hop (up to HOP cells
        // short), and the nearest legal cell to the last waypoint can drift
        // further. So place one more tower at the legal cell nearest the
        // target itself, within a hop of the last tower.
        if (tw != null && NearestLegal(tw, tx, ty, out int ex, out int ey)
            && (ex != cx || ey != cy))
        {
            bool okEnd = false;
            try { tw.SetPosition(ex, ey, true); okEnd = tw.Build(); } catch { }
            if (okEnd) { towers++; cx = ex; cy = ey; }
        }

        // Leave the hand EMPTY: a held ghost renders like a placed unit in
        // screenshots.
        try
        {
            var pane = UnityEngine.Object.FindObjectOfType<LeftPane>();
            if (pane != null) pane.ClearSelected();
            im.unitToBuild = null;
        }
        catch { }

        int left = Math.Max(Math.Abs(tx - cx), Math.Abs(ty - cy));
        _log.LogInfo($"DEVCMD build chain: lab ({lx},{ly}), {towers} towers, ends ({cx},{cy}), {left} from ({tx},{ty})");
    }

    /// <summary>First cell the ghost accepts, in square rings outward from x,y,
    /// radius 0 to 40. Used by Chain.</summary>
    private bool NearestLegal(UnitBuildGhost ubg, int x, int y, out int fx, out int fy)
    {
        fx = fy = -1;
        for (int r = 0; r <= 40; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (r > 0 && Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    bool ok = false;
                    try { ok = ubg.IsLegal(x + dx, y + dy); } catch { }
                    if (!ok) continue;
                    fx = x + dx; fy = y + dy;
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Rings outward from a refused cell and logs the first legal one,
    /// or "none within 12", which means the area is the problem, not the
    /// cell.</summary>
    private void ReportNearestLegal(UnitBuildGhost ubg, int x, int y)
    {
        for (int r = 1; r <= 12; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    bool ok = false;
                    try { ok = ubg.IsLegal(x + dx, y + dy); } catch { }
                    if (!ok) continue;
                    _log.LogInfo($"DEVCMD build nearest legal cell: ({x + dx},{y + dy}), {r} from ({x},{y})");
                    return;
                }
            }
        }
        _log.LogInfo($"DEVCMD build nearest legal cell: none within 12 of ({x},{y})");
    }

    /// <summary>Counts every map cell the ghost accepts, with the bounding box
    /// and (given x y) the nearest legal cell. Separates a bad neighbourhood from
    /// a ghost that refuses everywhere. One IsLegal call per cell, only when
    /// asked.</summary>
    private void Scan(string unit, int tx, int ty)
    {
        var gs = GameSpace.instance;
        InputManager? im = null;
        try { im = gs?.inputManager; } catch { }
        if (im == null) { _log.LogWarning("DEVCMD build scan: no InputManager"); return; }
        if (!FillHand(unit)) return;

        UnitBuildGhost? ubg = null;
        try { ubg = im.unitToBuild; } catch { }
        if (ubg == null) { _log.LogWarning($"DEVCMD build scan {unit}: nothing in hand"); return; }

        int w = World.WORLD_CELL_WIDTH, h = World.WORLD_CELL_HEIGHT;
        int n = 0, minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        int bestX = -1, bestY = -1, bestD = int.MaxValue;
        var first = "";
        for (int cx = 0; cx < w; cx++)
        {
            for (int cy = 0; cy < h; cy++)
            {
                bool ok = false;
                try { ok = ubg.IsLegal(cx, cy); } catch { }
                if (!ok) continue;
                n++;
                if (n <= 5) first += $" ({cx},{cy})";
                if (tx >= 0)
                {
                    // Chebyshev distance (square rings), as Chain uses.
                    // tools/reachability.py models tower reach as Euclidean;
                    // the true metric is not settled here.
                    int d = Math.Max(Math.Abs(cx - tx), Math.Abs(cy - ty));
                    if (d < bestD) { bestD = d; bestX = cx; bestY = cy; }
                }
                if (cx < minX) minX = cx;
                if (cy < minY) minY = cy;
                if (cx > maxX) maxX = cx;
                if (cy > maxY) maxY = cy;
            }
        }
        _log.LogInfo(n == 0
            ? $"DEVCMD build scan {unit}: 0 legal cells on the whole {w}x{h} map"
            : $"DEVCMD build scan {unit}: {n} legal cells, box ({minX},{minY})-({maxX},{maxY}), first{first}");
        if (tx >= 0 && bestX >= 0)
            _log.LogInfo($"DEVCMD build scan {unit}: nearest legal to ({tx},{ty}) is ({bestX},{bestY}), {bestD} away");
    }

    /// <summary>Puts <paramref name="unit"/> in the player's hand by invoking the
    /// left pane's own click handler, the <c>story:open</c> trick rather than a
    /// faked mouse event.
    ///
    /// <para>The handlers are named <c>BuildUnit&lt;Thing&gt;</c>, one per unit,
    /// so this resolves by name rather than a switch that would rot when a unit
    /// is added. The name wanted is
    /// the CAMEL one from the pane (<c>Tower</c>, <c>Collector</c>,
    /// <c>TowerBridge</c>), matched case-insensitively so a harness can write
    /// <c>tower</c>.</para>
    /// </summary>
    private bool FillHand(string unit)
    {
        // The rift lab is not on the left pane. It has its own button
        // (commandBaseButtonMgmt.buildCommandBaseButton), and boot: does not
        // press it, so the lab is NOT in hand after boot:.
        if (unit.Equals("riftlab", StringComparison.OrdinalIgnoreCase) ||
            unit.Equals("commandbase", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var btn = GameSpace.instance?.commandBaseButtonMgmt?.buildCommandBaseButton;
                if (btn == null) { _log.LogWarning("DEVCMD build: no rift lab button"); return false; }
                btn.onClick.Invoke();
                return true;
            }
            catch (Exception e) { _log.LogWarning($"DEVCMD build riftlab: {e.Message}"); return false; }
        }

        LeftPane? pane = null;
        try { pane = UnityEngine.Object.FindObjectOfType<LeftPane>(); } catch { }
        if (pane == null) { _log.LogWarning("DEVCMD build: no LeftPane - is a mission actually loaded?"); return false; }

        var want = "BuildUnit" + unit;
        foreach (var m in typeof(LeftPane).GetMethods())
        {
            if (m.GetParameters().Length != 0) continue;
            if (!string.Equals(m.Name, want, StringComparison.OrdinalIgnoreCase)) continue;
            try { m.Invoke(pane, null); return true; }
            catch (Exception e) { _log.LogWarning($"DEVCMD build {unit}: {m.Name} threw: {e.Message}"); return false; }
        }
        _log.LogWarning($"DEVCMD build: no left-pane handler {want} - use the pane's own name, e.g. Tower, Collector, TowerBridge");
        return false;
    }

    /// <summary>Loads a Farsite mission directly, with no MissionGate check
    /// (unlike CW4Archipelago.Debug's boot:).</summary>
    private void Boot(string specifier)
    {
        GameSpace.specifierToApply = specifier;
        GameSpace.titleToApply = specifier;
        GameSpace.guidToApply = "";
        LoadingScreen.LoadGame(specifier, true, false, GameSpace.CATEGORY.FARSITE, -1);
        _log.LogInfo($"DEVCMD boot: {specifier}");
    }

    private void CloseAda()
    {
        int closed = 0;
        try
        {
            // FindObjectsOfTypeAll, not FindObjectsOfType: the log can be
            // inactive and still needs closing.
            var logs = Resources.FindObjectsOfTypeAll<ADAMessageLog>();
            if (logs != null)
                foreach (var lg in logs)
                {
                    if (lg == null) continue;
                    try { lg.Close(); closed++; } catch { }
                }
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD ada:close: {e.Message}"); }
        _log.LogInfo($"DEVCMD ada:close: closed {closed} message log(s)");
    }

    /// <summary>Unpause by clearing every pause owner - a mission that is still
    /// showing its intro holds several, so setting one flag is not enough.</summary>
    private void Sim(string arg)
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVCMD sim: no GameSpace"); return; }
        var tok = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var what = tok.Length > 0 ? tok[0].ToLowerInvariant() : "run";

        if (what == "pause") { gs.Pause("cw4dev", true); _log.LogInfo("DEVCMD sim: paused"); return; }

        var owners = new System.Collections.Generic.List<string>();
        try { foreach (var o in gs.pauseOwner) owners.Add(o); } catch { }
        foreach (var o in owners)
        {
            try { gs.Pause(o, false); } catch { }
        }
        if (tok.Length > 1 && int.TryParse(tok[1], out var sp)) gs.GAME_SPEED = sp;
        _log.LogInfo($"DEVCMD sim: cleared [{string.Join(",", owners)}] paused={gs.paused} speed={gs.GAME_SPEED}");
    }

    /// <summary>Places units for testing. Takes the game's REAL unit name, not a
    /// build-pane key: "TowerBridge" not "pylon", "Collector" not "miner",
    /// "CommandBase" not "riftlab". See docs/research-findings.md, "Unit
    /// naming" - passing a build-pane key returns null and places nothing.</summary>
    private void Spawn(string arg)
    {
        var tok = arg.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length == 0) { _log.LogWarning("DEVCMD spawn: need a unit name"); return; }
        var name = tok[0];
        int count = tok.Length > 1 && int.TryParse(tok[1], out var c) ? c : 1;

        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVCMD spawn: no GameSpace"); return; }

        Vector3 anchor;
        CommandBase? cb = null;
        try { cb = gs.commandBase; } catch { }
        if (cb != null) anchor = cb.transform.position;
        else
        {
            // World x/z are cells; only the height needs a lookup. Not
            // World.GetCreeperVertex, which is mesh-local.
            // proven: cell-equals-world-xz (docs/proven-requirements.json)
            int cx = World.WORLD_CELL_WIDTH / 2, cy = World.WORLD_CELL_HEIGHT / 2;
            float y = 0f;
            try { y = UnitManager.GetMinHeight(new Vector3(cx, 0f, cy), 0f, 0, false, false, false); }
            catch { }
            anchor = new Vector3(cx, y, cy);
        }

        int made = 0;
        for (int i = 0; i < count; i++)
        {
            var pos = anchor + new Vector3(-8f - 4f * i, 0f, -6f);
            try { if (UnitManager.CreateUnitAtPosition(name, pos) != null) made++; }
            catch (Exception e) { _log.LogWarning($"DEVCMD spawn '{name}': {e.Message}"); break; }
        }
        _log.LogInfo(made == 0
            ? $"DEVCMD spawn {name}: 0/{count} - is that the REAL unit name? build-pane keys do not work"
            : $"DEVCMD spawn {name}: {made}/{count} placed");
    }

    /// <summary>What the cheat strip currently says, and how many times it has
    /// been redrawn. Colour tags are left in: green means on, and asserting on
    /// the tag is how tools/devtools-test.sh reads the strip without a
    /// screenshot.</summary>
    private void OverlayDump()
    {
        _log.LogInfo($"DEVCMD overlay: redraws={DevOverlay.Redraws} text='{DevOverlay.LastText}'");
    }

    /// <summary>Open the Farsite Expedition level select from the main menu by
    /// invoking the button's own onClick: synthetic mouse input (SetCursorPos
    /// plus mouse_event) does not reach CW4's UI. CW4Archipelago.Debug has its
    /// own copy; this plugin must not depend on it.</summary>
    private void StoryOpen()
    {
        try
        {
            var gg = GameGalaxy.instance;
            var btn = gg?.farsiteButton?.GetComponent<UnityEngine.UI.Button>();
            if (btn == null) { _log.LogWarning("DEVCMD story:open: no farsite button (are you on the main menu?)"); return; }
            btn.onClick.Invoke();
            _log.LogInfo("DEVCMD story:open");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD story:open: {e.Message}"); }
    }

    /// <summary>Nullify probes behind FinaleLock (docs/research-findings.md
    /// "Nullification is a fourth removal path, and `impervious` does not stop
    /// it"). Per-instance levers on UnitManager:
    ///   CAN_NULLIFY   whether a nullifier may target it at all
    ///   impervious    whether it can be harmed
    ///
    ///   null:list                    every nullifiable unit, with an index
    ///   null:protect &lt;name|all&gt;    clear CAN_NULLIFY only - impervious is NOT touched
    ///   null:allow &lt;name|all&gt;      set CAN_NULLIFY back to true
    ///   null:targets &lt;name&gt;         what GetNullifierTargets finds near the first match
    ///   null:kill &lt;i&gt;                spawn a fed nullifier beside unit i
    /// &lt;name&gt; is a data-name prefix (a CMOD unit's GUID prefix works).
    /// </summary>
    private void Nullify(string arg)
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVCMD null: no GameSpace"); return; }
        var tok = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var what = tok.Length > 0 ? tok[0].ToLowerInvariant() : "list";
        string target = tok.Length > 1 ? tok[1].ToLowerInvariant() : "";

        var units = new System.Collections.Generic.List<UnitManager>();
        try { foreach (var u in gs.nullifiableUnits) if (u != null) units.Add(u); } catch { }
        // Sorted by data name then x, so null:list indices stay valid for
        // null:kill. The source is a HashSet with no stable order.
        units.Sort((a, b) =>
        {
            string na = "", nb = "";
            try { na = a.GetDataName() ?? ""; } catch { }
            try { nb = b.GetDataName() ?? ""; } catch { }
            int c = string.CompareOrdinal(na, nb);
            if (c != 0) return c;
            try { return a.transform.position.x.CompareTo(b.transform.position.x); } catch { return 0; }
        });

        // Match by data-name prefix - CMOD units report a GUID, so "abe9d7ea" is
        // enough to name the neutron reactor.
        System.Collections.Generic.List<UnitManager> Match(string prefix)
        {
            var hits = new System.Collections.Generic.List<UnitManager>();
            foreach (var u in units)
            {
                string nm = "";
                try { nm = (u.GetDataName() ?? "").ToLowerInvariant(); } catch { }
                if (prefix.Length > 0 && (prefix == "all" || nm.StartsWith(prefix)))
                    hits.Add(u);
            }
            return hits;
        }

        if (what == "list")
        {
            _log.LogWarning($"DEVNULL count={units.Count}");
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                string name = "?"; var pos = Vector3.zero;
                bool can = false, imp = false;
                try { name = u.GetDataName() ?? u.GetIl2CppType().Name; } catch { }
                try { pos = u.transform.position; } catch { }
                try { can = u.CAN_NULLIFY; } catch { }
                try { imp = u.impervious; } catch { }
                _log.LogWarning($"DEVNULL [{i}] {name} CAN_NULLIFY={can} impervious={imp} " +
                                $"pos=({pos.x:0},{pos.z:0})");
            }
            return;
        }

        if (what == "protect" || what == "allow")
        {
            bool allow = what == "allow";
            var hits = Match(target);
            foreach (var u in hits)
            {
                // One-shot: the sim resets CAN_NULLIFY every tick, which is why
                // FinaleLock filters GetNullifierTargets instead.
                // proven: can-nullify-reset-every-tick (docs/proven-requirements.json)
                // impervious is untouched: these units are impervious in vanilla
                // and still nullifiable.
                // proven: impervious-does-not-block-nullify (docs/proven-requirements.json)
                try { u.CAN_NULLIFY = allow; } catch { }
            }
            _log.LogWarning($"DEVNULL {what} '{target}': {hits.Count} unit(s) -> CAN_NULLIFY={allow}");
            return;
        }

        if (what == "targets")
        {
            // Ask the GAME what a nullifier would consider a valid target at
            // this spot, rather than relying on a spawned nullifier (see
            // null:kill).
            var picked = Match(target);
            if (picked.Count == 0)
            {
                _log.LogWarning($"DEVCMD null:targets: nothing matches '{target}'");
                return;
            }
            try
            {
                var pos = picked[0].transform.position;
                int cx = UnitManager.GetCellX(pos.x), cy = UnitManager.GetCellY(pos.z);
                var found = Nullifier.GetNullifierTargets(cx, cy, 8);
                int n = found == null ? 0 : found.Count;
                _log.LogWarning($"DEVNULL targets near '{target}' at cell ({cx},{cy}): {n}");
                if (found != null)
                    foreach (var f in found)
                    {
                        if (f == null) continue;
                        string nm = "?"; bool can = false;
                        try { nm = f.GetDataName() ?? f.GetIl2CppType().Name; } catch { }
                        try { can = f.CAN_NULLIFY; } catch { }
                        _log.LogWarning($"DEVNULL   target {nm} CAN_NULLIFY={can}");
                    }
            }
            catch (Exception e) { _log.LogWarning($"DEVNULL targets: {e.Message}"); }
            return;
        }

        if (what == "kill")
        {
            if (!int.TryParse(target, out var idx) || idx < 0 || idx >= units.Count)
            {
                _log.LogWarning($"DEVCMD null:kill: index 0..{units.Count - 1}");
                return;
            }
            var u = units[idx];
            Vector3 pos;
            try { pos = u.transform.position; } catch { return; }

            // Spawns a finished, fed, impervious nullifier beside the target.
            // Spawned units are not adopted as network nodes (proven:
            // spawned-units-not-adopted, docs/proven-requirements.json); whether
            // a directly fed one fires is not established. null:targets asks
            // the game directly.
            UnitManager? nul = null;
            try { nul = UnitManager.CreateUnitAtPosition("Nullifier", pos + new Vector3(3f, 0f, 0f)); }
            catch (Exception e) { _log.LogWarning($"DEVNULL kill: {e.Message}"); return; }
            if (nul == null) { _log.LogWarning("DEVNULL kill: could not place a Nullifier"); return; }
            try { nul.CompleteTheBuild(true); } catch { }
            try { nul.ammo = nul.MAX_AMMO; } catch { }
            try { nul.impervious = true; } catch { }
            try { gs.RefreshCollectors(); } catch { }

            string name = "?"; try { name = u.GetDataName() ?? ""; } catch { }
            bool can = false; try { can = u.CAN_NULLIFY; } catch { }
            _log.LogWarning($"DEVNULL kill: nullifier placed beside [{idx}] {name} " +
                            $"(CAN_NULLIFY={can}); watch the count");
            _watchNullCountdown = 900;
            return;
        }

        _log.LogWarning("DEVCMD null: expected list | protect <name> | allow <name> | targets <name> | kill <i>");
    }

    private int _watchNullCountdown;

    private void NullifyWatchTick()
    {
        if (_watchNullCountdown <= 0) return;
        _watchNullCountdown--;
        if (_watchNullCountdown % 120 != 0) return;
        try
        {
            var gs = GameSpace.instance;
            if (gs == null) return;
            int n = 0;
            foreach (var u in gs.nullifiableUnits) if (u != null) n++;
            _log.LogWarning($"DEVNULL watch: nullifiable remaining = {n}");
        }
        catch { }
    }

    /// <summary>Objective slots and the live counters behind them.
    ///
    /// Answers what per-instance location checks need to know: whether
    /// MissionObjectiveData.count really is live progress, and what the target
    /// totals are. The totals come from the game's own sets - gs.totems,
    /// gs.nullifiableUnits, gs.mustCollect/maxMustCollect - not from a table we
    /// maintain.</summary>
    private void ObjectiveDump()
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVCMD obj:dump: no GameSpace"); return; }
        var world = gs.world;
        if (world == null) { _log.LogWarning("DEVCMD obj:dump: no World"); return; }

        string spec = ""; try { spec = gs.specifier ?? ""; } catch { }

        int totems = 0, totemsOn = 0;
        try
        {
            foreach (var t in gs.totems)
            {
                if (t == null) continue;
                totems++;
                try { if (t.totemComplete) totemsOn++; } catch { }
            }
        }
        catch { }

        int nullifiable = 0;
        try { foreach (var u in gs.nullifiableUnits) { if (u != null) nullifiable++; } } catch { }

        // WHERE the nullify targets are: for SPAN they are most objectives
        // (counts: apworld/cw4/span_data.py SPAN_INSTANCE_COUNTS).
        try
        {
            foreach (var u in gs.nullifiableUnits)
            {
                if (u == null) continue;
                int creepN = -1, terrN = -1;
                try { creepN = world.GetCreeper(u.cellX, u.cellY); } catch { }
                try { terrN = world.GetTerrain(u.cellX, u.cellY); } catch { }
                _log.LogWarning($"DEVOBJ nullifiable {u.name} at cell ({u.cellX},{u.cellY}) " +
                                $"cellHeight {u.cellHeight} terrain {terrN} creeper {creepN}");
            }
        }
        catch { }
        int mustCollect = 0;
        try { foreach (var u in gs.mustCollect) { if (u != null) mustCollect++; } } catch { }
        int caches = 0;
        try { foreach (var c in gs.infocaches) { if (c != null) caches++; } } catch { }
        int maxCollect = 0; try { maxCollect = gs.maxMustCollect; } catch { }

        // WHERE the caches are, from the live units.
        try
        {
            foreach (var u in gs.mustCollect)
            {
                if (u == null) continue;
                _log.LogWarning($"DEVOBJ mustCollect {u.name} at cell ({u.cellX},{u.cellY}) height {u.cellHeight}");
            }
        }
        catch { }
        try
        {
            foreach (var c in gs.infocaches)
            {
                if (c == null) continue;
                // Creeper on the cell, so a flooded cache can be told from a
                // buried one.
                int creep = -1;
                try { creep = world.GetCreeper(c.cellX, c.cellY); } catch { }
                // BURIED is a terrain fact, not a creeper one, and the two get
                // confused constantly. A buried cache sits BELOW the ground at
                // its own cell and needs a Terp to dig out; a flooded one sits
                // on open ground under creeper. Print both numbers so a harness
                // can tell which map it is looking at instead of assuming.
                int terr = -1;
                try { terr = world.GetTerrain(c.cellX, c.cellY); } catch { }
                bool buried = terr >= 0 && terr > c.cellHeight;
                _log.LogWarning($"DEVOBJ infocache {c.name} at cell ({c.cellX},{c.cellY}) " +
                                $"cellHeight {c.cellHeight} terrain {terr} buried {buried} " +
                                $"creeper {creep} retrieved {c.retrieved}");
            }
        }
        catch { }

        // IS THE MISSION ALREADY WON at load? Matters where no objective is
        // required. proven: span-not-vacuously-complete
        // (docs/proven-requirements.json)
        string won = "?";
        try { won = world.IsMissionComplete().ToString(); } catch (Exception e) { won = "!" + e.Message; }
        string persisted = "?";
        try { persisted = MissionCompletionStats.IsMissionComplete(spec).ToString(); } catch (Exception e) { persisted = "!" + e.Message; }

        _log.LogWarning($"DEVOBJ mission={spec} totems={totemsOn}/{totems} nullifiable={nullifiable} " +
                        $"mustCollect={mustCollect} maxMustCollect={maxCollect} infocaches={caches} " +
                        $"IsMissionComplete={won} persistedComplete={persisted}");

        try
        {
            var objs = world.missionObjectives;
            if (objs == null) { _log.LogWarning("DEVOBJ no missionObjectives"); return; }
            for (int i = 0; i < objs.Length; i++)
            {
                var o = objs[i];
                if (o == null) { _log.LogWarning($"DEVOBJSLOT {i} null"); continue; }
                int count = -1, extra = -1; bool req = false, en = false, done = false; string custom = "";
                try { count = o.count; } catch { }
                try { extra = o.extra; } catch { }
                try { req = o.required; } catch { }
                try { en = o.enabled; } catch { }
                try { custom = o.customName ?? ""; } catch { }
                try { done = world.IsMissionObjectiveComplete(i); } catch { }
                _log.LogWarning($"DEVOBJSLOT {i} enabled={en} required={req} count={count} extra={extra} " +
                                $"complete={done} custom='{custom}'");
            }
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD obj:dump: {e.Message}"); }
    }

    // Energy probe state: BeginCapacityProbe over-sets energyStore and reads it
    // back a few ticks later. energyStore mirrors the rift lab's ammo, so the
    // read-back is the current store, not a capacity (capacity is the rift
    // lab's MAX_AMMO, printed by energy:scan).
    private int _capCountdown;
    private float _capSaved;

    /// <summary>Energy probes. Which levers are real: docs/research-findings.md
    /// "Energy: the store is the rift lab's ammo".
    ///
    ///   energy:cap            over-set energyStore and read back the store (capacity is energy:scan's MAX_AMMO)
    ///   energy:supply &lt;n&gt;     add n to SUPPLY on every unit (no player filter), then read back
    ///   energy:const &lt;n&gt;      add n to the Tower/CommandBase SUPPLY constant, then read back
    ///   energy:eff &lt;mult&gt;     multiply Tower.efficiency, then report production
    ///
    /// Later probes, each explained at its branch: scan, gen &lt;n&gt;,
    /// build [unit], give &lt;n&gt;, ammo &lt;n&gt;, refresh, max &lt;n&gt;, rate &lt;n&gt;,
    /// set &lt;n&gt; and add [unit].
    /// </summary>
    private void Energy(string arg)
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVCMD energy: no GameSpace"); return; }
        var tok = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var what = tok.Length > 0 ? tok[0].ToLowerInvariant() : "cap";
        float amt = tok.Length > 1 && float.TryParse(tok[1], out var a) ? a : 0f;

        if (what == "cap") { BeginCapacityProbe(gs); return; }

        if (what == "supply")
        {
            int touched = 0;
            try
            {
                foreach (var u in AllPlayerUnits(gs))
                {
                    try { u.SUPPLY = u.SUPPLY + (int)amt; touched++; } catch { }
                }
            }
            catch { }
            _log.LogWarning($"DEVENERGY supply +{(int)amt} on {touched} unit(s)");
            BeginCapacityProbe(gs);
            return;
        }

        if (what == "const")
        {
            // The per-TYPE SUPPLY constant the instances are built from.
            var ud = gs.unitData;   // UnitData is per-GameSpace, not static
            if (ud == null) { _log.LogWarning("DEVENERGY const: no UnitData"); return; }
            string[] names = { "Tower", "CommandBase" };
            foreach (var n in names)
            {
                try
                {
                    var c = ud.GetUnitContants(n);
                    if (c == null) { _log.LogWarning($"DEVENERGY const: no constants for '{n}'"); continue; }
                    int before = c.SUPPLY;
                    c.SUPPLY = before + (int)amt;
                    ud.SetUnitConstants(n, c);
                    _log.LogWarning($"DEVENERGY const {n}.SUPPLY {before} -> {c.SUPPLY}");
                }
                catch (Exception e) { _log.LogWarning($"DEVENERGY const {n}: {e.Message}"); }
            }
            // Request a collector refresh so the constant change is picked up.
            // SUPPLY is the build-supply system, not energy
            // (docs/research-findings.md "What is NOT the energy economy").
            try { gs.shouldRefreshCollectors = true; _log.LogWarning("DEVENERGY const: requested collector refresh"); }
            catch (Exception e) { _log.LogWarning($"DEVENERGY const refresh: {e.Message}"); }
            BeginCapacityProbe(gs);
            return;
        }

        if (what == "eff")
        {
            int towers = 0;
            try
            {
                foreach (var u in AllPlayerUnits(gs))
                {
                    var t = u.TryCast<Tower>();
                    if (t == null) continue;
                    try { t.efficiency = t.efficiency * (amt <= 0f ? 1f : amt); towers++; } catch { }
                }
            }
            catch { }
            _log.LogWarning($"DEVENERGY efficiency x{amt} on {towers} tower(s); " +
                            $"production now {gs.energyProduction:0.00} store {gs.energyStore:0.0}");
            return;
        }

        if (what == "scan")
        {
            // Every numeric energy-ish field on GameSpace and World at once: run
            // it before and after a change and see which value moves.
            var w = gs.world;
            void F(string name, float v) => _log.LogWarning($"DEVSCAN {name}={v:0.###}");
            try { F("gs.energyStore", gs.energyStore); } catch { }
            try { F("gs.energyProduction", gs.energyProduction); } catch { }
            try { F("gs.energyProductionUnClamped", gs.energyProductionUnClamped); } catch { }
            try { F("gs.energyUse", gs.energyUse); } catch { }
            try { F("gs.energyDeficit", gs.energyDeficit); } catch { }
            try { F("gs.avg_energyUse", gs.avg_energyUse); } catch { }
            try { F("gs.avg_energyDeficit", gs.avg_energyDeficit); } catch { }
            try { F("gs.lifticStore", gs.lifticStore); } catch { }
            try { F("gs.argStore", gs.argStore); } catch { }
            try { F("gs.anticreeperStore", gs.anticreeperStore); } catch { }
            try { F("gs.ultracStore", gs.ultracStore); } catch { }
            try { F("gs.treeProduction", gs.treeProduction); } catch { }
            if (w != null)
            {
                try { F("world.statEnergyStore", w.statEnergyStore); } catch { }
                try { F("world.statEnergyGeneration", w.statEnergyGeneration); } catch { }
                try { F("world.statEnergyUse", w.statEnergyUse); } catch { }
                try { F("world.statEnergyBonus", w.statEnergyBonus); } catch { }
                try { F("world.statEnergyEco", w.statEnergyEco); } catch { }
            }
            // supplyUsed/supplyMax are the build-supply system, not energy
            // (docs/research-findings.md "What is NOT the energy economy").
            // MAX_GEN_RATE is printed for reference.
            try { _log.LogWarning($"DEVSCAN gs.supplyUsed={gs.supplyUsed} gs.supplyMax={gs.supplyMax} gs.MAX_GEN_RATE={gs.MAX_GEN_RATE:0.###}"); }
            catch (Exception e) { _log.LogWarning($"DEVSCAN supply: {e.Message}"); }

            // Energy store = rift lab ammo, capacity = its MAX_AMMO. The sums
            // over every unit are for comparison.
            try
            {
                float ammo = 0f, maxAmmo = 0f;
                foreach (var u in AllPlayerUnits(gs))
                {
                    try { ammo += u.ammo; maxAmmo += u.MAX_AMMO; } catch { }
                }
                _log.LogWarning($"DEVSCAN sum(unit.ammo)={ammo:0.###} sum(unit.MAX_AMMO)={maxAmmo:0.###}");
                var cb = gs.commandBase;
                if (cb != null)
                    _log.LogWarning($"DEVSCAN riftlab ammo={cb.ammo:0.###} MAX_AMMO={cb.MAX_AMMO:0.###} SUPPLY={cb.SUPPLY}");
            }
            catch (Exception e) { _log.LogWarning($"DEVSCAN ammo: {e.Message}"); }

            int units = 0, towers = 0;
            try
            {
                foreach (var u in AllPlayerUnits(gs))
                {
                    units++;
                    if (u.TryCast<Tower>() != null) towers++;
                }
            }
            catch { }
            _log.LogWarning($"DEVSCAN units={units} towers={towers}");
            return;
        }

        if (what == "gen")
        {
            // Sustained generation: add energy to the rift lab every frame. The
            // base has no production-rate field, so this IS the lever - and it
            // is indistinguishable from the rift lab producing more, because the
            // store is its ammo.
            DevTools.GenerationBonus = amt;
            _log.LogWarning($"DEVENERGY generation bonus set to {amt:0.###}/sec");
            _watchCountdown = 900;
            return;
        }

        if (what == "build")
        {
            // Spawns a unit beside the rift lab and leaves it unfinished, then
            // watches the store while it builds. It draws its build energy from
            // the store as a build: unit does (proven:
            // construction-draws-from-store (docs/proven-requirements.json)).
            string unit = tok.Length > 1 ? tok[1] : "Cannon";
            var cb = gs.commandBase;
            if (cb == null) { _log.LogWarning("DEVENERGY build: no command base"); return; }
            _addIndex++;
            float ang = _addIndex * 1.05f;
            var pos = cb.transform.position + new Vector3(Mathf.Cos(ang) * 5f, 0f, Mathf.Sin(ang) * 5f);
            UnitManager? made = null;
            try { made = UnitManager.CreateUnitAtPosition(unit, pos); } catch { }
            try { gs.RefreshCollectors(); } catch { }
            bool building = false;
            try { building = made != null && made.isBuilding; } catch { }
            _log.LogWarning($"DEVENERGY build {unit}: placed={made != null} isBuilding={building} " +
                            $"riftlab ammo={cb.ammo:0.#}/{cb.MAX_AMMO:0.#}");
            _watchCountdown = 900;
            return;
        }

        if (what == "give")
        {
            // The store IS the rift lab's ammo, so adding to that ammo is real
            // energy - unlike writing gs.energyStore, which is only a mirror the
            // sim recomputes.
            try
            {
                var cb = gs.commandBase;
                if (cb == null) { _log.LogWarning("DEVENERGY give: no command base"); return; }
                float was = cb.ammo;
                cb.ammo = Mathf.Min(cb.ammo + amt, cb.MAX_AMMO);
                _log.LogWarning($"DEVENERGY give: riftlab ammo {was:0.###} -> {cb.ammo:0.###} (max {cb.MAX_AMMO:0.###})");
                _watchCountdown = 600;
            }
            catch (Exception e) { _log.LogWarning($"DEVENERGY give: {e.Message}"); }
            return;
        }

        if (what == "ammo")
        {
            // Adds n to MAX_AMMO on every unit AllPlayerUnits yields (all of
            // gs.units and gs.flyingUnits, no player filter). Only the rift
            // lab's MAX_AMMO is energy capacity.
            int n = 0;
            try
            {
                foreach (var u in AllPlayerUnits(gs))
                {
                    try { u.MAX_AMMO = u.MAX_AMMO + amt; n++; } catch { }
                }
            }
            catch { }
            _log.LogWarning($"DEVENERGY MAX_AMMO +{amt:0.###} on {n} unit(s)");
            return;
        }

        if (what == "refresh")
        {
            // Calls the game's own collector rebuild. For units the sim adopts,
            // use build:, not spawn:. proven: spawned-units-not-adopted
            // (docs/proven-requirements.json)
            try { gs.RefreshCollectors(); _log.LogWarning("DEVENERGY RefreshCollectors() called"); }
            catch (Exception e) { _log.LogWarning($"DEVENERGY refresh: {e.Message}"); }
            return;
        }

        if (what == "max")
        {
            // Adds n to GameSpace.supplyMax (build supply, not energy).
            try
            {
                int was = gs.supplyMax;
                gs.supplyMax = was + (int)amt;
                _log.LogWarning($"DEVENERGY supplyMax {was} -> {gs.supplyMax}");
            }
            catch (Exception e) { _log.LogWarning($"DEVENERGY max: {e.Message}"); }
            return;
        }

        if (what == "rate")
        {
            try
            {
                float was = gs.MAX_GEN_RATE;
                gs.MAX_GEN_RATE = was + amt;
                _log.LogWarning($"DEVENERGY MAX_GEN_RATE {was:0.###} -> {gs.MAX_GEN_RATE:0.###}");
            }
            catch (Exception e) { _log.LogWarning($"DEVENERGY rate: {e.Message}"); }
            return;
        }

        if (what == "set")
        {
            // Decisive test: is a one-shot write to energyStore kept, clamped to
            // a capacity, or discarded outright? Watch the value over several
            // seconds rather than reading it once.
            try
            {
                float was = gs.energyStore;
                gs.energyStore = amt;
                _log.LogWarning($"DEVENERGY set store {was:0.0} -> {amt:0.0}; watching");
                _watchCountdown = 600;   // ~10s at 60fps
            }
            catch (Exception e) { _log.LogWarning($"DEVENERGY set: {e.Message}"); }
            return;
        }

        if (what == "add")
        {
            // Spawns one unit beside the rift lab and logs the store before and
            // after. A spawned unit is never adopted by the sim, so it claims no
            // land and adds no production; use build: for that.
            // proven: spawned-units-not-adopted (docs/proven-requirements.json)
            string unit = tok.Length > 1 ? tok[1] : "Tower";
            float before = MeasureNow(gs);
            var cb = gs.commandBase;
            _addIndex++;
            float ang = _addIndex * 1.05f;
            const float rad = 5f;
            var pos = cb != null
                ? cb.transform.position + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad)
                : Vector3.zero;
            UnitManager? created = null;
            try { created = UnitManager.CreateUnitAtPosition(unit, pos); } catch { }
            string kind = "null";
            bool building = false;
            if (created != null)
            {
                try { kind = created.GetIl2CppType().Name; } catch { }
                try { building = created.isBuilding; } catch { }
                try { created.CompleteTheBuild(true); } catch { }
            }
            try { gs.RefreshCollectors(); } catch { }
            _log.LogWarning($"DEVENERGY add {unit}: type={kind} wasBuilding={building} store={before:0.0}");
            BeginCapacityProbe(gs);
            return;
        }

        _log.LogWarning("DEVCMD energy: expected cap | scan | supply <n> | const <n> | eff <mult> | " +
                        "gen <n> | build [unit] | give <n> | ammo <n> | refresh | max <n> | " +
                        "rate <n> | set <n> | add [unit]");
    }

    /// <summary>Current energyStore (a mirror of the rift lab's ammo), logged as
    /// the before value by energy:add.</summary>
    private static float MeasureNow(GameSpace gs)
    {
        try { return gs.energyStore; } catch { return -1f; }
    }

    private void BeginCapacityProbe(GameSpace gs)
    {
        try
        {
            _capSaved = gs.energyStore;
            gs.energyStore = 1_000_000f;   // the sim rewrites this mirror from the rift lab's ammo
            _capCountdown = 15;            // ~a quarter second of ticks
            _log.LogWarning($"DEVENERGY store probe: store was {_capSaved:0.0}, over-set; reading back shortly");
        }
        catch (Exception e) { _log.LogWarning($"DEVENERGY store probe: {e.Message}"); }
    }

    private int _addIndex;
    private int _watchCountdown;

    private void WatchTick()
    {
        if (_watchCountdown <= 0) return;
        _watchCountdown--;
        if (_watchCountdown % 120 != 0) return;   // log about every 2 seconds
        try
        {
            var gs = GameSpace.instance;
            if (gs == null) return;
            var w = gs.world;
            float hud = -1f; try { if (w != null) hud = w.statEnergyStore; } catch { }
            _log.LogWarning($"DEVENERGY watch t-{_watchCountdown / 60}s store={gs.energyStore:0.0} HUDstore={hud:0.0}");
        }
        catch { }
    }

    private void CapacityProbeTick()
    {
        if (_capCountdown <= 0) return;
        if (--_capCountdown > 0) return;
        try
        {
            var gs = GameSpace.instance;
            if (gs == null) return;
            // HUD figures alongside the raw ones, for comparison.
            float sStore = -1f, sGen = -1f, sUse = -1f, sBonus = -1f, sEco = -1f;
            var w = gs.world;
            if (w != null)
            {
                try { sStore = w.statEnergyStore; } catch { }
                try { sGen = w.statEnergyGeneration; } catch { }
                try { sUse = w.statEnergyUse; } catch { }
                try { sBonus = w.statEnergyBonus; } catch { }
                try { sEco = w.statEnergyEco; } catch { }
            }
            _log.LogWarning($"DEVENERGY measured store={gs.energyStore:0.0} " +
                            $"prod={gs.energyProduction:0.00} use={gs.energyUse:0.00} | " +
                            $"HUD store={sStore:0.0} gen={sGen:0.00} use={sUse:0.00} " +
                            $"bonus={sBonus:0.00} eco={sEco:0.00}");
        }
        catch { }
    }

    private static System.Collections.Generic.IEnumerable<UnitManager> AllPlayerUnits(GameSpace gs)
    {
        foreach (var u in gs.units) if (u != null) yield return u;
        var fly = gs.flyingUnits;
        if (fly != null) foreach (var f in fly) if (f != null) yield return f;
    }

    /// <summary>Terrain, platform and legal grids plus every unit's cell and
    /// reach for the live mission, written to a file for tools/reachability.py
    /// (a FILE, not the log: a 200x150 map is 30,000 cells).
    ///
    /// GetTerrain(x, y) is used rather than the raw World.terrain array: that
    /// array has a sectored layout, and indexing it wrongly yields a plausible
    /// but scrambled map.</summary>
    private void MapDump(string path)
    {
        if (path.Length == 0) { _log.LogWarning("DEVCMD map:dump: need a path"); return; }
        var gs = GameSpace.instance;
        var w = gs?.world;
        if (w == null) { _log.LogWarning("DEVCMD map:dump: no world - boot a mission first"); return; }

        try
        {
            int W = World.WORLD_CELL_WIDTH, H = World.WORLD_CELL_HEIGHT;
            var sb = new System.Text.StringBuilder();
            string spec = ""; try { spec = GameSpace.specifierToApply ?? ""; } catch { }

            sb.Append("mission=").Append(spec).Append('\n');
            sb.Append("cells=").Append(W).Append('x').Append(H).Append('\n');
            sb.Append("maxLandHeight=").Append(World.MAX_LAND_HEIGHT).Append('\n');
            try { sb.Append("towerPlacementRange=").Append(Tower.PLACEMENT_RANGE).Append('\n'); }
            catch (Exception e) { sb.Append("towerPlacementRange=!").Append(e.Message).Append('\n'); }

            // Every unit on the map with its cell and its reach. The rift lab,
            // the totems, the caches and the nullify targets are all in here;
            // which is which is the analyser's problem, not this command's.
            int units = 0;
            try
            {
                foreach (var u in gs.units)
                {
                    if (u == null) continue;
                    string nm = ""; try { nm = u.GetDataName() ?? ""; } catch { }
                    int cx = -1, cy = -1, cr = -1, rng = -1;
                    bool conn = false, mine = false, nullifiable = false;
                    float wy = 0f;
                    try { cx = u.cellX; cy = u.cellY; } catch { }
                    try { cr = UnitManager.CONNECT_RANGE; } catch { }
                    try { rng = u.RANGE; } catch { }
                    try { conn = u.CONNECTABLE; } catch { }
                    try { mine = DevTools.IsPlayerUnit(u); } catch { }
                    // Whether this is a NULLIFY objective. Without it the
                    // reachability analysis could only cover totems, and nullify
                    // targets are the larger class by some margin.
                    try { nullifiable = u.CAN_NULLIFY; } catch { }
                    // Elevation, for the BURIED question. What makes a cache
                    // buried is sitting below the terrain above it, which the
                    // column height alone cannot express.
                    try { wy = u.transform.position.y; } catch { }
                    var held = new System.Text.StringBuilder();
                    try
                    {
                        var wh = u.waresHeld;
                        if (wh != null)
                            foreach (var kv in wh)
                            {
                                if (kv.Value <= 0) continue;
                                if (held.Length > 0) held.Append(',');
                                held.Append('w').Append(kv.Key).Append('x').Append(kv.Value);
                            }
                    }
                    catch { }
                    // WHAT A POD CONTAINS: authored per map, so read
                    // Pod.resourceType; waresHeld is empty at load.
                    string pod = "";
                    try
                    {
                        var pd = u.TryCast<Pod>();
                        if (pd != null) pod = pd.resourceType.ToString();
                    }
                    catch { }
                    sb.Append("unit ").Append(nm).Append(' ').Append(cx).Append(',').Append(cy)
                      .Append(" connect=").Append(cr).Append(" range=").Append(rng)
                      .Append(" connectable=").Append(conn).Append(" mine=").Append(mine)
                      .Append(" nullifiable=").Append(nullifiable)
                      .Append(" worldY=").Append(wy.ToString("0.00"))
                      .Append(" holds=").Append(held.Length == 0 ? "-" : held.ToString())
                      .Append(" podWare=").Append(pod.Length == 0 ? "-" : pod)
                      .Append('\n');
                    units++;
                }
            }
            catch (Exception e) { sb.Append("units=!").Append(e.Message).Append('\n'); }

            // Three grids, one row per y, one character per x.
            sb.Append("terrain\n");
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int v = 0;
                    try { v = w.GetTerrain(x, y); } catch { v = -1; }
                    // 0-9 then A-K, so the full 0..MAX_LAND_HEIGHT (20) range
                    // survives; tools/reachability.py terrain_height decodes it.
                    sb.Append(v < 0 ? '?' : (v < 10 ? (char)('0' + v) : (char)('A' + v - 10)));
                }
                sb.Append('\n');
            }

            sb.Append("platform\n");
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    bool v = false;
                    try { v = w.GetPlatform(x, y); } catch { }
                    sb.Append(v ? '1' : '0');
                }
                sb.Append('\n');
            }

            sb.Append("legal\n");
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    bool v = false;
                    try { v = w.GetLegalUnitCellIfSet(x, y); } catch { }
                    sb.Append(v ? '1' : '0');
                }
                sb.Append('\n');
            }

            System.IO.File.WriteAllText(path, sb.ToString());
            _log.LogWarning($"DEVMAP wrote '{path}' mission={spec} cells={W}x{H} units={units}");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD map:dump: {e.Message}"); }
    }

    private string? _mapShotPath;
    private string _mapShotMission = "";
    private float _mapShotAt;

    /// <summary>Straight-down picture of the whole loaded mission as a PNG for
    /// the Visual Tracker pack, without fog, creeper, live digitalis, interface
    /// or floating text (docs/visual-tracker.md "Taking the pictures").
    ///
    /// Clears the map here and leaves it cleared; MapShotTick takes the picture
    /// once the ground is redrawn. Pause first (sim:pause), so that nothing
    /// moves or spawns before the picture.</summary>
    private void MapShot(string path)
    {
        if (path.Length == 0) { _log.LogWarning("DEVCMD map:shot: need a path"); return; }
        if (_mapShotPath != null) { _log.LogWarning("DEVCMD map:shot: the previous picture is not taken yet"); return; }
        var gs = GameSpace.instance;
        var w = gs?.world;
        if (w == null) { _log.LogWarning("DEVCMD map:shot: no world - boot a mission first"); return; }
        // A guid the game does not know still loads a mission, with an empty map.
        if (World.WORLD_CELL_WIDTH == 0) { _log.LogWarning($"DEVCMD map:shot: {gs!.specifier} has no map"); return; }

        w.DeleteAllCreeper(true, true);
        var digitalis = w.digitalis;
        if (digitalis != null) digitalis.ClearAllLiveDigitalis();
        for (int x = 0; x < World.WORLD_CELL_WIDTH; x++)
        {
            for (int y = 0; y < World.WORLD_CELL_HEIGHT; y++)
            {
                w.SetFogTerrain(x, y, 0);
                w.SetDeFogTerrain(x, y, 1);
                if (digitalis == null) continue;
                digitalis.SetDigitalisRaw(x, y, 0);
                digitalis.MarkForRefresh(x, y);
            }
        }
        // proven: paused-ground-needs-managepanels (docs/proven-requirements.json)
        foreach (var pv in UnityEngine.Object.FindObjectsOfType<PanelsViewer>())
            pv.ManagePanels(true, true, true);

        _mapShotPath = path;
        _mapShotMission = gs!.specifier ?? "";
        // realtimeSinceStartup, not unscaledTime: that one stands still during
        // this frame, so the clearing above would use up part of the wait.
        _mapShotAt = Time.realtimeSinceStartup + 1.5f;
    }

    private void MapShotTick()
    {
        if (_mapShotPath == null || Time.realtimeSinceStartup < _mapShotAt) return;
        var path = _mapShotPath;
        _mapShotPath = null;
        try
        {
            var gs = GameSpace.instance;
            if (gs == null || gs.world == null || gs.specifier != _mapShotMission)
            { _log.LogWarning($"DEVCMD map:shot: {_mapShotMission} was left before the picture"); return; }
            TakeMapShot(path);
            _log.LogInfo($"DEVMAP shot {World.WORLD_CELL_WIDTH}x{World.WORLD_CELL_HEIGHT} cells " +
                         $"mission={_mapShotMission} -> {path}");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD map:shot: {e.Message}"); }
    }

    /// <summary>Renders the map at 8 pixels per cell through a copy of the main
    /// camera. What it hides and creates is put back even if it throws.</summary>
    private static void TakeMapShot(string path)
    {
        const int PixelsPerCell = 8;   // PIXELS_PER_CELL in tools/build_visual_pack.py
        int W = World.WORLD_CELL_WIDTH, H = World.WORLD_CELL_HEIGHT;
        int width = W * PixelsPerCell, height = H * PixelsPerCell;

        var canvases = new System.Collections.Generic.List<Canvas>();
        var texts = new System.Collections.Generic.List<Renderer>();
        var active = RenderTexture.active;
        GameObject? go = null;
        RenderTexture? rt = null;
        Texture2D? tex = null;
        try
        {
            foreach (var c in UnityEngine.Object.FindObjectsOfType<Canvas>())
            {
                if (!c.enabled) continue;
                canvases.Add(c);
                c.enabled = false;
            }
            // Unit labels and signs. Not FindObjectsOfType<TextMesh>: it throws
            // in this game.
            foreach (var t in UnityEngine.Object.FindObjectsOfType<TMPro.TextMeshPro>())
            {
                var r = t.GetComponent<Renderer>();
                if (r == null || !r.enabled) continue;
                texts.Add(r);
                r.enabled = false;
            }

            rt = new RenderTexture(width, height, 24);
            rt.antiAliasing = 4;

            go = new GameObject("cw4dev-mapshot");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(Camera.main);
            cam.enabled = false;   // renders only when told to
            cam.orthographic = true;
            cam.orthographicSize = H / 2f;
            cam.aspect = (float)W / H;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 1000f;
            // The half cell puts each cell's centre in the middle of its pixels.
            // proven: topdown-camera-half-cell (docs/proven-requirements.json)
            go.transform.position = new Vector3(W / 2f - 0.5f, 300f, H / 2f - 0.5f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            byte[] png = ImageConversion.EncodeToPNG(tex);
            File.WriteAllBytes(path, png);
        }
        finally
        {
            RenderTexture.active = active;
            foreach (var c in canvases) if (c != null) c.enabled = true;
            foreach (var r in texts) if (r != null) r.enabled = true;
            if (go != null) UnityEngine.Object.Destroy(go);
            if (rt != null) UnityEngine.Object.Destroy(rt);
            if (tex != null) UnityEngine.Object.Destroy(tex);
        }
    }

    /// <summary>Ware index -> name via DeliveryPadControls.GetWareName, the
    /// lookup the delivery pad UI uses, so it gives the word a player sees.
    /// Totem demand is reported as an index (Liftic is 30, Arg 29).</summary>
    private void WareNames()
    {
        try
        {
            DeliveryPadControls? dpc = null;
            foreach (var c in Resources.FindObjectsOfTypeAll<DeliveryPadControls>())
            {
                if (c != null) { dpc = c; break; }
            }
            if (dpc == null)
            {
                _log.LogWarning("DEVWARE: no DeliveryPadControls in the scene - boot a mission first");
                return;
            }
            for (int w = 0; w < 48; w++)
            {
                string nm;
                try { nm = dpc.GetWareName(w) ?? ""; } catch (Exception e) { nm = "!" + e.Message; }
                if (nm.Length == 0) continue;
                _log.LogWarning($"DEVWARE {w} = {nm}");
            }
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD wares:names: {e.Message}"); }
    }

    /// <summary>What every totem on this map wants, per totem, with its cell.
    /// The wanted ware is authored PER MAP, so the Factory requirement cannot be
    /// assumed from the campaign.
    ///
    /// The cell ties demand to the mod's instance numbering, (cellY, cellX)
    /// ascending (Core InstanceIndex.Assign). AMMO_WARES is the authored demand;
    /// wantedNow is GetAmmoWareWanted over slots 0-15 only, so it cannot show
    /// Liftic (30) or Arg (29).</summary>
    private void TotemWares()
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVTOTEM: no GameSpace - boot a mission first"); return; }

        string spec = ""; try { spec = GameSpace.specifierToApply ?? ""; } catch { }
        int totems = 0;
        var tally = new System.Collections.Generic.Dictionary<int, int>();

        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try { if (u.GetIl2CppType().Name != "Totem") continue; } catch { continue; }
            totems++;
            int cx = -1, cy = -1;
            try { cx = u.cellX; cy = u.cellY; } catch { }

            // AUTHORED demand: AMMO_WARES is the ware-type-to-amount map the
            // designer set. GetAmmoWareWanted is only the current shortfall.
            var authored = new System.Text.StringBuilder();
            try
            {
                var aw = u.AMMO_WARES;
                if (aw != null)
                {
                    foreach (var kv in aw)
                    {
                        if (authored.Length > 0) authored.Append(',');
                        authored.Append('w').Append(kv.Key).Append('x').Append(kv.Value);
                        tally[kv.Key] = tally.TryGetValue(kv.Key, out var c)
                            ? c + kv.Value : kv.Value;
                    }
                }
            }
            catch (Exception e) { authored.Append('!').Append(e.Message); }

            // Kept alongside so the difference between the two is visible in
            // the data rather than only asserted in a comment.
            var wanted = new System.Text.StringBuilder();
            for (int w = 0; w < 16; w++)
            {
                int amt;
                try { amt = u.GetAmmoWareWanted(w); } catch { continue; }
                if (amt <= 0) continue;
                if (wanted.Length > 0) wanted.Append(',');
                wanted.Append('w').Append(w).Append('x').Append(amt);
            }

            _log.LogWarning($"DEVTOTEM mission={spec} cell={cx},{cy} " +
                            $"authored={(authored.Length == 0 ? "NONE" : authored.ToString())} " +
                            $"wantedNow={(wanted.Length == 0 ? "NONE" : wanted.ToString())}");
        }

        var totals = new System.Text.StringBuilder();
        foreach (var kv in tally)
        {
            if (totals.Length > 0) totals.Append(',');
            totals.Append("ware").Append(kv.Key).Append('=').Append(kv.Value);
        }
        _log.LogWarning($"DEVTOTEMS mission={spec} count={totems} " +
                        $"wares[{(totals.Length == 0 ? "NONE" : totals.ToString())}]");
    }

    /// <summary>Removes the map's creeper (World.DeleteAllCreeper with
    /// includeAntiCreeper and includeWaves both false, so anti-creeper and
    /// waves stay). For a harness that needs ground cleared
    /// without fighting for it; pair with set:freezecreeper=on so it does not
    /// flow back.</summary>
    private void CreepClear()
    {
        var gs = GameSpace.instance;
        if (gs == null || gs.world == null) { _log.LogWarning("DEVCREEP: no world - boot a mission first"); return; }
        try
        {
            gs.world.DeleteAllCreeper(false, false);
            _log.LogWarning("DEVCREEP cleared all creeper");
        }
        catch (Exception e) { _log.LogWarning($"DEVCREEP clear: {e.Message}"); }
    }

    /// <summary>Where every totem on this map stands right now: complete or not,
    /// its charge (GetTotemAmmo, GetPercentComplete) and the wares it holds
    /// (waresHeld). Read-only, so a harness can watch a totem fill through play
    /// without touching it.</summary>
    private void TotemState()
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVTOTEMSTATE: no GameSpace - boot a mission first"); return; }

        int totems = 0, done = 0;
        foreach (var t in gs.totems)
        {
            if (t == null) continue;
            totems++;
            int cx = -1, cy = -1;
            try { cx = t.cellX; cy = t.cellY; } catch { }
            bool complete = false;
            try { complete = t.totemComplete; } catch { }
            if (complete) done++;
            float ammo = -1f, pct = -1f;
            try { ammo = t.GetTotemAmmo(); } catch { }
            try { pct = t.GetPercentComplete(); } catch { }
            var held = new System.Text.StringBuilder();
            try
            {
                var wh = t.waresHeld;
                if (wh != null)
                {
                    foreach (var kv in wh)
                    {
                        if (held.Length > 0) held.Append(',');
                        held.Append('w').Append(kv.Key).Append('x').Append(kv.Value.ToString("0.#"));
                    }
                }
            }
            catch (Exception e) { held.Append('!').Append(e.Message); }
            _log.LogWarning($"DEVTOTEMSTATE cell={cx},{cy} complete={complete} " +
                            $"ammo={ammo:0.##} pct={pct:0.###} held={(held.Length == 0 ? "NONE" : held.ToString())}");
        }
        // The ware sources the totems draw from: a Pod holds one ware and hands
        // it out as packets, so its ammo falling is the delivery starting.
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try { if (u.GetIl2CppType().Name != "Pod") continue; } catch { continue; }
            int px = -1, py = -1;
            try { px = u.cellX; py = u.cellY; } catch { }
            float pammo = -1f; int ware = -1; bool enemy = false, building = false;
            var pod = u.TryCast<Pod>();
            try { if (pod != null) { pammo = pod.ammo; ware = pod.resourceType; } } catch { }
            try { enemy = u.enemy; } catch { }
            try { building = u.isBuilding; } catch { }
            int creep = -1;
            try { creep = gs.world.GetCreeper(px, py); } catch { }
            _log.LogWarning($"DEVTOTEMSTATE pod cell={px},{py} ware={ware} ammo={pammo:0.##} " +
                            $"enemy={enemy} building={building} creeper={creep}");
        }
        _log.LogWarning($"DEVTOTEMSTATE total={totems} complete={done}");
    }

    /// <summary>Open the SPAN Experiments grid, the way story:open opens Farsite.
    ///
    /// The randomizer hides this button by default (ModConfig.ShowSpan), and a
    /// click on an inactive GameObject does nothing and reports nothing - so
    /// check and SAY so rather than logging a success that did not happen.</summary>
    private void SpanOpen()
    {
        try
        {
            var gg = GameGalaxy.instance;
            var go = gg?.spanButton;
            if (go == null) { _log.LogWarning("DEVCMD span:open: no span button (are you on the main menu?)"); return; }
            if (!go.activeInHierarchy)
            {
                _log.LogWarning("DEVCMD span:open: the span button is HIDDEN - the randomizer " +
                                "plugin hides it unless Missions/ShowSpan is true. Park the " +
                                "randomizer out of plugins/, or set ShowSpan=true.");
                return;
            }
            var btn = go.GetComponent<UnityEngine.UI.Button>();
            if (btn == null) { _log.LogWarning("DEVCMD span:open: span button has no Button component"); return; }
            btn.onClick.Invoke();
            _log.LogInfo("DEVCMD span:open");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD span:open: {e.Message}"); }
    }

    /// <summary>Enumerate the SPAN Experiments grid from the menu, without
    /// booting anything: every tile's (x, y, page), difficulty and objective
    /// indicators. SPAN: experimental.
    ///
    /// Tiles are found with FindObjectsOfTypeAll rather than by walking
    /// SpanSector.spanTiles0/1/2: the off-page arrays belong to inactive pages,
    /// and this avoids depending on an Il2CppReferenceArray's element type.
    ///
    /// SpanSector.GetLoc and GetGUID take three ints and the interop metadata
    /// does not say whether they are (x, y, page) or (page, x, y), so BOTH
    /// orders are printed.</summary>
    private void SpanList()
    {
        try
        {
            // WHICH SCREEN ARE WE ON: no tiles can mean the wrong screen or a
            // grid not yet enabled, so report every Span screen's active state.
            try
            {
                foreach (var t2 in Resources.FindObjectsOfTypeAll<TheSpanSector>())
                {
                    if (t2 == null) continue;
                    int names = -1;
                    try { names = TheSpanSector.planetNames == null ? -1 : TheSpanSector.planetNames.Count; } catch { }
                    try
                    {
                        var pn = TheSpanSector.planetNames;
                        if (pn != null)
                            for (int i = 0; i < pn.Count; i++)
                                _log.LogWarning($"DEVSPANNAME {i}: {pn[i]}");
                    }
                    catch (Exception e) { _log.LogWarning($"DEVSPANNAME: {e.Message}"); }
                    _log.LogWarning($"DEVSPANSYS '{t2.gameObject.name}' active={t2.gameObject.activeInHierarchy} " +
                                    $"systems={TheSpanSector.SYSTEM_COUNT} sections={TheSpanSector.SECTION_COUNT} " +
                                    $"planetNames={names} complete={TheSpanSector.GetCompleteCount()}");
                }
            }
            catch (Exception e) { _log.LogWarning($"DEVSPANSYS: {e.Message}"); }

            try
            {
                int cur = MissionCompletionStats.GetCurrentSpanSystem();
                int items = -1;
                try { items = SpanItems.spanItems == null ? -1 : SpanItems.spanItems.Count; } catch { }
                _log.LogWarning($"DEVSPANPROGRESS currentSystem={cur} initialized={SpanItems.initialized} " +
                                $"spanItems={items}");
            }
            catch (Exception e) { _log.LogWarning($"DEVSPANPROGRESS: {e.Message}"); }

            try
            {
                foreach (var sp in Resources.FindObjectsOfTypeAll<Span>())
                {
                    if (sp == null) continue;
                    _log.LogWarning($"DEVSPANVIEW '{sp.gameObject.name}' category={sp.category} " +
                                    $"active={sp.gameObject.activeInHierarchy}");
                }
            }
            catch (Exception e) { _log.LogWarning($"DEVSPANVIEW: {e.Message}"); }

            var tiles = Resources.FindObjectsOfTypeAll<SpanTile>();
            if (tiles == null || tiles.Length == 0)
            {
                _log.LogWarning("DEVCMD span:list: no tiles - open the grid first (span:open)");
                return;
            }

            foreach (var s in Resources.FindObjectsOfTypeAll<SpanSector>())
            {
                if (s == null) continue;
                try
                {
                    _log.LogWarning($"DEVSPANSECTOR '{s.gameObject.name}' category={s.category} " +
                                    $"W={SpanSector.WIDTH} H={SpanSector.HEIGHT} maxPage={SpanSector.MAXPAGE} " +
                                    $"page={s.page} itemCount={s.itemCount} " +
                                    $"active={s.gameObject.activeInHierarchy}");
                }
                catch (Exception e) { _log.LogWarning($"DEVSPANSECTOR: {e.Message}"); }
            }

            _log.LogWarning($"DEVSPANTILES count={tiles.Length}");
            foreach (var tl in tiles)
            {
                if (tl == null) continue;
                int x = -1, y = -1, page = -1, diff = -1;
                try { x = tl.x; y = tl.y; page = tl.page; diff = tl.difficulty; } catch { }

                string act;
                try
                {
                    act = $"nullify={Act(tl.objectiveNullify)} totem={Act(tl.objectiveTotem)} " +
                          $"reclaim={Act(tl.objectiveReclaim)}";
                }
                catch (Exception e) { act = "objectives=" + e.Message; }

                string inter = ""; try { inter = tl.interactable.ToString(); } catch { }
                string sector = ""; try { sector = tl.sector?.gameObject.name ?? ""; } catch { }

                string locA = "", locB = "", guidA = "", guidB = "";
                try { locA = SpanSector.GetLoc(x, y, page) ?? ""; } catch (Exception e) { locA = "!" + e.Message; }
                try { locB = SpanSector.GetLoc(page, x, y) ?? ""; } catch (Exception e) { locB = "!" + e.Message; }
                try { guidA = SpanSector.GetGUID(x, y, page) ?? ""; } catch (Exception e) { guidA = "!" + e.Message; }
                try { guidB = SpanSector.GetGUID(page, x, y) ?? ""; } catch (Exception e) { guidB = "!" + e.Message; }

                _log.LogWarning($"DEVSPANTILE page={page} x={x} y={y} diff={diff} " +
                                $"interactable={inter} {act} sector='{sector}' " +
                                $"loc(x,y,page)='{locA}' loc(page,x,y)='{locB}' " +
                                $"guid(x,y,page)='{guidA}' guid(page,x,y)='{guidB}'");
            }

            // What the panel currently holds for the selected tile - the title,
            // specifier and guid a boot would need. If this is empty, selecting a
            // tile is a required step before a map can be identified.
            foreach (var gmp in Resources.FindObjectsOfTypeAll<GalaxyMissionPanel>())
            {
                if (gmp == null) continue;
                try
                {
                    var d = gmp.gmd;
                    if (d == null)
                    {
                        _log.LogWarning($"DEVSPANGMP '{gmp.gameObject.name}' category={gmp.category} gmd=null");
                        continue;
                    }
                    _log.LogWarning($"DEVSPANGMP '{gmp.gameObject.name}' category={gmp.category} " +
                                    $"title='{d.missionTitle}' specifier='{d.specifier}' " +
                                    $"guid='{d.guid}' map={d.mapWidth}x{d.mapHeight}");
                }
                catch (Exception e) { _log.LogWarning($"DEVSPANGMP: {e.Message}"); }
            }
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD span:list: {e.Message}"); }
    }

    private static string Act(GameObject? go) => go == null ? "null" : (go.activeSelf ? "ON" : "off");

    /// <summary>Launch a SPAN Experiment by its planet guid, e.g.
    /// span:boot knucracker1. SPAN: experimental.
    ///
    /// With the SPAN screen open (span:open) it selects the planet like a
    /// click and boots from the specifier and guid the game fills into
    /// GalaxyMissionPanel.gmd. Without it, it boots directly with
    /// specifier = guid. IsEmbeddedCategory supplies the embedded flag either
    /// way (Boot hardcodes embedded=true, guid="" and CATEGORY.FARSITE).</summary>
    private void SpanBoot(string guid)
    {
        if (guid.Length == 0) { _log.LogWarning("DEVCMD span:boot: need a planet guid, e.g. knucracker1"); return; }
        try
        {
            SpanNetworkPlanet? planet = null;
            foreach (var p in UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>())
            {
                if (p == null) continue;
                string g = ""; try { g = p.planetGUID ?? ""; } catch { }
                if (string.Equals(g, guid, StringComparison.OrdinalIgnoreCase)) { planet = p; break; }
            }
            if (planet == null)
            {
                // DIRECT ROUTE: no SPAN screen, so boot with specifier = guid.
                // proven: span-guid-is-launch-specifier (docs/proven-requirements.json)
                // obj:dump reports the mission that actually loaded.
                bool emb;
                try { emb = GalaxyMissionPanel.IsEmbeddedCategory(GameSpace.CATEGORY.SPAN); } catch { emb = true; }
                _log.LogWarning($"DEVSPANBOOT guid='{guid}' route=DIRECT " +
                                $"specifier='{guid}' embedded={emb}");
                GameSpace.specifierToApply = guid;
                GameSpace.titleToApply = guid;
                GameSpace.guidToApply = guid;
                LoadingScreen.LoadGame(guid, emb, false, GameSpace.CATEGORY.SPAN, -1);
                _log.LogWarning($"DEVCMD span:boot: {guid} (direct)");
                return;
            }

            // Select it the way a click would, so the panel populates.
            Span? view = null;
            foreach (var sp in UnityEngine.Object.FindObjectsOfType<Span>())
            {
                if (sp == null) continue;
                if (sp.category == GameSpace.CATEGORY.SPAN) { view = sp; break; }
            }
            if (view == null) { _log.LogWarning("DEVCMD span:boot: no active SPAN view"); return; }
            try { view.SelectPlanet(planet); } catch (Exception e) { _log.LogWarning($"DEVCMD span:boot SelectPlanet: {e.Message}"); }
            try { view.SetMission(planet); } catch (Exception e) { _log.LogWarning($"DEVCMD span:boot SetMission: {e.Message}"); }

            var gmp = view.gmp;
            var d = gmp?.gmd;
            if (d == null)
            {
                _log.LogWarning($"DEVCMD span:boot: selecting '{guid}' did not populate a mission record");
                return;
            }

            bool embedded = true;
            try { embedded = GalaxyMissionPanel.IsEmbeddedCategory(GameSpace.CATEGORY.SPAN); } catch { }

            _log.LogWarning($"DEVSPANBOOT guid='{guid}' route=PANEL title='{d.missionTitle}' " +
                            $"specifier='{d.specifier}' gmdGuid='{d.guid}' " +
                            $"map={d.mapWidth}x{d.mapHeight} embedded={embedded}");

            GameSpace.specifierToApply = d.specifier ?? "";
            GameSpace.titleToApply = d.missionTitle ?? "";
            GameSpace.guidToApply = d.guid ?? "";
            LoadingScreen.LoadGame(d.specifier, embedded, false, GameSpace.CATEGORY.SPAN, -1);
            _log.LogWarning($"DEVCMD span:boot: {guid} ({d.missionTitle})");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD span:boot: {e.Message}"); }
    }

    /// <summary>Retarget a Farsite level-select planet at a SPAN map.
    ///
    ///     span:swap story5 knucracker1 [objectiveMask]
    ///
    /// Sets the fields that identify the mission behind a planet, because
    /// which one the launch path reads is exactly what this is testing:
    /// planetGUID, map_guid and map_title (plus the displayed title and the
    /// unlock flags), and map_objectives when the optional third argument is
    /// given. map_desc, map_width and map_height are not written.
    /// map_objectives is the objective bitmask the map draws its icons
    /// from - the randomizer already rebuilds that icon set in TrackerView, so
    /// this only has to make the underlying data right.
    ///
    /// Prints before and after so a swap that silently did nothing is visible
    /// rather than inferred from the launch failing later.</summary>
    private void SpanSwap(string arg)
    {
        var tok = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length < 2)
        {
            _log.LogWarning("DEVCMD span:swap: need <planetGuid> <spanGuid>, e.g. span:swap story5 knucracker1");
            return;
        }
        string from = tok[0], to = tok[1];
        try
        {
            SpanNetworkPlanet? target = null;
            foreach (var p in Resources.FindObjectsOfTypeAll<SpanNetworkPlanet>())
            {
                if (p == null) continue;
                string g = ""; try { g = p.planetGUID ?? ""; } catch { }
                if (string.Equals(g, from, StringComparison.OrdinalIgnoreCase)) { target = p; break; }
            }
            if (target == null) { _log.LogWarning($"DEVCMD span:swap: no planet '{from}' - open the map first (story:open)"); return; }

            string beforeTitle = "", beforeMapGuid = "";
            int beforeObj = -1;
            try { beforeTitle = target.map_title ?? ""; } catch { }
            try { beforeMapGuid = target.map_guid ?? ""; } catch { }
            try { beforeObj = target.map_objectives; } catch { }
            _log.LogWarning($"DEVSWAP before planet='{from}' mapGuid='{beforeMapGuid}' " +
                            $"title='{beforeTitle}' objectives={beforeObj}");

            try { target.planetGUID = to; } catch (Exception e) { _log.LogWarning($"  planetGUID: {e.Message}"); }
            try { target.map_guid = to; } catch (Exception e) { _log.LogWarning($"  map_guid: {e.Message}"); }
            try { target.map_title = to; } catch (Exception e) { _log.LogWarning($"  map_title: {e.Message}"); }
            try { if (target.title != null) target.title.text = to; } catch { }
            try { target.forceUnlocked = true; target.unlocked = true; target.unlockedSet = true; } catch { }
            // The objective bitmask: bit k = objective slot k (order as
            // MissionRules.ObjectiveTypes). It does not move the icons already
            // drawn (proven: span-icons-need-rebuild,
            // docs/proven-requirements.json); span:icons rebuilds those.
            if (tok.Length >= 3 && int.TryParse(tok[2], out var objMask))
            {
                try { target.map_objectives = (byte)objMask; }
                catch (Exception e) { _log.LogWarning($"  map_objectives: {e.Message}"); }
            }

            string afterTitle = "", afterMapGuid = "", afterPlanet = "";
            try { afterTitle = target.map_title ?? ""; } catch { }
            try { afterMapGuid = target.map_guid ?? ""; } catch { }
            try { afterPlanet = target.planetGUID ?? ""; } catch { }
            _log.LogWarning($"DEVSWAP after  planet='{afterPlanet}' mapGuid='{afterMapGuid}' " +
                            $"title='{afterTitle}'");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD span:swap: {e.Message}"); }
    }

    /// <summary>Spacing between objective icons, in the container's local units:
    /// the same value as TrackerView.GlyphSpacing, copied because this plugin
    /// must not depend on the randomizer.</summary>
    private const float GlyphSpacing = 0.55f;

    /// <summary>Rebuild a planet's objective icons to an arbitrary slot set.
    ///
    ///     span:icons knucracker1 0,1,2      Nullify, Totems, Reclaim
    ///
    /// Setting SpanNetworkPlanet.map_objectives does NOT do this: that byte is
    /// read when the map is built, so writing it afterwards leaves the icons
    /// already on screen untouched. The icons are real GameObjects and have to
    /// be reconfigured. proven: span-icons-need-rebuild
    /// (docs/proven-requirements.json)
    ///
    /// Mirrors TrackerView.ReconcileGlyphs in the randomizer.</summary>
    private void SpanIcons(string arg)
    {
        var tok = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length < 2)
        {
            _log.LogWarning("DEVCMD span:icons: need <planetGuid> <slots>, e.g. span:icons knucracker1 0,1,2");
            return;
        }
        var want = new System.Collections.Generic.List<int>();
        foreach (var s in tok[1].Split(','))
        {
            if (int.TryParse(s.Trim(), out var v) && v >= 0 && v < 6) want.Add(v);
        }
        if (want.Count == 0) { _log.LogWarning("DEVCMD span:icons: no valid slots"); return; }

        try
        {
            SpanNetworkPlanet? target = null;
            foreach (var p in Resources.FindObjectsOfTypeAll<SpanNetworkPlanet>())
            {
                if (p == null) continue;
                string g = ""; try { g = p.planetGUID ?? ""; } catch { }
                if (string.Equals(g, tok[0], StringComparison.OrdinalIgnoreCase)) { target = p; break; }
            }
            if (target == null) { _log.LogWarning($"DEVCMD span:icons: no planet '{tok[0]}'"); return; }

            Transform container;
            try { container = target.objectiveContainer; } catch { _log.LogWarning("DEVICONS: no objectiveContainer"); return; }
            if (container == null) { _log.LogWarning("DEVICONS: objectiveContainer is null"); return; }

            // includeInactive MUST be true - a locked planet has its whole
            // container deactivated, so an active-only walk finds nothing.
            var markers = container.GetComponentsInChildren<SpanNetworkPlanetObjective>(true);
            if (markers == null || markers.Length == 0) { _log.LogWarning("DEVICONS: no markers found"); return; }

            var live = new System.Collections.Generic.List<SpanNetworkPlanetObjective>();
            foreach (var m in markers) if (m != null) live.Add(m);
            int before = live.Count;

            for (int k = 0; k < want.Count; k++)
            {
                SpanNetworkPlanetObjective slot;
                if (k < live.Count) slot = live[k];
                else
                {
                    SpanNetworkPlanetObjective? made = null;
                    try
                    {
                        var go = UnityEngine.Object.Instantiate(live[0].gameObject, container, false);
                        go.name = "AddedGlyph";
                        made = go.GetComponent<SpanNetworkPlanetObjective>();
                        // Instantiate SHARES the material - clone it or a later
                        // recolour of one icon repaints all of them.
                        try { var mr = go.GetComponent<MeshRenderer>(); mr.material = new Material(mr.material); } catch { }
                    }
                    catch (Exception e) { _log.LogWarning($"DEVICONS clone: {e.Message}"); }
                    if (made == null) break;
                    slot = made; live.Add(made);
                }
                try { if (!slot.gameObject.activeSelf) slot.gameObject.SetActive(true); } catch { }
                try { slot.objective = want[k]; } catch (Exception e) { _log.LogWarning($"DEVICONS objective: {e.Message}"); }
                try { slot.transform.localPosition = new Vector3(GlyphSpacing * k, 0f, 0f); } catch { }
            }
            // Surplus markers are HIDDEN, never destroyed - they are the game's.
            for (int k = want.Count; k < live.Count; k++)
            {
                try { live[k].gameObject.SetActive(false); } catch { }
            }

            _log.LogWarning($"DEVICONS planet='{tok[0]}' markers {before} -> {live.Count}, " +
                            $"showing [{string.Join(",", want)}]");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD span:icons: {e.Message}"); }
    }

    /// <summary>Select a level-select planet and launch it, the way a click
    /// would - so a swapped planet is tested through the REAL path rather than
    /// through span:boot, which bypasses the map entirely.
    ///
    /// Reports the panel's category and the mission record it produced before
    /// launching, because those are what decide whether a SPAN map loads at all
    /// and which save folder it lands in.</summary>
    private void SpanPlay(string guid)
    {
        if (guid.Length == 0) { _log.LogWarning("DEVCMD span:play: need a planet guid"); return; }
        try
        {
            SpanNetworkPlanet? target = null;
            foreach (var p in UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>())
            {
                if (p == null) continue;
                string g = ""; try { g = p.planetGUID ?? ""; } catch { }
                if (string.Equals(g, guid, StringComparison.OrdinalIgnoreCase)) { target = p; break; }
            }
            if (target == null) { _log.LogWarning($"DEVCMD span:play: no planet '{guid}'"); return; }

            var view = target.span;
            if (view == null) { _log.LogWarning("DEVCMD span:play: planet has no Span view"); return; }
            try { view.SelectPlanet(target); } catch (Exception e) { _log.LogWarning($"  SelectPlanet: {e.Message}"); }
            try { view.SetMission(target); } catch (Exception e) { _log.LogWarning($"  SetMission: {e.Message}"); }

            var gmp = view.gmp;
            var d = gmp?.gmd;
            _log.LogWarning($"DEVPLAY planet='{guid}' panelCategory={(gmp == null ? "?" : gmp.category.ToString())} " +
                            $"gmd={(d == null ? "null" : $"title='{d.missionTitle}' specifier='{d.specifier}' guid='{d.guid}'")}");
            if (gmp == null) return;
            try { gmp.OnPlay(); _log.LogWarning("DEVPLAY: OnPlay invoked"); }
            catch (Exception e) { _log.LogWarning($"DEVPLAY OnPlay: {e.Message}"); }
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD span:play: {e.Message}"); }
    }

    /// <summary>Force an autosave, and say whether autosave is even on: calls
    /// GameSpace.AutoSave() directly and logs GameSettings.noAutoSave, so a save
    /// test depends on neither the autosave interval nor the setting.</summary>
    private void SaveAuto()
    {
        var gs = GameSpace.instance;
        if (gs == null) { _log.LogWarning("DEVSAVE: no GameSpace - boot a mission first"); return; }
        bool off = false;
        try { off = GameSettings.noAutoSave; } catch { }
        string spec = ""; try { spec = GameSpace.specifierToApply ?? ""; } catch { }
        _log.LogWarning($"DEVSAVE mission='{spec}' noAutoSave={off} - calling AutoSave()");
        try { gs.AutoSave(); _log.LogWarning("DEVSAVE: AutoSave() returned"); }
        catch (Exception e) { _log.LogWarning($"DEVSAVE: {e.Message}"); }
    }

    /// <summary>Pan the level-select camera so a named planet sits at the middle
    /// of the view: "span:goto story20". What a player does by dragging, done
    /// precisely; it ignores any drag clamp.</summary>
    private void SpanGoto(string guid)
    {
        if (guid.Length == 0) { _log.LogWarning("DEVCMD span:goto: need a planet guid, e.g. story20"); return; }
        try
        {
            SpanNetworkPlanet? target = null;
            foreach (var p in UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>())
            {
                if (p == null) continue;
                string g = ""; try { g = p.planetGUID ?? ""; } catch { }
                if (string.Equals(g, guid, StringComparison.OrdinalIgnoreCase)) { target = p; break; }
            }
            if (target == null) { _log.LogWarning($"DEVCMD span:goto: no planet '{guid}'"); return; }

            // Move the CAMERA, not a UI container: the Farsite view is panned by
            // Span (panMouseDown / mainCamera). Whether SpanMissionNetwork's
            // drag clamps apply to this screen is not settled; planets:dump
            // reports them (DEVSPANNET).
            var cam = Camera.main;
            if (cam == null) { _log.LogWarning("DEVCMD span:goto: no main camera"); return; }

            var tw = target.transform.position;
            // The world point currently at the centre of the view: cast the
            // camera's centre ray onto the plane the planets sit on.
            var ray = cam.ScreenPointToRay(new Vector3(Screen.width / 2f, Screen.height / 2f, 0f));
            float denom = ray.direction.y;
            if (Mathf.Abs(denom) < 0.0001f) { _log.LogWarning("DEVCMD span:goto: camera is not looking at the plane"); return; }
            float t = (tw.y - ray.origin.y) / denom;
            var centre = ray.origin + ray.direction * t;

            var before = cam.transform.position;
            var delta = new Vector3(tw.x - centre.x, 0f, tw.z - centre.z);
            cam.transform.position = before + delta;
            _log.LogWarning($"DEVCMD span:goto {guid}: centre was ({centre.x:0.0},{centre.z:0.0}), " +
                            $"planet at ({tw.x:0.0},{tw.z:0.0}); camera moved by ({delta.x:0.0},{delta.z:0.0})");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD span:goto: {e.Message}"); }
    }

    /// <summary>Every planet on the level select, with its unlock state.
    ///
    /// The question this answers: a mission that exists and boots fine can still
    /// be absent or locked on the map, and no other view shows that. Reports the
    /// planet's own title rather than any list we maintain, so a title we got
    /// wrong shows up as a mismatch rather than agreeing with itself.</summary>
    private void PlanetsDump()
    {
        try
        {
            var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
            if (planets == null || planets.Length == 0)
            {
                _log.LogWarning("DEVCMD planets:dump: no planets - open the level select first (story:open)");
                return;
            }
            _log.LogWarning($"DEVPLANETS count={planets.Length}");

            try
            {
                // Lines are SpanNetworkPlanetLine children of each planet's
                // lineContainer, drawn in LOCAL space (SpanNetworkPlanet.lines
                // reads empty). Counting them shows a missing link.
                // proven: ever-after-parked-off-map (docs/proven-requirements.json)
                var ls = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanetLine>();
                _log.LogWarning($"DEVLINES count={(ls == null ? 0 : ls.Length)}");
                if (ls != null)
                    foreach (var l in ls)
                    {
                        if (l == null) continue;
                        string parent = "";
                        try { parent = l.transform.parent?.name ?? ""; } catch { }
                        string gp = "";
                        try { gp = l.transform.parent?.parent?.name ?? ""; } catch { }
                        var lr = l.lineRenderer;
                        if (lr == null) { _log.LogWarning($"DEVLINE parent={gp}/{parent} noRenderer"); continue; }
                        var a = lr.GetPosition(0);
                        var b = lr.GetPosition(lr.positionCount - 1);
                        _log.LogWarning($"DEVLINE parent={gp}/{parent} n={lr.positionCount} " +
                                        $"space={(lr.useWorldSpace ? "world" : "local")} " +
                                        $"({a.x:0.0},{a.y:0.0},{a.z:0.0})->({b.x:0.0},{b.y:0.0},{b.z:0.0})");
                    }
            }
            catch (Exception e) { _log.LogWarning($"DEVLINES: {e.Message}"); }

            // SpanMissionNetwork carries drag clamps (min/maxDrag). Report them,
            // so whether they bound this screen can be checked.
            try
            {
                // FindObjectsOfTypeAll: FindObjectsOfType returned nothing here,
                // and an inactive or not-yet-enabled container still carries the
                // clamp values we need.
                foreach (var n in Resources.FindObjectsOfTypeAll<SpanMissionNetwork>())
                {
                    if (n == null) continue;
                    var lp = n.transform.localPosition;
                    _log.LogWarning($"DEVSPANNET '{n.gameObject.name}' localPos=({lp.x:0.0},{lp.y:0.0},{lp.z:0.0}) " +
                                    $"dragX={n.minDragX:0.0}..{n.maxDragX:0.0} dragY={n.minDragY:0.0}..{n.maxDragY:0.0}");
                }
            }
            catch (Exception e) { _log.LogWarning($"DEVSPANNET: {e.Message}"); }
            foreach (var p in planets)
            {
                if (p == null) continue;
                string title = "";
                try { if (p.title != null) title = (p.title.text ?? "").Trim(); } catch { }
                if (title.Length == 0) { try { title = (p.map_title ?? "").Trim(); } catch { } }
                string guid = ""; try { guid = p.planetGUID ?? ""; } catch { }
                bool unlocked = false; try { unlocked = p.unlocked; } catch { }
                bool forced = false; try { forced = p.forceUnlocked; } catch { }
                bool set = false; try { set = p.unlockedSet; } catch { }
                int links = 0; string linkTo = "";
                try
                {
                    var cg = p.connectedPlanetGUIDS;
                    if (cg != null)
                    {
                        links = cg.Length;
                        var parts = new System.Collections.Generic.List<string>();
                        for (int i = 0; i < cg.Length; i++) parts.Add(cg[i] ?? "");
                        linkTo = string.Join(",", parts);
                    }
                }
                catch { }
                bool active = false; try { active = p.gameObject.activeInHierarchy; } catch { }
                // World AND screen position: "active and unlocked" does not mean
                // visible, and a planet parked outside the framed view looks
                // exactly like a missing one.
                var wp = Vector3.zero; try { wp = p.transform.position; } catch { }
                var lpos = Vector3.zero; try { lpos = p.transform.localPosition; } catch { }
                var sp = Vector3.zero; bool onScreen = false;
                try
                {
                    var cam = Camera.main;
                    if (cam != null)
                    {
                        sp = cam.WorldToScreenPoint(wp);
                        onScreen = sp.z > 0f && sp.x >= 0f && sp.x <= Screen.width && sp.y >= 0f && sp.y <= Screen.height;
                    }
                }
                catch { }
                _log.LogWarning($"DEVPLANET '{title}' guid={guid} unlocked={unlocked} forceUnlocked={forced} " +
                                $"unlockedSet={set} links={links}->[{linkTo}] active={active} " +
                                $"world=({wp.x:0},{wp.y:0},{wp.z:0}) local=({lpos.x:0.0},{lpos.y:0.0},{lpos.z:0.0}) " +
                                $"screen=({sp.x:0},{sp.y:0}) onScreen={onScreen}");
            }
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD planets:dump: {e.Message}"); }
    }

    /// <summary>In-engine capture. Desktop screenshots only grab a crop when the
    /// game renders above the reported desktop resolution, and they miss the
    /// overlay layer entirely.</summary>
    private void Shot(string path)
    {
        if (path.Length == 0) { _log.LogWarning("DEVCMD shot: need a path"); return; }
        try
        {
            ScreenCapture.CaptureScreenshot(path);
            _log.LogInfo($"DEVCMD shot: {path}");
        }
        catch (Exception e) { _log.LogWarning($"DEVCMD shot: {e.Message}"); }
    }

    /// <summary>"set:instantbuild=off": the five toggles and the overlay with no
    /// keyboard (GameSpeed has no set: form).</summary>
    private void Set(string arg)
    {
        var kv = arg.Split('=');
        if (kv.Length != 2) { _log.LogWarning("DEVCMD set: expected <cheat>=on|off"); return; }
        bool on = kv[1].Trim().ToLowerInvariant() != "off";
        switch (kv[0].Trim().ToLowerInvariant())
        {
            case "instantbuild": DevConfig.InstantBuild.Value = on; break;
            case "allbuildings": DevConfig.AllBuildings.Value = on; break;
            case "infiniteresources": DevConfig.InfiniteResources.Value = on; break;
            case "indestructible": DevConfig.Indestructible.Value = on; break;
            case "freezecreeper": DevConfig.FreezeCreeper.Value = on; break;
            case "overlay": DevConfig.ShowOverlay.Value = on; break;
            default: _log.LogWarning($"DEVCMD set: unknown cheat '{kv[0]}'"); return;
        }
        _log.LogInfo($"DEVCMD set: {kv[0]}={(on ? "on" : "off")}");
    }
}
