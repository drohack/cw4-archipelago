using System;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;

namespace CW4Archipelago.Appliers;

/// <summary>
/// File-command channel for hands-free testing: harnesses write
/// BepInEx/cw4ap-commands.txt, results go to LogOutput.log. Runs on the main
/// thread, called from DebugTick.SafeTick (Plugin.cs), this plugin's own Update.
///
/// Live whenever this plugin is installed - there is no config gate, so a
/// silent channel means the DLL is missing. Command list: docs/developing.md
/// "The debug plugin's command channel".
/// </summary>
public sealed class DebugChannel
{
    public static string FilePath => System.IO.Path.Combine(Paths.GameRootPath, "BepInEx", "cw4ap-commands.txt");

    private DateTime _lastWrite = DateTime.MinValue;
    private int _pollCountdown;

    /// <summary>While true, the sim is force-unpaused every frame ("sim:hold").
    /// Unpausing once is not enough: story messages re-pause the game. See
    /// docs/in-game-testing.md "6. Placing a base is not starting the
    /// mission".</summary>
    public static bool HoldRunning;

    private void HoldSim()
    {
        if (!HoldRunning) return;
        var gs = GameSpace.instance;
        if (gs == null || GameSpace.editMode) return;
        try
        {
            if (!gs.paused) return;
            var owners = new System.Collections.Generic.List<string>();
            foreach (var o in gs.pauseOwner) owners.Add(o);
            foreach (var o in owners) gs.Pause(o, false);
        }
        catch { }
    }

    public void Tick()
    {
        HoldSim();
        KeyWatch();
        if (--_pollCountdown > 0)
            return;
        _pollCountdown = 30;
        Poll();
    }

    private void Poll()
    {
        var path = FilePath;
        if (!System.IO.File.Exists(path))
            return;
        System.DateTime stamp;
        try { stamp = System.IO.File.GetLastWriteTimeUtc(path); }
        catch { return; }                       // being written right now
        if (stamp == _lastWrite)
            return;

        // READ FIRST, MARK SECOND, and share the handle. A read that loses the
        // race with a harness write must leave _lastWrite alone, or the file
        // is marked as seen and its commands never run. Sharing the handle
        // lets the harness keep writing.
        string[] lines;
        try
        {
            using var fs = new System.IO.FileStream(
                path, System.IO.FileMode.Open, System.IO.FileAccess.Read,
                System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete);
            using var sr = new System.IO.StreamReader(fs);
            var all = sr.ReadToEnd();
            lines = all.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        }
        catch (System.IO.IOException)
        {
            // Leave _lastWrite alone so the next poll (30 frames on) tries again.
            return;
        }
        _lastWrite = stamp;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#"))
                continue;
            try { Handle(line); }
            catch (Exception e) { ModCore.Log.LogWarning($"debug '{line}' failed: {e.Message}"); }
        }
    }

    private void Handle(string line)
    {
        var lower = line.ToLowerInvariant();

        if (lower == "connect") { ModCore.Connect(); return; }
        if (lower == "disconnect") { ModCore.Client.Disconnect(); return; }
        if (lower == "dump") { Dump(); return; }

        if (lower.StartsWith("item:"))
        {
            // Local fake-receive to exercise appliers without a server.
            var name = line.Substring(5).Trim();
            ModCore.Client.State.ReceiveItem(name);
            ModCore.Log.LogInfo($"DEBUG fake item: {name}");
            return;
        }
        if (lower.StartsWith("check:"))
        {
            var loc = line.Substring(6).Trim();
            var connected = ModCore.Client.Connected;
            var was = ModCore.Client.State.MarkChecked(loc, connected);
            if (was)
                ModCore.Client.SendChecks(new[] { loc });
            // Report WHICH of the three outcomes happened, so a harness
            // asserting on the queue can tell "already checked, nothing
            // queued" from "queued".
            var outcome = !was ? "already checked, nothing queued"
                        : connected ? "sent" : "queued";
            ModCore.Log.LogInfo($"DEBUG check: {loc} ({outcome})");
            return;
        }
        if (lower == "minimap:dump") { MinimapDump(); return; }
        if (lower == "hud:dump") { HudDump(); return; }
        if (lower == "menu:dump") { MenuDump(); return; }
        if (lower.StartsWith("shot:")) { Shot(line.Substring(5).Trim()); return; }
        if (lower.StartsWith("say:")) { ModCore.Client.Say(line.Substring(4).Trim()); return; }
        if (lower.StartsWith("showall:"))
        {
            // Sets ShowAll and re-renders the history, as the in-box button does
            // (without relabelling the button).
            bool on = line.Substring(8).Trim() == "on";
            ApMessageBox.ShowAll = on;
            ModHooks.MessageBox?.Rerender();
            ModCore.Log.LogInfo($"MSGBOX SHOWALL={(on ? 1 : 0)} (debug)");
            return;
        }
        if (lower == "canvas:dump") { CanvasDump(); return; }
        if (lower == "ui:input") { InputDump(); return; }
        if (lower.StartsWith("grant:")) { Grant(line.Substring(6).Trim()); return; }
        if (lower == "items:clear")
        {
            // Wall-testing needs item sets that SHRINK - "mortar + nullifier +
            // terp" is not "the previous set plus terp". item: only ever adds,
            // so without this every candidate run meant restarting the game.
            var st = ModCore.Client.State;
            int had = st.ReceivedItems.Count;
            st.ApplyReceivedItems(new string[0]);
            ModCore.Log.LogInfo($"DEBUG items:clear - dropped {had} received item(s)");
            return;
        }
        if (lower.StartsWith("ui:keys")) { _keyWatch = line.Substring(7).Trim() != "off"; 
            ModCore.Log.LogInfo($"KEYWATCH: {(_keyWatch ? "on" : "off")}"); return; }
        if (lower.StartsWith("msgbox:fill"))
        {
            // Fill the log with synthetic lines, so a test can exercise a FULL
            // box: how long the layout takes to settle scales with how much
            // text there is, which a short fixture cannot show.
            var arg = line.Substring(11).Trim();
            if (!int.TryParse(arg, out var count) || count <= 0) count = 150;
            for (int i = 0; i < count; i++)
            {
                ModCore.AppendLine(new System.Collections.Generic.List<CW4Archipelago.Appliers.MsgSpan>
                {
                    new CW4Archipelago.Appliers.MsgSpan(
                        $"FILL {i + 1:000}: a synthetic log line long enough to wrap and measure",
                        "FFFFFF"),
                });
            }
            ModHooks.MessageBox?.Rerender();
            ModCore.Log.LogInfo($"MSGBOX FILL: added {count} line(s), history={ModCore.MessageHistory.Count}");
            return;
        }
        if (lower == "msgbox:dump")
        {
            var box = ModHooks.MessageBox;
            if (box == null) { ModCore.Log.LogWarning("MSGBOX DUMP: no message box"); return; }
            ModCore.Log.LogInfo(
                $"MSGBOX DUMP: history={ModCore.MessageHistory.Count} " +
                $"rendered={ModHooks.RenderedLines(box)} scroll={ModHooks.ScrollPosition(box):0.000} " +
                $"autoScroll={ModHooks.AutoScroll(box)}");
            return;
        }
        if (lower.StartsWith("boot:")) { Boot(line.Substring(5).Trim()); return; }
        if (lower.StartsWith("objective:")) { AcquireObjective(line.Substring(10).Trim()); return; }
        if (lower == "win") { Win(); return; }
        if (lower == "ada:close") { CloseAda(); return; }
        if (lower == "tracker:dump") { TrackerDump(); return; }
        if (lower.StartsWith("glyphs:dump")) { GlyphDump(line.Substring(11).Trim()); return; }
        if (lower.StartsWith("fake:dump")) { FakeDump(line.Substring(9).Trim()); return; }
        if (lower == "diag:span") { SpanDiag(); return; }
        if (lower.StartsWith("diag:refresh")) { DiagRefresh(line.Substring(12).Trim()); return; }
        if (lower.StartsWith("diag:watch"))
        {
            var arg = line.Substring(10).Trim();
            int secs = int.TryParse(arg, out var v) ? v : 10;
            ModHooks.WatchFrames = secs * 60;
            ModCore.Log.LogInfo($"DEBUG diag:watch: armed for ~{secs}s");
            return;
        }
        if (lower == "totem:complete") { TotemComplete(); return; }
        if (lower == "cache:destroy") { CacheDestroy(); return; }
        if (lower == "units") { UnitsDump(); return; }
        if (lower == "story:open") { StoryOpen(); return; }
        if (lower.StartsWith("clickplanet:")) { ClickPlanet(line.Substring(12).Trim()); return; }
        if (lower.StartsWith("loadsave:")) { LoadSave(line.Substring(9).Trim()); return; }
        if (lower == "obj:dump") { ObjDump(); return; }
        if (lower == "null:dump") { NullDump(); return; }
        if (lower == "inst:dump") { InstanceDump(); return; }
        if (lower.StartsWith("toast:")) { ModCore.EnqueueToast(line.Substring(6).Trim()); return; }
        if (lower.StartsWith("limit:")) { LimitDump(line.Substring(6).Trim()); return; }
        if (lower == "ern:status") { ErnStatus(); return; }
        if (lower.StartsWith("finale:")) { Finale(line.Substring(7).Trim()); return; }
        if (lower == "perf")
        {
            ModCore.Log.LogInfo(
                $"DEBUG PERF: tracker recolours={ModHooks.Recolours} " +
                $"totemPokes={ModHooks.TotemPokes} cachePokes={ModHooks.CachePokes} " +
                $"totemSetCalls={ModHooks.TotemSetCalls}");
            return;
        }
        if (lower.StartsWith("loc:add ")) { LocAdd(line.Substring(8).Trim()); return; }
        if (lower.StartsWith("gatecheck:")) { GateCheck(line.Substring(10).Trim()); return; }

        if (lower.StartsWith("trap:")) { Trap(line.Substring(5).Trim()); return; }
        if (lower.StartsWith("sim:")) { Sim(line.Substring(4).Trim()); return; }
        if (lower.StartsWith("spawnat:")) { SpawnAt(line.Substring(8).Trim()); return; }
        if (lower.StartsWith("measure:ware")) { MeasureProbe.TimeWares(
            int.TryParse(line.Substring(12).Trim(), out var mw) ? mw : 1800); return; }
        if (lower.StartsWith("spawn:")) { Spawn(line.Substring(6).Trim()); return; }
        // --- ERN port upgrades, in-loop measurements, UI probes, boons ---
        if (lower == "ern:dump") { UpgradeProbe.Dump(); return; }
        if (lower == "ern:erns") { UpgradeProbe.Erns(); return; }
        if (lower == "ern:stats") { UpgradeProbe.Stats(); return; }
        if (lower == "ern:ui") { UpgradeProbe.Ui(); return; }
        if (lower.StartsWith("ern:cap"))
        {
            var a = line.Substring(7).Trim();
            if (a.Length == 0 || a == "off")
            {
                ModHooks.CeilingOverride = null;
                ModCore.Log.LogInfo("ERN cap: override cleared, using the player's configured ceilings");
            }
            else if (float.TryParse(a, System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture, out var cv))
            {
                ModHooks.CeilingOverride = cv;
                ModCore.Log.LogInfo($"ERN cap: override set to {cv:0.###}");
            }
            else ModCore.Log.LogWarning($"ERN cap: cannot parse '{a}'");
            return;
        }

        if (lower == "ern:resources") { UpgradeProbe.Resources(); return; }
        if (lower == "ware:ids") { WareIds(); return; }

        if (lower.StartsWith("measure:move")) { MeasureProbe.TimeMove(
            float.TryParse(line.Substring(12).Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var mv) ? mv : 10f); return; }
        if (lower.StartsWith("measure:build")) { MeasureProbe.TimeBuild(line.Substring(13).Trim()); return; }
        if (lower.StartsWith("measure:energy")) { MeasureProbe.TimeEnergy(
            int.TryParse(line.Substring(14).Trim(), out var mt) ? mt : 900); return; }
        if (lower.StartsWith("ern:dumpall")) { UpgradeProbe.DumpAll(line.Substring(11).Trim()); return; }
        if (lower == "ern:free") { UpgradeProbe.FreeErns(); return; }
        if (lower == "ada:clear") { UpgradeProbe.ClearAda(); return; }
        if (lower.StartsWith("ui:text")) { UpgradeProbe.UiText(line.Substring(7).Trim()); return; }
        if (lower.StartsWith("ui:hide ")) { UpgradeProbe.UiHide(line.Substring(8).Trim()); return; }
        if (lower.StartsWith("upgrade:units")) { UpgradeProbe.Units(line.Substring(13).Trim()); return; }
        if (lower.StartsWith("ern:assign "))
        {
            if (int.TryParse(line.Substring(11).Trim(), out var ai)) UpgradeProbe.Assign(ai);
            else ModCore.Log.LogWarning("DEBUG usage: ern:assign <upgrade index 0-5>");
            return;
        }
        if (lower.StartsWith("ern:release "))
        {
            if (int.TryParse(line.Substring(12).Trim(), out var ri)) UpgradeProbe.Release(ri);
            else ModCore.Log.LogWarning("DEBUG usage: ern:release <upgrade index 0-5>");
            return;
        }
        if (lower == "boon:ammo") { BoonEffects.Resupply(); return; }
        if (lower == "boon:shield") { BoonEffects.Shield(); return; }
        if (lower.StartsWith("boon:cache"))
        {
            var t = line.Substring(10).Trim().Split(
                new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var which = t.Length > 0 ? t[0].ToLowerInvariant() : "bluite";
            int amt = t.Length > 1 && int.TryParse(t[1], out var ca) ? ca : 0;
            // "create" selects CreateProducedWares over SetProducedWares,
            // so a run can measure which write the sim honours.
            bool create = t.Length > 2 && t[2] == "create";
            // "all" is the player's item, exactly as a received one fires it.
            if (which == "all") BoonEffects.ResourceCache();
            else DebugTraps.CacheOne(which, amt, create);
            return;
        }
        // Starts a surge WITHOUT going through the received-items path, so the
        // effect can be tested apart from its dispatch (TrapApplier.FireBoon).
        if (lower.StartsWith("boon:surge"))
        {
            var a = line.Substring(10).Trim();
            if (int.TryParse(a, out var si) && CW4Archipelago.Core.ErnUpgradeRules.IsValidIndex(si))
                ErnUpgrades.StartSurge(si);
            else
                ModCore.Log.LogWarning(
                    $"boon:surge needs an upgrade index 0-{CW4Archipelago.Core.ErnUpgradeRules.UpgradeNames.Length - 1}"
                    + $" (got '{a}')");
            return;
        }
        if (lower.StartsWith("boon:energy"))
        {
            float.TryParse(line.Substring(11).Trim(), out var frac);
            BoonEffects.EnergyCache(frac);
            return;
        }

        if (lower == "resources:dump") { ResourceDump(); return; }
        if (lower == "resources:zonetest") { ZoneTest(); return; }
        if (lower == "pane:dump") { PaneDump(); return; }
        if (lower == "totems:dump") { TotemDump(); return; }
        if (lower == "counts:dump") { CountsDump(); return; }

        ModCore.Log.LogWarning($"DEBUG unknown command: {line}");
    }

    private static void Boot(string specifier)
    {
        if (!MissionGate.Allowed(specifier))
        {
            ModCore.Log.LogInfo($"DEBUG boot BLOCKED: '{specifier}' locked");
            return;
        }
        GameSpace.specifierToApply = specifier;
        GameSpace.titleToApply = specifier;
        GameSpace.guidToApply = "";
        LoadingScreen.LoadGame(specifier, true, false, GameSpace.CATEGORY.FARSITE, -1);
        ModCore.Log.LogInfo($"DEBUG boot: {specifier}");
    }

    private static void AcquireObjective(string arg)
    {
        if (!int.TryParse(arg, out var idx)) return;
        var w = GameSpace.instance?.world;
        if (w == null) { ModCore.Log.LogWarning("objective: no world"); return; }
        w.AcquireMissionObjective(idx, true);
        ModCore.Log.LogInfo($"DEBUG objective {idx} acquired");
    }

    private static void Win()
    {
        var w = GameSpace.instance?.world;
        if (w?.missionObjectives == null) { ModCore.Log.LogWarning("win: no world"); return; }
        for (int i = 0; i < w.missionObjectives.Length; i++)
            w.AcquireMissionObjective(i, true);
        ModCore.Log.LogInfo("DEBUG win: all objectives acquired");
    }

    private static void CloseAda()
    {
        var logs = UnityEngine.Resources.FindObjectsOfTypeAll<ADAMessageLog>();
        if (logs == null) return;
        foreach (var lg in logs)
            if (GameUtil.IsAlive(lg))
            {
                try { lg.Close(); ModCore.Log.LogInfo("DEBUG ada closed"); }
                catch { }
            }
    }

    private static void TrackerDump()
    {
        var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
        int count = planets == null ? 0 : planets.Length;
        ModCore.Log.LogInfo($"TRACKER: {count} planets found");
        if (planets == null) return;
        var state = ModCore.Client.State;
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p)) continue;
            var title = TrackerView.TitleOf(p);
            var mission = TrackerView.MissionByTitle(title);
            if (mission == 0) continue;
            var st = CW4Archipelago.Core.TrackerRules.MissionStatus(state, mission);
            ModCore.Log.LogInfo($"TRACKER: {CW4Archipelago.Core.MissionRules.Specifier(mission)} '{title}' status={st}");
        }
    }

    /// <summary>Complete one live totem through Totem.set_totemComplete, the
    /// setter TotemCompletePatch hooks, so the real event path and the safety
    /// poll both see it - which makes a double-send observable. Not a capture:
    /// synthetic mouse input does not reach CW4's UI.</summary>
    private static void TotemComplete()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("totem:complete: no game space"); return; }
        try
        {
            foreach (var t in gs.totems)
            {
                if (t == null) continue;
                bool done;
                try { done = t.totemComplete; } catch { continue; }
                if (done) continue;
                t.totemComplete = true;
                ModCore.Log.LogInfo("DEBUG totem:complete: one totem completed");
                return;
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"totem:complete failed: {e.Message}"); }
        ModCore.Log.LogInfo("DEBUG totem:complete: no incomplete totem left");
    }

    /// <summary>Who is repainting the mission map, and how often: the repaint
    /// counters plus each planet's live sphere/locked/objective state. See
    /// docs/developing.md "The flashing planet: one hook was not enough".</summary>
    private static void SpanDiag()
    {
        ModCore.Log.LogInfo(
            $"DIAG SPAN: refreshes={ModHooks.Refreshes} unlockedSets={ModHooks.UnlockedSets} " +
            $"paints={ModHooks.PaintCalls} visualFixes={ModHooks.VisualFixes} " +
            $"frame={UnityEngine.Time.frameCount}");
        var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
        if (planets == null) return;
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p)) continue;
            var title = TrackerView.TitleOf(p);
            var mission = TrackerView.MissionByTitle(title);
            if (mission == 0) continue;
            bool want = CW4Archipelago.Core.MissionRules.IsUnlocked(ModCore.Client.State, mission);
            string sphere = "?", locked = "?", objs = "?";
            try { sphere = p.planet == null ? "null" : (p.planet.gameObject.activeSelf ? "ON" : "off"); } catch { }
            try { locked = p.lockedPlanet == null ? "null" : (p.lockedPlanet.gameObject.activeSelf ? "ON" : "off"); } catch { }
            try { objs = p.objectiveContainer == null ? "null" : (p.objectiveContainer.gameObject.activeSelf ? "ON" : "off"); } catch { }
            bool fu = false, un = false;
            try { fu = p.forceUnlocked; } catch { }
            try { un = p.unlocked; } catch { }
            ModCore.Log.LogInfo(
                $"DIAG SPAN: story{mission} '{title}' wantUnlocked={want} forceUnlocked={fu} unlocked={un} " +
                $"sphere={sphere} lockedQ={locked} objectives={objs}");
        }
    }

    /// <summary>Destroy one live info cache with DestroyUnit, which is what a
    /// pickup does (proven: cache-pickup-is-destroyunit
    /// (docs/proven-requirements.json)): mustCollect loses its member, so the
    /// check follows, and CacheDestroyedPatch fires (cachePokes in "perf"). Not a
    /// full pickup - it skips the cache's message; tools/cache_autotest.sh
    /// drives a real one.</summary>
    private static void CacheDestroy()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("cache:destroy: no game space"); return; }
        try
        {
            foreach (var u in gs.mustCollect)
            {
                if (u == null) continue;
                InfoCache? cache = null;
                try { cache = u.GetComponent<InfoCache>(); } catch { }
                if (cache == null) continue;
                cache.DestroyUnit(true);
                ModCore.Log.LogInfo("DEBUG cache:destroy: one cache destroyed");
                return;
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"cache:destroy failed: {e.Message}"); }
        ModCore.Log.LogInfo("DEBUG cache:destroy: no collectable cache left");
    }

    /// <summary>Call the game's own Refresh on one planet and report its
    /// objective child count either side. Refresh appends markers (proven:
    /// planet-refresh-appends-markers (docs/proven-requirements.json)), so this
    /// ADDS markers as a side effect - a measurement, not something to leave
    /// running.</summary>
    private static void DiagRefresh(string title)
    {
        var planet = PlanetByTitle(title);
        if (planet == null) { ModCore.Log.LogWarning($"diag:refresh: no planet '{title}'"); return; }
        try
        {
            var container = planet.objectiveContainer;
            int before = container == null ? -1 : container.childCount;
            planet.Refresh();
            int after = container == null ? -1 : container.childCount;
            ModCore.Log.LogInfo($"DIAG REFRESH: '{title}' objective children {before} -> {after}");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"diag:refresh failed: {e.Message}"); }
    }

    private static SpanNetworkPlanet? PlanetByTitle(string title)
    {
        var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
        if (planets == null) return null;
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p)) continue;
            if (TrackerView.TitleOf(p).Equals(title, StringComparison.OrdinalIgnoreCase))
                return p;
        }
        return null;
    }

    /// <summary>Report the ACTUAL colour written onto each objective glyph, read
    /// back off the material, so the tracker colouring can be asserted from the
    /// log instead of a screenshot.
    ///
    /// Optional argument filters by planet title, e.g. "glyphs:dump Ever After".</summary>
    private static void GlyphDump(string filter)
    {
        var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
        if (planets == null) { ModCore.Log.LogInfo("DEBUG GLYPHS: no planets"); return; }
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p)) continue;
            var title = TrackerView.TitleOf(p);
            if (filter.Length > 0 && !title.Equals(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            var mission = TrackerView.MissionByTitle(title);
            if (mission == 0) continue;
            Transform container;
            try { container = p.objectiveContainer; } catch { continue; }
            if (container == null) continue;
            var markers = container.GetComponentsInChildren<SpanNetworkPlanetObjective>(true);
            if (markers == null) continue;
            foreach (var m in markers)
            {
                if (!GameUtil.IsAlive(m)) continue;
                int obj;
                try { obj = m.objective; } catch { continue; }
                string col = "?";
                try { col = NameColor(m.GetComponent<MeshRenderer>().material.GetColor("_color")); }
                catch { }
                // Everything needed to tell a HIDDEN marker from an ABSENT one,
                // and to recover the layout: these are world-space quads with
                // hand-set positions, not a Unity layout component.
                string name = "?", act = "?", pos = "?", scale = "?", mat = "?", tex = "?";
                try { name = m.gameObject.name; } catch { }
                try { act = m.gameObject.activeSelf ? "ON" : "off"; } catch { }
                try
                {
                    var lp = m.transform.localPosition;
                    pos = $"({lp.x:0.###},{lp.y:0.###},{lp.z:0.###})";
                }
                catch { }
                try
                {
                    var ls = m.transform.localScale;
                    scale = $"({ls.x:0.###},{ls.y:0.###},{ls.z:0.###})";
                }
                catch { }
                try
                {
                    var mr = m.GetComponent<MeshRenderer>();
                    mat = mr.material.name;
                    var t = mr.material.GetTexture("_MainTexture");
                    tex = t == null ? "none" : t.name;
                }
                catch { }
                ModCore.Log.LogInfo(
                    $"DEBUG GLYPHS: {CW4Archipelago.Core.MissionRules.Specifier(mission)} '{title}' " +
                    $"obj={obj} color={col} name='{name}' active={act} pos={pos} scale={scale} " +
                    $"mat='{mat}' tex='{tex}'");
            }
        }
    }

    /// <summary>"fake:dump [title]" - the map's own per-objective completion
    /// answer, one line per planet: "DEBUG FAKE: Home obj0=False ... obj5=False".
    ///
    /// Calls SpanNetworkPlanet.FakeIsMissionObjectiveComplete itself, so the
    /// answer is whatever the mod's FakeCompletePatch returns - or the game's
    /// own save data where the patch lets it through, which is the fall-through
    /// this exposes. tools/objective-complete-test.sh reads these lines.</summary>
    private static void FakeDump(string filter)
    {
        var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
        if (planets == null) { ModCore.Log.LogInfo("DEBUG FAKE: no planets"); return; }
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p)) continue;
            var title = TrackerView.TitleOf(p);
            if (filter.Length > 0 && !title.Equals(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (TrackerView.MissionByTitle(title) == 0) continue;
            string guid;
            try { guid = p.planetGUID; } catch { continue; }
            var sb = new System.Text.StringBuilder($"DEBUG FAKE: {title}");
            for (int i = 0; i < CW4Archipelago.Core.MissionRules.ObjectiveTypes.Length; i++)
            {
                string answer;
                try { answer = p.FakeIsMissionObjectiveComplete(guid, i).ToString(); }
                catch (Exception e) { answer = $"error({e.GetType().Name})"; }
                sb.Append($" obj{i}={answer}");
            }
            ModCore.Log.LogInfo(sb.ToString());
        }
    }

    /// <summary>Name the tracker colours so the log is assertable, rather than
    /// printing floats a test would have to compare with a tolerance.</summary>
    private static string NameColor(UnityEngine.Color c)
    {
        // Named by COLOUR, not by status: two statuses share green, so a status
        // name would be a guess where the colour is a fact.
        var known = new (string Name, CW4Archipelago.Core.TrackerStatus Status)[]
        {
            ("RED", CW4Archipelago.Core.TrackerStatus.Locked),
            ("YELLOW", CW4Archipelago.Core.TrackerStatus.OutOfLogic),
            ("GREY", CW4Archipelago.Core.TrackerStatus.Done),
            ("GREEN", CW4Archipelago.Core.TrackerStatus.InLogic),
        };
        foreach (var k in known)
        {
            var t = TrackerView.StatusColor(k.Status);
            if (Mathf.Abs(t.r - c.r) < 0.01f && Mathf.Abs(t.g - c.g) < 0.01f
                && Mathf.Abs(t.b - c.b) < 0.01f)
                return k.Name;
        }
        return $"OTHER({c.r:0.00},{c.g:0.00},{c.b:0.00})";
    }

    private void Dump()
    {
        var s = ModCore.Client.State;
        ModCore.Log.LogInfo($"DEBUG DUMP: status={ModCore.Client.StatusText} seed='{s.Seed}' slot='{s.Slot}' " +
                            $"items={s.ReceivedItems.Count} checked={s.CheckedLocations.Count} pending={s.PendingChecks.Count}");
    }

    private static void UnitsDump()
    {
        var allowed = CW4Archipelago.Core.UnitRules.AllowedUnits(ModCore.Client.State);
        int structButtons = -1;
        try
        {
            var lp = GameUtil.FindLeftPane();
            var sp = lp?.structUnitBuildPane;
            if (sp != null && sp.gameObject.activeSelf)
            {
                var b = sp.GetBuildButtons();
                structButtons = b == null ? 0 : b.Length;
            }
        }
        catch { }
        ModCore.Log.LogInfo($"DEBUG UNITS: allowed=[{string.Join(",", allowed)}] structButtons={structButtons}");
    }

    /// <summary>Call BuildUnitManager.SetAvailable the way a mission script
    /// does, so UnitGrantPatch can be tested without finding the story beat
    /// that triggers a real grant (proven: missions-grant-units-by-script
    /// (docs/proven-requirements.json)).</summary>
    private static void Grant(string key)
    {
        if (key.Length == 0) { ModCore.Log.LogWarning("usage: grant:<unit key>"); return; }
        var bum = GameSpace.instance?.buildUnitManager;
        if (bum == null) { ModCore.Log.LogWarning("grant: no buildUnitManager"); return; }
        try
        {
            bum.SetAvailable(key, true);
            ModCore.Log.LogInfo($"DEBUG grant: called SetAvailable('{key}', true)");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"grant failed: {e.Message}"); }
    }

    private static bool _keyWatch;

    /// <summary>Does a keystroke reach Unity at ALL?
    ///
    /// Needed because an injected-key test that changes nothing is ambiguous:
    /// the key may never have reached the process (Windows refuses foreground
    /// to a background console), or it may have reached it and been dropped by
    /// the input field. Input.inputString is upstream of every uGUI widget, so
    /// a line here means the key arrived and the field is at fault; silence
    /// means the injection failed and the test proves nothing.</summary>
    private static void KeyWatch()
    {
        if (!_keyWatch) return;
        try
        {
            var s = Input.inputString;
            if (!string.IsNullOrEmpty(s))
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                ModCore.Log.LogInfo($"KEYWATCH: inputString='{s}' " +
                    $"selected={(es == null || es.currentSelectedGameObject == null ? "none" : es.currentSelectedGameObject.name)}");
            }
        }
        catch { }
    }

    /// <summary>
    /// Why can a player not type into the login panel? Checks, in the live
    /// scene, the three things a TMP_InputField needs: an active EventSystem, an
    /// input module driving it, and a GraphicRaycaster on the panel's root
    /// canvas (the canvas MenuUi.BuildPanel picks).
    /// </summary>
    private static void InputDump()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        ModCore.Log.LogInfo($"INPUTDUMP: EventSystem.current=" +
            (es == null ? "NULL" : es.gameObject.name));
        if (es != null)
            ModCore.Log.LogInfo($"INPUTDUMP:   esActive={es.isActiveAndEnabled} " +
                $"module={(es.currentInputModule == null ? "NULL" : es.currentInputModule.GetIl2CppType().Name)} " +
                $"selected={(es.currentSelectedGameObject == null ? "none" : es.currentSelectedGameObject.name)}");

        foreach (var m in UnityEngine.Object.FindObjectsOfType<UnityEngine.EventSystems.BaseInputModule>())
            if (m != null)
                ModCore.Log.LogInfo($"INPUTDUMP:   module '{m.gameObject.name}' " +
                    $"{m.GetIl2CppType().Name} active={m.isActiveAndEnabled}");

        foreach (var cv in UnityEngine.Object.FindObjectsOfType<Canvas>())
        {
            if (cv == null || !cv.isRootCanvas) continue;
            GraphicRaycaster? gr = null;
            try { gr = cv.GetComponent<GraphicRaycaster>(); } catch { }
            ModCore.Log.LogInfo($"INPUTDUMP:   rootCanvas '{cv.gameObject.name}' " +
                $"raycaster={(gr != null)} rcEnabled={(gr != null && gr.enabled)} " +
                $"order={cv.sortingOrder} active={cv.isActiveAndEnabled}");
        }

        var panel = GameObject.Find("CW4ApPanel");
        ModCore.Log.LogInfo($"INPUTDUMP: panel={(panel == null ? "NULL" : "found")}");
        if (panel != null)
        {
            var pc = panel.GetComponentInParent<Canvas>();
            GraphicRaycaster? pgr = null;
            try { if (pc != null) pgr = pc.rootCanvas.GetComponent<GraphicRaycaster>(); } catch { }
            ModCore.Log.LogInfo($"INPUTDUMP:   hostCanvas=" +
                $"'{(pc != null ? pc.rootCanvas.gameObject.name : "null")}' " +
                $"hostRaycaster={(pgr != null)} panelActive={panel.activeInHierarchy}");
            foreach (var f in panel.GetComponentsInChildren<TMPro.TMP_InputField>(true))
            {
                if (f == null) continue;
                Image? img = null;
                try { img = f.GetComponent<Image>(); } catch { }
                ModCore.Log.LogInfo($"INPUTDUMP:   field '{f.gameObject.name}' " +
                    $"interactable={f.interactable} focused={f.isFocused} " +
                    $"raycastTarget={(img != null && img.raycastTarget)} " +
                    $"text='{f.text}'");
            }
        }
    }

    private static void CanvasDump()
    {
        var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
        ModCore.Log.LogInfo($"CANVASDUMP: {(canvases == null ? 0 : canvases.Length)} canvases");
        if (canvases != null)
            foreach (var cv in canvases)
            {
                if (cv == null) continue;
                float alpha = -1f;
                try { var cg = cv.GetComponent<CanvasGroup>(); if (cg != null) alpha = cg.alpha; } catch { }
                ModCore.Log.LogInfo($"CANVASDUMP:   '{cv.gameObject.name}' mode={cv.renderMode} " +
                    $"root={cv.isRootCanvas} enabled={cv.isActiveAndEnabled} order={cv.sortingOrder} cgAlpha={alpha}");
            }
        // Where do the build panes live? (a canvas that definitely renders in-mission)
        try
        {
            var lp = GameUtil.FindLeftPane();
            var lpCanvas = lp != null ? lp.GetComponentInParent<Canvas>() : null;
            ModCore.Log.LogInfo($"CANVASDUMP: leftPane canvas='{(lpCanvas != null ? lpCanvas.rootCanvas.gameObject.name : "null")}'");
        }
        catch { }
    }

    private static void MinimapDump()
    {
        var mm = UnityEngine.Object.FindObjectOfType<MiniMap>();
        if (mm == null) { ModCore.Log.LogWarning("minimap:dump - no MiniMap found"); return; }
        try
        {
            // Walk from the MiniMap component's transform up to the canvas,
            // logging each RectTransform's anchors and size, to find the HUD
            // panel anchored bottom-right. The screenBL/screenTR values come
            // from GetWorldCorners, which reads zeros under IL2CPP (see
            // ScreenRect).
            var t = mm.transform;
            int depth = 0;
            var corners = new UnityEngine.Vector3[4];
            while (t != null && depth < 12)
            {
                var rt = t.TryCast<RectTransform>();
                string info = $"name='{t.gameObject.name}'";
                if (rt != null)
                {
                    rt.GetWorldCorners(corners);
                    info += $" anchoredPos={rt.anchoredPosition} sizeDelta={rt.sizeDelta}" +
                            $" anchorMin={rt.anchorMin} anchorMax={rt.anchorMax}" +
                            $" screenBL={corners[0]} screenTR={corners[2]}";
                }
                var cv = t.GetComponent<Canvas>();
                if (cv != null) info += $" [Canvas renderMode={cv.renderMode} root={cv.isRootCanvas}]";
                ModCore.Log.LogInfo($"MINIMAP[{depth}]: {info}");
                if (cv != null && cv.isRootCanvas) break;
                t = t.parent;
                depth++;
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"minimap:dump failed: {e.Message}"); }
    }

    /// <summary>Screen-space rect of a RectTransform, computed via TransformPoint
    /// (the Vector3[] GetWorldCorners marshalling returns zeros under
    /// IL2CPP).</summary>
    private static bool ScreenRect(RectTransform rt, Camera? cam, out Vector2 bl, out Vector2 tr)
    {
        bl = Vector2.zero; tr = Vector2.zero;
        if (rt == null) return false;
        var r = rt.rect;
        var wbl = rt.TransformPoint(new Vector3(r.xMin, r.yMin, 0f));
        var wtr = rt.TransformPoint(new Vector3(r.xMax, r.yMax, 0f));
        bl = RectTransformUtility.WorldToScreenPoint(cam, wbl);
        tr = RectTransformUtility.WorldToScreenPoint(cam, wtr);
        return true;
    }

    private static void LogRt(string tag, Transform t, Camera? cam)
    {
        var rt = t.TryCast<RectTransform>();
        string info = $"name='{t.gameObject.name}' active={t.gameObject.activeInHierarchy}";
        if (rt != null && ScreenRect(rt, cam, out var bl, out var tr))
            info += $" size={rt.sizeDelta} anchorMin={rt.anchorMin} anchorMax={rt.anchorMax}" +
                    $" screen=({bl.x:F0},{bl.y:F0})..({tr.x:F0},{tr.y:F0}) w={(tr.x - bl.x):F0} h={(tr.y - bl.y):F0}";
        ModCore.Log.LogInfo($"{tag}: {info}");
    }

    private static void DumpSubtree(Transform t, Camera? cam, int depth, int maxDepth)
    {
        if (depth > maxDepth) return;
        for (int i = 0; i < t.childCount; i++)
        {
            var c = t.GetChild(i);
            LogRt($"HUDDUMP{new string('.', depth)}", c, cam);
            DumpSubtree(c, cam, depth + 1, maxDepth);
        }
    }

    /// <summary>Dump the menu canvas scaler + FARSITE button rect + AP panel rect,
    /// so the login panel can be parented to the same scaler and positioned
    /// clear of it.</summary>
    private static void MenuDump()
    {
        foreach (var cv in UnityEngine.Object.FindObjectsOfType<Canvas>())
        {
            if (cv == null || !cv.isRootCanvas) continue;
            var sc = cv.GetComponent<CanvasScaler>();
            string s = sc != null
                ? $"mode={sc.uiScaleMode} ref={sc.referenceResolution} match={sc.matchWidthOrHeight:F2}"
                : "no-scaler";
            ModCore.Log.LogInfo($"MENUDUMP canvas '{cv.gameObject.name}' mode={cv.renderMode} scaleFactor={cv.scaleFactor:F3} {s}");
        }
        var gg = GameGalaxy.instance;
        if (gg != null && gg.farsiteButton != null)
        {
            var fc = gg.farsiteButton.GetComponentInParent<Canvas>();
            Camera? cam = (fc != null && fc.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? fc.rootCanvas.worldCamera : null;
            ModCore.Log.LogInfo($"MENUDUMP farsite canvas='{(fc != null ? fc.rootCanvas.gameObject.name : "?")}'");
            LogRt("MENUDUMP farsite", gg.farsiteButton.transform, cam);
            var frt = gg.farsiteButton.transform.TryCast<RectTransform>();
            if (frt != null)
                ModCore.Log.LogInfo($"MENUDUMP farsite local: anchoredPos={frt.anchoredPosition} sizeDelta={frt.sizeDelta} anchorMin={frt.anchorMin} anchorMax={frt.anchorMax}");
        }
        var panel = GameObject.Find("CW4ApPanel");
        if (panel != null)
        {
            var pc = panel.GetComponentInParent<Canvas>();
            Camera? cam = (pc != null && pc.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? pc.rootCanvas.worldCamera : null;
            ModCore.Log.LogInfo($"MENUDUMP panel canvas='{(pc != null ? pc.rootCanvas.gameObject.name : "?")}'");
            LogRt("MENUDUMP panel", panel.transform, cam);
        }
    }

    /// <summary>Full-framebuffer screenshot from inside the engine (captures the
    /// overlay layer AND the whole render, even parts a smaller monitor crops
    /// off).</summary>
    private static void Shot(string path)
    {
        if (string.IsNullOrEmpty(path))
            path = System.IO.Path.Combine(Paths.GameRootPath, "ap_shot.png");
        try
        {
            UnityEngine.ScreenCapture.CaptureScreenshot(path);
            ModCore.Log.LogInfo($"SHOT: {path}");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"shot failed: {e.Message}"); }
    }

    /// <summary>Enumerate the bottom HUD cluster (terrain height, creeper
    /// coverage, emit mode) so the message box can be sized to their combined
    /// on-screen width.</summary>
    private static void HudDump()
    {
        Canvas? ui = null;
        foreach (var cv in UnityEngine.Object.FindObjectsOfType<Canvas>())
            if (cv != null && cv.gameObject.name == "UICanvas") { ui = cv; break; }
        if (ui == null) { ModCore.Log.LogWarning("hud:dump - no UICanvas"); return; }
        Camera? cam = ui.renderMode == RenderMode.ScreenSpaceOverlay ? null : ui.worldCamera;
        try
        {
            var uit = ui.transform;
            ModCore.Log.LogInfo($"HUDDUMP: UICanvas children={uit.childCount} cam={(cam != null ? cam.name : "null")}");
            for (int i = 0; i < uit.childCount; i++)
            {
                var c = uit.GetChild(i);
                LogRt("HUDDUMP child", c, cam);
                string nm = c.gameObject.name.ToUpperInvariant();
                if (nm.Contains("BOTTOM") || nm.Contains("LEFT"))
                    DumpSubtree(c, cam, 1, 4);
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"hud:dump failed: {e.Message}"); }
    }

    private static void LimitDump(string unit)
    {
        var bum = GameSpace.instance?.buildUnitManager;
        if (bum == null) { ModCore.Log.LogWarning("limit: no BuildUnitManager"); return; }
        int lim = -999;
        try { lim = bum.GetBuildCountLimit(unit); } catch { }
        ModCore.Log.LogInfo($"DEBUG LIMIT: {unit}={lim}");
    }

    /// <summary>"ware:ids": WaresManager's ware ids for the loaded mission, so
    /// whether they differ between missions is read rather than assumed
    /// (BoonEffects.WareId).</summary>
    private static void WareIds()
    {
        static string Read(Func<int> get)
        {
            try { return get().ToString(); }
            catch (Exception e) { return "threw " + e.GetType().Name; }
        }
        ModCore.Log.LogInfo(
            $"WARE ids: bluite={Read(() => WaresManager.WARE_BLUITE)} " +
            $"redon={Read(() => WaresManager.WARE_REDON)} " +
            $"greenar={Read(() => WaresManager.WARE_GREENAR)} " +
            $"liftic={Read(() => WaresManager.WARE_LIFTIC)} " +
            $"arg={Read(() => WaresManager.WARE_ARG)}");
    }

    private static void ErnStatus()
    {
        int avail = -1;
        try { avail = UnitManager.GetAvailableERNCount(); } catch { }
        int ernUnits = -1;
        try { var e = UnityEngine.Object.FindObjectsOfType<ERN>(); ernUnits = e == null ? 0 : e.Length; } catch { }
        ModCore.Log.LogInfo($"DEBUG ERN: availableCount={avail} ernUnits={ernUnits}");

        // Each ERN's height against the GROUND under it; dy below zero means
        // the unit is buried.
        try
        {
            var erns = UnityEngine.Object.FindObjectsOfType<ERN>();
            if (erns != null)
                foreach (var e in erns)
                {
                    if (!GameUtil.IsAlive(e)) continue;
                    var pos = e.transform.position;
                    float ground = float.NaN;
                    try
                    {
                        ground = UnitManager.GetMinHeight(
                            new UnityEngine.Vector3(pos.x, 0f, pos.z), 0f, 0, false, false, false);
                    }
                    catch { }
                    ModCore.Log.LogInfo(
                        $"DEBUG ERNPOS: pos=({pos.x:0.00},{pos.y:0.00},{pos.z:0.00}) " +
                        $"ground={ground:0.00} dy={(pos.y - ground):0.00}");
                }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"ERNPOS failed: {e.Message}"); }
    }

    /// <summary>Drive the finale's mission-count gate without a server, so the
    /// in-game lock can be tested: "finale:need 12" sets the requirement
    /// ("finale:need 0" lifts it), "finale:beat 12" replaces every checked
    /// Mission Complete with that many campaign ones ("finale:beat 0" clears
    /// them). Always reports how the gate evaluates (DEBUG FINALE).</summary>
    private static void Finale(string arg)
    {
        var state = ModCore.Client.State;
        var tok = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length >= 2 && tok[0].Equals("need", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(tok[1], out var n))
        {
            state.Hints.MissionsForFinale = n;
        }
        else if (tok.Length >= 2 && tok[0].Equals("beat", StringComparison.OrdinalIgnoreCase)
                 && int.TryParse(tok[1], out var b))
        {
            // Make exactly that many missions complete, so the countdown and
            // the map colours can be exercised without playing them.
            state.CheckedLocations.RemoveWhere(
                l => l.EndsWith(" - Mission Complete", StringComparison.Ordinal));
            int added = 0;
            for (int m = 1; m <= 20 && added < b; m++)
            {
                if (m == CW4Archipelago.Core.MissionRules.FinalMission) continue;
                state.CheckedLocations.Add(CW4Archipelago.Core.MissionRules.MissionCompleteLocation(m));
                added++;
            }
        }

        // Both branches write state behind the normal paths - one edits the
        // checked set directly, the other edits the slot hints - and neither
        // raises a change event. Raise it, or the map and the finale lock never
        // hear about the change.
        ModHooks.RaiseLocationsChanged(state);

        ModCore.Log.LogInfo(
            $"DEBUG FINALE: need={state.Hints.MissionsForFinale} " +
            $"beaten={CW4Archipelago.Core.MissionRules.MissionsBeaten(state)} " +
            $"counts={CW4Archipelago.Core.MissionRules.FinaleCounts(state)}");
    }

    /// <summary>Add a location name to this slot's list, as if the server had
    /// sent it. The map's glyph colouring reads AllLocations, which only a
    /// connection or a cached slot from an earlier one fills - so with neither,
    /// this is the way to exercise the tracker offline.</summary>
    private static void LocAdd(string name)
    {
        if (name.Length == 0) return;
        var state = ModCore.Client.State;
        if (!state.AllLocations.Contains(name))
            state.AllLocations.Add(name);
        // Which locations exist decides which glyphs are tracked, so this is a
        // change the map has to hear about.
        ModHooks.RaiseLocationsChanged(state);
        ModCore.Log.LogInfo($"DEBUG LOC ADD: '{name}' (total {state.AllLocations.Count})");
    }

    private static void GateCheck(string spec)
    {
        // Same decision used by both the launch and the save-load gates.
        bool allowed = MissionGate.Allowed(spec);
        ModCore.Log.LogInfo($"DEBUG GATECHECK: '{spec}' allowed={allowed}");
    }

    private static void StoryOpen()
    {
        var gg = GameGalaxy.instance;
        var btn = gg?.farsiteButton?.GetComponent<UnityEngine.UI.Button>();
        if (btn != null) { btn.onClick.Invoke(); ModCore.Log.LogInfo("DEBUG story:open"); }
        else ModCore.Log.LogWarning("story:open: no farsite button");
    }

    /// <summary>Per-unit state for every nullify target. A nullified unit stays
    /// in GameSpace.nullifiableUnits and alive; only IsSuppressed() changes
    /// (proven: nullified-units-stay-in-nullifiable-set
    /// (docs/proven-requirements.json)). Dumps it beside the other candidate
    /// flags so that can be re-checked.</summary>
    private static void NullDump()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("null:dump: no game"); return; }
        int i = 0;
        foreach (var u in gs.nullifiableUnits)
        {
            if (u == null) continue;
            string name = "?"; bool dead = false, en = false, canNull = false, supp = false;
            float hp = -1f;
            try { name = u.GetDataName() ?? "?"; } catch { }
            try { dead = u._dead; } catch { }
            try { en = u._enabled; } catch { }
            try { canNull = u.CAN_NULLIFY; } catch { }
            try { supp = u.IsSuppressed(); } catch { }
            try { hp = u.health; } catch { }
            ModCore.Log.LogInfo(
                $"DEBUG NULLUNIT {i++}: name='{name}' dead={dead} enabled={en} " +
                $"canNullify={canNull} suppressed={supp} health={hp:0.0} alive={GameUtil.IsAlive(u)}");
        }
        ModCore.Log.LogInfo($"DEBUG NULLUNIT: {i} unit(s) in nullifiableUnits");
    }

    /// <summary>Every counted-objective INSTANCE - nullify, totem, cache - with
    /// its map cell and done-state, read the way LocationWatcher reads them,
    /// except that dead nullify units are listed too (alive=False), where
    /// LocationWatcher skips them before ranking
    /// (see its summary for where each cell comes from, and InstanceIndex for
    /// how instances are ordered). Totems use the unit on the same object, else
    /// the position through UnitManager.GetCellX on both axes, as LocationWatcher
    /// does.
    ///
    /// The sets are HashSets, so "raw" is iteration order and NOT an identity.
    /// The trailing InfoCache sweep lists any cache objects left in the
    /// scene.</summary>
    private static void InstanceDump()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("inst:dump: no game space"); return; }
        // Same source as LocationWatcher.ResolveMission.
        string spec = "?";
        try { spec = gs.specifier ?? "?"; } catch { }
        ModCore.Log.LogInfo($"INST DUMP: mission={spec} maxMustCollect={SafeMaxCollect(gs)}");

        int i = 0;
        try
        {
            foreach (var u in gs.nullifiableUnits)
            {
                if (u == null) continue;
                int cx = -1, cy = -1; bool supp = false; string name = "?";
                try { cx = u.cellX; } catch { }
                try { cy = u.cellY; } catch { }
                try { supp = u.IsSuppressed(); } catch { }
                try { name = u.GetDataName() ?? "?"; } catch { }
                ModCore.Log.LogInfo(
                    $"INST NULLIFY raw={i++} cell=({cx},{cy}) done={supp} " +
                    $"name='{name}' alive={GameUtil.IsAlive(u)}");
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"inst:dump nullify failed: {e.Message}"); }
        ModCore.Log.LogInfo($"INST NULLIFY: {i} in nullifiableUnits");

        int j = 0;
        try
        {
            foreach (var tm in gs.totems)
            {
                if (tm == null) continue;
                int cx = -1, cy = -1; bool done = false; string src = "none";
                try { done = tm.totemComplete; } catch { }
                // The unit on the same object, if there is one.
                try
                {
                    var um = tm.GetComponent<UnitManager>();
                    if (um != null) { cx = um.cellX; cy = um.cellY; src = "unit"; }
                }
                catch { }
                if (src == "none")
                {
                    try
                    {
                        var p = tm.transform.position;
                        cx = UnitManager.GetCellX(p.x);
                        cy = UnitManager.GetCellX(p.z);
                        src = "position";
                    }
                    catch { }
                }
                ModCore.Log.LogInfo(
                    $"INST TOTEM raw={j++} cell=({cx},{cy}) done={done} cellFrom={src}");
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"inst:dump totems failed: {e.Message}"); }
        ModCore.Log.LogInfo($"INST TOTEM: {j} in totems");

        int k = 0;
        try
        {
            foreach (var u in gs.mustCollect)
            {
                if (u == null) continue;
                int cx = -1, cy = -1; string name = "?";
                try { cx = u.cellX; } catch { }
                try { cy = u.cellY; } catch { }
                try { name = u.GetDataName() ?? "?"; } catch { }
                ModCore.Log.LogInfo($"INST CACHE raw={k++} cell=({cx},{cy}) name='{name}' remaining=True");
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"inst:dump caches failed: {e.Message}"); }
        ModCore.Log.LogInfo($"INST CACHE: {k} still in mustCollect");

        // Cross-check against INST CACHE: a collected cache is destroyed and
        // leaves nothing behind (proven: cache-pickup-is-destroyunit
        // (docs/proven-requirements.json)).
        int c = 0;
        try
        {
            var caches = UnityEngine.Object.FindObjectsOfType<InfoCache>();
            if (caches != null)
                foreach (var ic in caches)
                {
                    if (ic == null) continue;
                    int cx = -1, cy = -1; bool retrieved = false;
                    try
                    {
                        var um = ic.GetComponent<UnitManager>();
                        if (um != null) { cx = um.cellX; cy = um.cellY; }
                    }
                    catch { }
                    try { retrieved = ic.retrieved; } catch { }
                    ModCore.Log.LogInfo(
                        $"INST INFOCACHE raw={c++} cell=({cx},{cy}) retrieved={retrieved}");
                }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"inst:dump InfoCache sweep failed: {e.Message}"); }
        ModCore.Log.LogInfo($"INST INFOCACHE: {c} InfoCache object(s) in the scene");
    }

    private static int SafeMaxCollect(GameSpace gs)
    {
        try { return gs.maxMustCollect; } catch { return -1; }
    }

    /// <summary>The game's own verdict on every objective, on demand. The mod
    /// dumps this only when a mission completes (LocationWatcher
    /// DumpObjectiveSlots), which is no use for a mission being
    /// inspected.</summary>
    private static void ObjDump()
    {
        var gs = GameSpace.instance;
        var world = gs?.world;
        if (world == null) { ModCore.Log.LogWarning("obj:dump: no world"); return; }
        var slots = world.missionObjectives;
        ModCore.Log.LogInfo($"DEBUG OBJ: {(slots == null ? -1 : slots.Length)} slot(s)");
        if (slots != null)
            for (int i = 0; i < slots.Length; i++)
            {
                bool done = false; string err = "";
                try { done = world.IsMissionObjectiveComplete(i); }
                catch (Exception e) { err = " threw: " + e.Message; }
                bool en = false; int cnt = -1;
                try { en = slots[i].enabled; } catch { }
                try { cnt = slots[i].count; } catch { }
                ModCore.Log.LogInfo($"DEBUG OBJ:   {i}: enabled={en} count={cnt} done={done}{err}");
            }
        int nul = 0;
        try { foreach (var u in gs!.nullifiableUnits) if (u != null) nul++; } catch { }
        ModCore.Log.LogInfo($"DEBUG OBJ: nullifiableUnits={nul}");
    }

    /// <summary>Load a SAVED mission, the way the level-select load box does,
    /// to reach the resumed case that `boot:` (always a fresh start) cannot.
    ///
    /// Drives MissionPanelLoadBoxRow.OnLoad, the same entry point the UI uses
    /// and the one MissionGate already patches, so the gate applies here too.
    /// Open the mission's panel first with clickplanet:. The argument is a
    /// specifier; a numeric argument loads the first live row, not that
    /// index.</summary>
    private static void LoadSave(string arg)
    {
        // FindObjectsOfTypeAll, not FindObjectsOfType: the load rows are
        // inactive until their panel is shown (proven:
        // load-rows-inactive-until-panel-shown (docs/proven-requirements.json)).
        // Same reason CloseAda uses it.
        var rows = UnityEngine.Resources.FindObjectsOfTypeAll<MissionPanelLoadBoxRow>();
        if (rows == null || rows.Length == 0)
        {
            ModCore.Log.LogWarning("loadsave: no load rows exist - open the mission panel first (clickplanet:storyN)");
            return;
        }
        foreach (var r0 in rows)
        {
            string s0 = "";
            try { s0 = r0.missionPanelLoadBox?.specifier ?? ""; } catch { }
            ModCore.Log.LogInfo($"DEBUG loadsave: row spec='{s0}' active={r0.gameObject.activeInHierarchy}");
        }
        int idx = 0;
        bool byIndex = int.TryParse(arg, out idx);
        foreach (var r in rows)
        {
            if (!GameUtil.IsAlive(r)) continue;
            string spec = "";
            try { spec = r.missionPanelLoadBox?.specifier ?? ""; } catch { }
            bool match = byIndex || arg.Length == 0
                || spec.Equals(arg, StringComparison.OrdinalIgnoreCase);
            if (!match) continue;
            ModCore.Log.LogInfo($"DEBUG loadsave: invoking OnLoad for '{spec}'");
            try { r.OnLoad(); }
            catch (Exception e) { ModCore.Log.LogWarning($"loadsave failed: {e.Message}"); }
            return;
        }
        ModCore.Log.LogWarning($"loadsave: no load row matching '{arg}' among {rows.Length}");
    }

    /// <summary>Invoke a planet's click handler to test the locked-click block.
    /// Reports whether a mission popup is showing afterwards.</summary>
    private static void ClickPlanet(string arg)
    {
        if (!CW4Archipelago.Core.MissionRules.TryParseSpecifier(arg, out var mission))
        {
            ModCore.Log.LogWarning($"clickplanet: bad specifier '{arg}'");
            return;
        }
        var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
        if (planets == null) { ModCore.Log.LogWarning("clickplanet: no planets"); return; }
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p)) continue;
            var title = TrackerView.TitleOf(p);
            var m = TrackerView.MissionByTitle(title);
            if (m != mission) continue;
            bool before = PopupShowing();
            try { p.OnPointerClick(null); } catch (Exception e) { ModCore.Log.LogWarning($"clickplanet invoke: {e.Message}"); }
            bool after = PopupShowing();
            ModCore.Log.LogInfo($"CLICKPLANET {arg} '{title}' unlocked={CW4Archipelago.Core.MissionRules.IsUnlocked(ModCore.Client.State, m)} popupBefore={before} popupAfter={after}");
            return;
        }
        ModCore.Log.LogWarning($"clickplanet: mission {arg} not found");
    }

    /// <summary>Test scaffolding: unpause the sim (clearing every pause owner)
    /// and optionally set the game speed, so a battery can watch an effect play
    /// out without a human pressing play. "sim:run [speed]" / "sim:hold [off]" /
    /// "sim:pause".</summary>
    private void Sim(string arg)
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("sim: no GameSpace"); return; }
        var tok = arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var what = tok.Length > 0 ? tok[0].ToLowerInvariant() : "run";

        var owners = new System.Collections.Generic.List<string>();
        try { foreach (var o in gs.pauseOwner) owners.Add(o); } catch { }

        if (what == "pause") { HoldRunning = false; gs.Pause("cw4ap", true); ModCore.Log.LogInfo("SIM paused"); return; }
        if (what == "hold")
        {
            HoldRunning = tok.Length < 2 || tok[1].ToLowerInvariant() != "off";
            ModCore.Log.LogInfo($"SIM hold={(HoldRunning ? "on" : "off")}");
            if (!HoldRunning) return;
        }

        foreach (var o in owners)
        {
            try { gs.Pause(o, false); } catch (Exception e) { ModCore.Log.LogWarning($"sim: unpause '{o}': {e.Message}"); }
        }
        if (tok.Length > 1 && int.TryParse(tok[1], out var sp)) gs.GAME_SPEED = sp;
        ModCore.Log.LogInfo($"SIM run: cleared owners [{string.Join(",", owners)}], paused={gs.paused} speed={gs.GAME_SPEED}");
    }

    /// <summary>Test scaffolding: place N of a unit in a row beside the rift lab
    /// so effects that need player units (stun, ammo) have targets.
    /// "spawn:cannon 3".</summary>
    private void Spawn(string arg)
    {
        var tok = arg.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length == 0) { ModCore.Log.LogWarning("spawn: need a unit key"); return; }
        var key = tok[0].ToLowerInvariant();
        int count = tok.Length > 1 && int.TryParse(tok[1], out var c) ? c : 1;

        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("spawn: no GameSpace"); return; }
        CommandBase? cb = null;
        try { cb = gs.commandBase; } catch { }

        // Before the rift lab is placed (most missions start that way) fall back
        // to the middle of the map so the rift lab itself can be spawned.
        Vector3 anchor;
        if (cb != null && GameUtil.IsAlive(cb)) anchor = cb.transform.position;
        else if (gs.world != null) anchor = TrapEffects.CellToWorld(World.WORLD_CELL_WIDTH / 2, World.WORLD_CELL_HEIGHT / 2);
        else { ModCore.Log.LogWarning("spawn: no anchor"); return; }

        int made = 0;
        for (int i = 0; i < count; i++)
        {
            // Take the TERRAIN height at the target, not the anchor's (proven:
            // spawn-at-anchor-height-buries-units (docs/proven-requirements.json)).
            // GetMinHeight is what TrapEffects.CellToWorld uses.
            var flat = anchor + new Vector3(-8f - 4f * i, 0f, -6f);
            float ground = flat.y;
            try { ground = UnitManager.GetMinHeight(new Vector3(flat.x, 0f, flat.z), 0f, 0, false, false, false); }
            catch { }
            var pos = new Vector3(flat.x, ground, flat.z);
            try { if (UnitManager.CreateUnitAtPosition(key, pos) != null) made++; }
            catch (Exception e) { ModCore.Log.LogWarning($"spawn '{key}': {e.Message}"); break; }
        }
        ModCore.Log.LogInfo($"SPAWN {key}: {made}/{count} placed");
    }

    /// <summary>Place a unit at an ABSOLUTE map cell: "spawnat:collector 73 47".
    ///
    /// spawn: places relative to the command base, which is fine for a weapon
    /// under test and useless for mining: resource nodes sit at fixed map
    /// coordinates (story12 has six; proven: archon-resource-node-positions
    /// (docs/proven-requirements.json)) and a miner only works ON one.</summary>
    private void SpawnAt(string arg)
    {
        var tok = arg.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length < 3
            || !int.TryParse(tok[1], out var cx)
            || !int.TryParse(tok[2], out var cy))
        {
            ModCore.Log.LogWarning("spawnat: need 'key x y'");
            return;
        }
        // Map the four build-pane aliases to registry unit names.
        // CreateUnitAtPosition wants a registry name, and a build-pane key
        // silently returns null (docs/in-game-testing.md "5. Spawning uses
        // DATA NAMES, not build-pane keys"). The key is lowercased here for the
        // alias match: an alias passes the registry's own casing, any other
        // name passes on lowercased.
        var key = tok[0].ToLowerInvariant();
        switch (key)
        {
            case "riftlab":   key = "CommandBase"; break;
            case "pylon":     key = "TowerBridge"; break;
            case "miner":     key = "Collector"; break;
            case "ernportal": key = "ERNInterface"; break;
        }
        float ground = 0f;
        try { ground = UnitManager.GetMinHeight(new Vector3(cx, 0f, cy), 0f, 0, false, false, false); }
        catch { }
        try
        {
            var made = UnitManager.CreateUnitAtPosition(key, new Vector3(cx, ground, cy));
            ModCore.Log.LogInfo(made != null
                ? $"SPAWNAT {key}: placed at ({cx},{cy}) y={ground:0.##}"
                : $"SPAWNAT {key}: FAILED at ({cx},{cy}) - is that the REAL unit name? "
                  + "build-pane keys do not work, and only riftlab, pylon, miner and "
                  + "ernportal are aliased here");

            // A placed unit is still not one the simulation adopts (proven:
            // spawned-units-not-adopted (docs/proven-requirements.json)).
            // Anything that needs a REAL unit wants CW4DevTools' build:, which
            // drives the game's own UnitBuildGhost.
            if (made != null)
                ModCore.Log.LogInfo("SPAWNAT note: spawned units never join a network - "
                                    + "use CW4DevTools build: for a real one");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"SPAWNAT {key}: threw {e.Message}"); }
    }

    /// <summary>Traps feasibility spike (docs/design/2026-08-26-traps-spike.md).
    /// "trap:&lt;name&gt; [args]" - see DebugTraps.Command.</summary>
    private void Trap(string arg)
        => DebugTraps.Command(arg.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>"resources:zonetest": two independent power-zone readers
    /// (World.GetPowerZone and the raw World.powerZone array) plus a POSITIVE
    /// CONTROL - write three cells with SetPowerZone, re-count both ways, restore.
    /// Result: docs/research-findings.md "Power zones: verified absent from the
    /// campaign (2026-08-31)".
    ///
    /// This MUTATES the world for a moment; it restores what it changed and
    /// nothing is saved.</summary>
    private static void ZoneTest()
    {
        var gs = GameSpace.instance;
        var w = gs?.world;
        if (w == null) { ModCore.Log.LogWarning("zonetest: no world"); return; }

        int width = World.WORLD_CELL_WIDTH, height = World.WORLD_CELL_HEIGHT;

        int ByAccessor()
        {
            int n = 0;
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    if (w.GetPowerZone(x, y) > 0) n++;
            return n;
        }

        // The raw layer. Length is reported too: if it is not width*height the
        // grid assumption behind every full-map scan in the mod is wrong.
        int rawLen = -1;
        int ByArray()
        {
            try
            {
                var arr = w.powerZone;
                if (arr == null) { rawLen = -2; return -1; }
                rawLen = arr.Length;
                int n = 0;
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i] > 0) n++;
                return n;
            }
            catch (Exception e)
            {
                ModCore.Log.LogWarning($"zonetest: raw array read failed: {e.Message}");
                return -1;
            }
        }

        int before = ByAccessor(), beforeRaw = ByArray();
        ModCore.Log.LogInfo(
            $"ZONETEST: grid={width}x{height} (cells={width * height}) rawLen={rawLen} " +
            $"accessor={before} rawArray={beforeRaw}");

        // Three cells at the centre, so the write cannot land off-grid.
        var cells = new (int X, int Y)[] { (width / 2, height / 2), (width / 2 + 1, height / 2), (width / 2, height / 2 + 1) };
        var saved = new int[cells.Length];
        try
        {
            for (int i = 0; i < cells.Length; i++)
            {
                saved[i] = w.GetPowerZone(cells[i].X, cells[i].Y);
                w.SetPowerZone(cells[i].X, cells[i].Y, 1);
            }
            int after = ByAccessor(), afterRaw = ByArray();
            bool accessorSaw = after >= before + cells.Length;
            bool arraySaw = afterRaw >= beforeRaw + cells.Length;
            ModCore.Log.LogInfo(
                $"ZONETEST: wrote {cells.Length} cells -> accessor={after} rawArray={afterRaw} " +
                $"accessorSawTheWrite={accessorSaw} arraySawTheWrite={arraySaw}");
            ModCore.Log.LogInfo(accessorSaw && arraySaw
                ? "ZONETEST: VERDICT reader WORKS - a zero count is the map's real answer"
                : "ZONETEST: VERDICT reader is WRONG - a written cell did not read back");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"zonetest: write failed: {e.Message}"); }
        finally
        {
            try
            {
                for (int i = 0; i < cells.Length; i++)
                    w.SetPowerZone(cells[i].X, cells[i].Y, saved[i]);
                ModCore.Log.LogInfo($"ZONETEST: restored, accessor back to {ByAccessor()}");
            }
            catch (Exception e) { ModCore.Log.LogWarning($"zonetest: restore failed: {e.Message}"); }
        }
    }

    /// <summary>Per-mission resource survey: which raw resources a map actually
    /// ships. Sprayers burn bluite (they are not offense on any mission -
    /// docs/randomizer-design.md), and a miner only matters where there is
    /// something to mine.
    ///
    /// Counts map deposits (ResourceBlue / ResourceRed / GreenarMother),
    /// power-zone cells and PowerZone units, and Reactor units with their ware.
    /// The campaign has no power zones: docs/research-findings.md "Power zones:
    /// verified absent from the campaign (2026-08-31)".</summary>
    private static void ResourceDump()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("resources: no GameSpace"); return; }

        int blue = 0, red = 0, greenar = 0, reactors = 0, powerZoneUnits = 0;
        var reactorWares = new System.Collections.Generic.Dictionary<int, int>();
        var other = new System.Collections.Generic.Dictionary<string, int>();

        foreach (var u in gs.units)
        {
            if (u == null) continue;
            string type;
            try { type = u.GetIl2CppType().Name; } catch { continue; }
            switch (type)
            {
                case "ResourceBlue": blue++; break;
                case "ResourceRed": red++; break;
                case "GreenarMother": greenar++; break;
                // Second power-zone reader: zones as OBJECTS (the registry
                // has a PowerZone type), in case a map carries them that way.
            case "PowerZone": powerZoneUnits++; break;
                case "Reactor":
                    reactors++;
                    try
                    {
                        var r = u.TryCast<Reactor>();
                        if (r != null)
                        {
                            int w = r.GetWareType();
                            reactorWares[w] = reactorWares.TryGetValue(w, out var c) ? c + 1 : 1;
                        }
                    }
                    catch { }
                    break;
                default:
                    if (type.StartsWith("Resource"))
                        other[type] = other.TryGetValue(type, out var o) ? o + 1 : 1;
                    break;
            }
        }

        // Power-zone cells: where Reactors can be built at all.
        int zoneCells = 0;
        try
        {
            var w = gs.world;
            if (w != null)
                for (int x = 0; x < World.WORLD_CELL_WIDTH; x++)
                    for (int y = 0; y < World.WORLD_CELL_HEIGHT; y++)
                        if (w.GetPowerZone(x, y) > 0) zoneCells++;
        }
        catch (Exception e) { ModCore.Log.LogWarning($"resources: powerZone scan failed: {e.Message}"); }

        var wares = string.Join(",", reactorWares.Select(kv => $"ware{kv.Key}x{kv.Value}"));
        var extra = other.Count == 0 ? "" : " otherResource:" + string.Join(",", other.Select(kv => $"{kv.Key}x{kv.Value}"));
        ModCore.Log.LogInfo(
            $"RESOURCES: bluite={blue} redon={red} greenar={greenar} powerZoneCells={zoneCells} " +
        $"powerZoneUnits={powerZoneUnits} reactors={reactors}" +
            (wares.Length > 0 ? $" ({wares})" : "") + extra);
    }

    /// <summary>Lists every build-pane button by object name with its active
    /// state. Compare against UnitGate.Setters: a button with no availability
    /// flag there is a building the mod cannot gate. Button object names are
    /// not unit keys ("ReactorButton" is the miner's) - see
    /// docs/research-findings.md "Corrections and panel-flag results (v0.23
    /// final)".</summary>
    private static void PaneDump()
    {
        var panes = GameUtil.AllPanes(true);
        if (panes == null || panes.Count == 0) { ModCore.Log.LogWarning("pane: no build panes"); return; }

        int n = 0;
        foreach (var pn in panes)
        {
            if (pn == null) continue;
            var names = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var b in pn.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                {
                    if (b == null) continue;
                    var go = b.gameObject;
                    // activeInHierarchy. On the struct tab this reflects
                    // paging, NOT availability - the "units" command's
                    // structButtons tracks availability (docs/developing.md).
                    if (go != null) names.Add(go.name + (go.activeInHierarchy ? "=ON" : "=off"));
                }
            }
            catch (Exception e) { ModCore.Log.LogWarning($"pane dump: {e.Message}"); }
            ModCore.Log.LogInfo($"PANE[{n++}] '{pn.gameObject.name}' buttons({names.Count}): {string.Join(",", names)}");
        }
    }

    /// <summary>What this mission's totems actually demand. Totem.ammoWares is a
    /// ware-type -> amount map authored PER MAP, so "the Totems objective needs
    /// greenar" is a per-mission fact, not a global rule - this reads it.
    /// Ware indices are reported raw; GetWareName is not reachable from here, so
    /// they are correlated against the deposit survey instead.</summary>
    private static void TotemDump()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("totems: no GameSpace"); return; }

        int totems = 0;
        var tally = new System.Collections.Generic.Dictionary<int, int>();
        var detail = new System.Collections.Generic.List<string>();
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try { if (u.GetIl2CppType().Name != "Totem") continue; } catch { continue; }
            totems++;
            var wants = new System.Collections.Generic.List<string>();
            for (int w = 0; w < 16; w++)
            {
                int amt;
                try { amt = u.GetAmmoWareWanted(w); } catch { continue; }
                if (amt <= 0) continue;
                wants.Add($"w{w}x{amt}");
                tally[w] = tally.TryGetValue(w, out var c) ? c + amt : amt;
            }
            if (detail.Count < 6) detail.Add(wants.Count == 0 ? "[none]" : "[" + string.Join(",", wants) + "]");
        }

        var totals = string.Join(",", tally.OrderBy(kv => kv.Key).Select(kv => $"ware{kv.Key}={kv.Value}"));
        ModCore.Log.LogInfo(
            $"TOTEMS: count={totems} wares[{(totals.Length == 0 ? "NONE" : totals)}] {string.Join("", detail)}");
    }

    /// <summary>Counts the per-mission things that could each become their own
    /// AP location, instead of collapsing into one objective check:
    ///   mustCollect      - GameSpace's authoritative collect-target set (the
    ///                      caches you connect your network to). This is what
    ///                      the "Collect" objective completes on.
    ///   nullifiableUnits - enemy structures that can be nullified; the
    ///                      "Nullify" objective completes on these.
    ///   InfoCache        - the same caches counted from gs.units, with their
    ///                      `retrieved` (lore-reveal) flag. A pickup destroys the
    ///                      unit and never sets it (proven: cache-pickup-is-destroyunit
    ///                      (docs/proven-requirements.json)).
    ///   Totem            - totems, fed wares to activate.
    /// Nullify, Totems and Collect are one location per instance
    /// (LocationWatcher).</summary>
    private static void CountsDump()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("counts: no GameSpace"); return; }

        int mustCollect = -1, nullifiable = -1, maxMustCollect = -1;
        try { mustCollect = gs.mustCollect?.Count ?? -1; } catch { }
        try { maxMustCollect = gs.maxMustCollect; } catch { }
        try { nullifiable = gs.nullifiableUnits?.Count ?? -1; } catch { }

        // What the objectives THEMSELVES report. LocationWatcher infers cache
        // progress from mustCollect shrinking, so whether that set tracks the
        // Collect objective is load-bearing and worth printing next to it.
        var objState = new System.Collections.Generic.List<string>();
        try
        {
            var w = gs.world;
            var slots = w?.missionObjectives;
            if (slots != null)
                for (int i = 0; i < slots.Length; i++)
                {
                    bool done = false;
                    try { done = w!.IsMissionObjectiveComplete(i); } catch { }
                    int count = -1;
                    try { count = slots[i].count; } catch { }
                    bool en = false;
                    try { en = slots[i].enabled; } catch { }
                    objState.Add($"{i}:{(en ? "on" : "off")}/count={count}/{(done ? "DONE" : "open")}");
                }
        }
        catch { }

        // Is the rift lab already on the map, or must the player place it?
        bool basePlaced = false;
        try
        {
            var cb = gs.commandBase;
            basePlaced = cb != null && GameUtil.IsAlive(cb);
        }
        catch { }

        int caches = 0, retrieved = 0, totems = 0;
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            string t;
            try { t = u.GetIl2CppType().Name; } catch { continue; }
            if (t == "Totem") { totems++; continue; }
            if (t != "InfoCache") continue;
            caches++;
            try { if (u.TryCast<InfoCache>()?.retrieved == true) retrieved++; } catch { }
        }

        // The authored objective slots, for reference only. MissionObjectiveData.count
        // and .enabled are unreliable (proven: farsite-collect-slot-reads-disabled
        // (docs/proven-requirements.json)); the live sets above are what locations
        // are sized from.
        var objs = new System.Collections.Generic.List<string>();
        try
        {
            var w = gs.world;
            var mo = w?.missionObjectives;
            if (mo != null)
                for (int i = 0; i < mo.Length; i++)
                {
                    var o = mo[i];
                    if (o == null) continue;
                    string kind = i < CW4Archipelago.Core.MissionRules.ObjectiveTypes.Length
                        ? CW4Archipelago.Core.MissionRules.ObjectiveTypes[i] : $"slot{i}";
                    var nm = string.IsNullOrEmpty(o.customName) ? "" : $"'{o.customName}'";
                    objs.Add($"{kind}{nm}:en={(o.enabled ? 1 : 0)},req={(o.required ? 1 : 0)},n={o.count},t={o.time}");
                }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"counts: objectives failed: {e.Message}"); }

        ModCore.Log.LogInfo($"OBJECTIVES: {string.Join(" | ", objs)}");
        ModCore.Log.LogInfo(
            $"COUNTS: riftLabPreplaced={(basePlaced ? 1 : 0)} mustCollect={mustCollect}/{maxMustCollect} " +
            $"objectives[{string.Join(" ", objState)}] nullifiable={nullifiable} " +
            $"infoCaches={caches} (retrieved={retrieved}) totems={totems}");
    }

    private static bool PopupShowing()
    {
        try
        {
            var gmp = UnityEngine.Object.FindObjectOfType<GalaxyMissionPanel>();
            return gmp != null && gmp.gameObject.activeInHierarchy;
        }
        catch { return false; }
    }
}
