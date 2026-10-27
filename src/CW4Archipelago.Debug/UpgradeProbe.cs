using System;
using System.Collections.Generic;
using CW4Archipelago.Core;

namespace CW4Archipelago.Appliers;

/// <summary>
/// Reads and drives CW4's ERN port upgrade system, so the Archipelago items that
/// act on it can be designed against measured numbers.
///
/// Everything goes through ERNInterface, the ERN port unit: the UpgradeManager
/// singleton is inert in the Farsite campaign (proven:
/// upgrademanager-inert-in-farsite (docs/proven-requirements.json)). Mechanism
/// and results: docs/ern-upgrade-measurements.md.
/// </summary>
public static class UpgradeProbe
{
    /// <summary>Every ERN port on the map.</summary>
    private static List<ERNInterface> Ports()
    {
        var list = new List<ERNInterface>();
        var gs = GameSpace.instance;
        if (gs == null) return list;
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try
            {
                var p = u.TryCast<ERNInterface>();
                if (p != null) list.Add(p);
            }
            catch { }
        }
        return list;
    }

    /// <summary>The live state of every ERN port: what is docked, how far each
    /// upgrade has ramped, and what the game reports as its efficiency.</summary>
    public static void Dump()
    {
        var ports = Ports();
        if (ports.Count == 0)
        {
            ModCore.Log.LogWarning("ERN dump: no ERN port on the map (spawn:erninterface)");
            return;
        }

        int n = 0;
        foreach (var port in ports)
        {
            // Sim state on every dump: a paused game reads exactly like a very
            // slow ramp.
            try
            {
                var g = GameSpace.instance;
                if (g != null)
                    ModCore.Log.LogInfo(
                        $"ERN sim: paused={g.paused} tickCount={g.tickCount} speed={g.GAME_SPEED}");
            }
            catch { }

            int effTime = -1;
            // Static, so it is one number for every port in the game - which is
            // why the per-upgrade fill rate goes through dockedTimes instead.
            try { effTime = ERNInterface.EFFICIENCY_TIME; } catch { }
            ModCore.Log.LogInfo($"ERN dump: port {n} EFFICIENCY_TIME={effTime}");
            for (int i = 0; i < ErnUpgradeRules.UpgradeNames.Length; i++)
            {
                int docked = -1; float eff = -1f; bool avail = false, enroute = false, slot = false;
                try { var d = port.dockedTimes; if (d != null && i < d.Length) docked = d[i]; } catch { }
                try { eff = port.GetEff(i); } catch { }
                try { avail = port.IsUpgradeAvailable(i); } catch { }
                try { enroute = port.IsUpgradeEnroute(i); } catch { }
                try { var us = port.upgradeSlots; slot = us != null && i < us.Length && us[i] != null; } catch { }
                ModCore.Log.LogInfo(
                    $"ERN   [{i}] {ErnUpgradeRules.UpgradeNames[i].PadRight(18)} " +
                    $"eff={eff:0.###} {EffPair(port, i)} docked={docked} " +
                    $"slotFilled={slot} available={avail} enroute={enroute}");
            }
            n++;
        }
    }

    /// <summary>Every primitive property of one player unit (filter by data
    /// name; a cannon dumps as Cannon, any other unit as UnitManager) or of
    /// GameSpace ("gs"), one per line, so a before/after DIFF names
    /// the field an upgrade moves instead of guessing - e.g. Fire Rate moves
    /// COOL_DOWN (proven: fire-rate-writes-cool-down
    /// (docs/proven-requirements.json)). Il2CppInterop generates ordinary
    /// managed properties on the wrapper types, so plain System.Reflection
    /// enumerates them.</summary>
    public static void DumpAll(string filter)
    {
        if (string.Equals(filter, "gs", StringComparison.OrdinalIgnoreCase)
            || string.Equals(filter, "gamespace", StringComparison.OrdinalIgnoreCase))
        {
            var gsp = GameSpace.instance;
            if (gsp == null) { ModCore.Log.LogWarning("DUMPALL: no GameSpace"); return; }
            DumpPrimitives("GameSpace", gsp);
            return;
        }

        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("DUMPALL: no GameSpace"); return; }
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try
            {
                if (!GameUtil.IsPlayerUnit(u)) continue;
                string name = u.GetDataName() ?? "?";
                if (!string.IsNullOrEmpty(filter)
                    && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                // Cannon's wrapper when the unit is a cannon, so MYRANGE and
                // COOL_DOWN show; any other unit dumps only its UnitManager
                // properties (MYRANGE is declared per type: see EffectiveRange).
                DumpPrimitives(name, u.TryCast<Cannon>() ?? (Il2CppSystem.Object)u);
                return;                          // one unit is what a diff needs
            }
            catch { }
        }
        ModCore.Log.LogWarning($"DUMPALL: no player unit matched '{filter}'");
    }

    /// <summary>Read every primitive-valued property off an interop wrapper.
    /// Each read is guarded: some properties throw when the object is not in a
    /// state that supports them, and one throwing must not stop the dump.</summary>
    private static void DumpPrimitives(string label, Il2CppSystem.Object obj)
    {
        var t = obj.GetType();
        var names = new List<string>();
        foreach (var p in t.GetProperties(System.Reflection.BindingFlags.Public
                                          | System.Reflection.BindingFlags.Instance))
        {
            var pt = p.PropertyType;
            if (pt != typeof(int) && pt != typeof(float) && pt != typeof(bool)
                && pt != typeof(short) && pt != typeof(double) && pt != typeof(long)) continue;
            if (p.GetIndexParameters().Length != 0) continue;
            string val;
            try { val = Convert.ToString(p.GetValue(obj, null)) ?? "?"; }
            catch { continue; }
            names.Add($"{p.Name}={val}");
        }
        names.Sort(StringComparer.Ordinal);
        ModCore.Log.LogInfo($"DUMPALL {label} ({names.Count} values):");
        // One property per line so a diff is line-oriented and readable.
        foreach (var n in names) ModCore.Log.LogInfo($"DUMPALL   {label}.{n}");
    }

    /// <summary>Every resource node and greenar refinery on the map, with the
    /// interval and counter fields a Mine Production upgrade might move.
    /// PRODUCTION_INTERVAL does not (proven: resource-production-interval-static
    /// (docs/proven-requirements.json)).</summary>
    public static void Resources()
    {
        int n = 0;
        try
        {
            foreach (var r in UnityEngine.Resources.FindObjectsOfTypeAll<Resource>())
            {
                if (r == null) continue;
                try
                {
                    // Scene objects only: FindObjectsOfTypeAll also returns
                    // prefabs, which are not on the map and never produce.
                    if (!r.gameObject.scene.IsValid()) continue;
                    var p = r.transform.position;
                    ModCore.Log.LogInfo(
                        $"RESOURCE node: PRODUCTION_INTERVAL={r.PRODUCTION_INTERVAL} " +
                        $"blobInterval={r.BLOB_PRODUCTION_INTERVAL} counter={r.productionCounter} " +
                        $"ampCount={r.ampCount} wareAvailable={r.wareAvailable} " +
                        $"active={r.gameObject.activeInHierarchy} pos=({p.x:0.#},{p.z:0.#})");
                    n++;
                }
                catch { }
            }
        }
        catch (Exception e) { ModCore.Log.LogWarning($"RESOURCE scan failed: {e.Message}"); }

        try
        {
            foreach (var g in UnityEngine.Resources.FindObjectsOfTypeAll<GreenarRefinery>())
            {
                if (g == null) continue;
                try
                {
                    if (!g.gameObject.scene.IsValid()) continue;
                    var p = g.transform.position;
                    ModCore.Log.LogInfo(
                        $"RESOURCE refinery: PROCESS_INTERVAL={g.PROCESS_INTERVAL} " +
                        $"processCount={g.processCount} greenar={g.greenar} " +
                        $"greenarCrystal={g.greenarCrystal} wareAvailable={g.wareAvailable} " +
                        $"buildDroneRate={g.BUILD_DRONE_RATE:0.###} pos=({p.x:0.#},{p.z:0.#})");
                    n++;
                }
                catch { }
            }
        }
        catch { }

        // Say so explicitly: a mission with no ore looks exactly like a probe
        // that failed.
        if (n == 0)
            ModCore.Log.LogWarning(
                "RESOURCE scan: no resource nodes or refineries in this mission - "
                + "Mine Production cannot be measured here, pick a mission with ore");
    }

    /// <summary>What the ERN port's own panel is SHOWING, per upgrade row: the
    /// UpgradeItem's efficiencyText and efficiencyBar (fillAmount clamps to
    /// 0..1, so the two can disagree above 100 percent), beside the static
    /// GetEfficiency. See docs/ern-upgrade-measurements.md "What the player
    /// sees".</summary>
    public static void Ui()
    {
        UpgradeItem[]? items = null;
        try { items = UnityEngine.Resources.FindObjectsOfTypeAll<UpgradeItem>(); } catch { }
        if (items == null || items.Length == 0)
        {
            ModCore.Log.LogWarning("ERN ui: no UpgradeItem rows found");
            return;
        }

        int n = 0;
        foreach (var it in items)
        {
            if (it == null) continue;
            try
            {
                int type = -1; string text = "?"; float fill = -1f;
                bool active = false, locked = false, docked = false, enroute = false;
                try { type = it.upgradeType; } catch { }
                try { active = it.gameObject.activeInHierarchy; } catch { }
                try { locked = it.locked; } catch { }
                // Refresh first: an inactive row keeps whatever it last drew, so
                // reading it without refreshing reports a stale frame as truth.
                try { it.Refresh(); } catch { }
                try { text = (it.efficiencyText?.text ?? "<null>").Trim(); } catch { }
                try { if (it.efficiencyBar != null) fill = it.efficiencyBar.fillAmount; } catch { }
                try { docked = it.dockedLight != null && it.dockedLight.enabled; } catch { }
                try { enroute = it.enrouteLight != null && it.enrouteLight.enabled; } catch { }

                string name = ErnUpgradeRules.IsValidIndex(type)
                    ? ErnUpgradeRules.UpgradeNames[type] : $"type {type}";
                float raw = -1f;
                try { raw = ERNInterface.GetEfficiency(type); } catch { }

                ModCore.Log.LogInfo(
                    $"ERN ui: [{type}] {name.PadRight(18)} text=\"{text}\" barFill={fill:0.###} " +
                    $"getEfficiency={raw:0.###} active={active} locked={locked} " +
                    $"dockedLight={docked} enrouteLight={enroute}");
                n++;
            }
            catch { }
        }
        if (n == 0) ModCore.Log.LogWarning("ERN ui: rows found but none readable");
    }

    /// <summary>Dock an ERN into an upgrade slot without a human dragging it.
    /// This is what makes the whole system testable unattended.</summary>
    public static void Assign(int index)
    {
        var ports = Ports();
        if (ports.Count == 0) { ModCore.Log.LogWarning("ERN assign: no ERN port"); return; }
        try
        {
            ports[0].AssignERN(index);
            ModCore.Log.LogInfo($"ERN assign: slot {index} requested");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"ERN assign {index} failed: {e.Message}"); }
    }

    /// <summary>Undock a slot, so the ramp can be watched from zero again.</summary>
    public static void Release(int index)
    {
        var ports = Ports();
        if (ports.Count == 0) { ModCore.Log.LogWarning("ERN release: no ERN port"); return; }
        try
        {
            ports[0].ReleaseERN(index);
            ModCore.Log.LogInfo($"ERN release: slot {index} released");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"ERN release {index} failed: {e.Message}"); }
    }

    /// <summary>Every ERN on the map and what it is doing - flying, docked or
    /// BURIED (CW4 ships ERNs buried in the ground; they must be excavated
    /// before they can move at all).</summary>
    public static void Erns()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("ERN list: no GameSpace"); return; }
        int n = 0;
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            ERN? e = null;
            try { e = u.TryCast<ERN>(); } catch { }
            if (e == null) continue;
            string st = "?"; bool avail = false, docked = false, dig = false; float raised = -1f;
            try { st = e.state.ToString(); } catch { }
            try { avail = e.IsAvailable(); } catch { }
            try { docked = e.IsDocked(); } catch { }
            try { dig = e.beingExcavated; } catch { }
            try { raised = e.lastPercentRaised; } catch { }
            ModCore.Log.LogInfo(
                $"ERN unit {n}: state={st} available={avail} docked={docked} " +
                $"beingExcavated={dig} raised={raised:0.##}");
            n++;
        }
        if (n == 0) ModCore.Log.LogInfo("ERN list: no ERNs on the map");
    }

    /// <summary>Force every buried ERN to WAITING so a test can use it.
    ///
    /// Test scaffolding, not a game feature: excavating properly is a player
    /// activity and this is only here so an automated probe does not have to
    /// simulate one.</summary>
    public static void FreeErns()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("ERN free: no GameSpace"); return; }
        int freed = 0;
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try
            {
                var e = u.TryCast<ERN>();
                if (e == null) continue;
                if (e.state != ERN.STATE.BURIED) continue;
                e.SetState(ERN.STATE.WAITING);
                freed++;
            }
            catch { }
        }
        ModCore.Log.LogInfo($"ERN free: {freed} buried ERN(s) set to WAITING");
    }

    /// <summary>A unit's EFFECTIVE range (MYRANGE), the only number a range
    /// upgrade ever moves; UnitManager.RANGE is the base and never does. MYRANGE
    /// is declared per weapon type, not on UnitManager, hence the ladder of
    /// casts. See docs/in-game-testing.md "Effective values are declared per
    /// type, not on the base class".</summary>
    private static int? EffectiveRange(UnitManager u)
    {
        try { var c = u.TryCast<Cannon>();           if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<Mortar>();           if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<Sniper>();           if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<MissileLauncher>();  if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<Sprayer>();          if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<Terp>();             if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<Nullifier>();        if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<Chronat>();          if (c != null) return c.MYRANGE; } catch { }
        try { var c = u.TryCast<CModUnitManager>();  if (c != null) return c.MYRANGE; } catch { }
        return null;
    }

    /// <summary>The unit types worth dumping for an upgrade sweep: the weapons
    /// a range or rate upgrade acts on, plus the collector an economy upgrade
    /// acts on.</summary>
    private static readonly string[] Watched =
        { "cannon", "mortar", "sniper", "missilelauncher", "collector" };

    private static bool IsWatched(string name)
    {
        foreach (var w in Watched)
            if (string.Equals(name, w, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Both efficiency accessors side by side: GetEff (per port, the
    /// UI) and the static GetEfficiency (what the sim reads; proven:
    /// ern-static-getefficiency-is-sim-read (docs/proven-requirements.json)). A
    /// disagreement is the bug. See docs/in-game-testing.md "Patch the accessor
    /// the SIM reads, not the one your probe reads".</summary>
    private static string EffPair(ERNInterface port, int i)
    {
        float inst = -1f, stat = -1f;
        try { inst = port.GetEff(i); } catch { }
        try { stat = ERNInterface.GetEfficiency(i); } catch { }
        return $"getEff={inst:0.###} getEfficiency(static)={stat:0.###}";
    }

    /// <summary>One line per upgrade observable, for a before/after diff.
    /// Results: docs/ern-upgrade-measurements.md.</summary>
    public static void Stats()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("STATS: no GameSpace"); return; }

        // Global energy fields. gs.energyProduction does NOT move with Energy
        // Production (proven: energy-production-field-is-a-summary
        // (docs/proven-requirements.json)) - time it with measure:energy.
        try
        {
            ModCore.Log.LogInfo(
                $"STATS energy: production={gs.energyProduction:0.###} " +
                $"unclamped={gs.energyProductionUnClamped:0.###} store={gs.energyStore:0.#} " +
                $"use={gs.energyUse:0.###} deficit={gs.energyDeficit:0.###}");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"STATS energy failed: {e.Message}"); }

        // Range indicators (display). The upgraded range itself is MYRANGE,
        // printed per unit below.
        int ind = 0;
        try
        {
            foreach (var r in UnityEngine.Resources.FindObjectsOfTypeAll<SniperRangeIndicator>())
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                ModCore.Log.LogInfo(
                    $"STATS sniperRange: range={r.range} upgradeBoost={r.rangeUpgradeBoost:0.###} " +
                    $"pzBoost={r.rangePZBoost:0.###}");
                if (++ind >= 3) break;
            }
        }
        catch { }
        try
        {
            foreach (var r in UnityEngine.Resources.FindObjectsOfTypeAll<MissileLauncherRangeIndicator>())
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                ModCore.Log.LogInfo($"STATS missileRange: upgradeBoost={r.rangeUpgradeBoost:0.###}");
                break;
            }
        }
        catch { }
        if (ind == 0) ModCore.Log.LogInfo("STATS sniperRange: no active indicator (build a sniper)");

        // Per-unit state. Move and build speed do not show here - time them
        // with measure:move / measure:build.
        int n = 0;
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try
            {
                if (!GameUtil.IsPlayerUnit(u)) continue;
                string name = u.GetDataName() ?? "?";
                // Case-INSENSITIVE: GetDataName() returns the lowercased data
                // name.
                if (!IsWatched(name)) continue;
                var pos = u.transform.position;
                var eff = EffectiveRange(u);

                // Fire Rate writes the effective reload into COOL_DOWN (proven:
                // fire-rate-writes-cool-down (docs/proven-requirements.json));
                // coolDown is the live countdown.
                string fire = "";
                try
                {
                    var c = u.TryCast<Cannon>();
                    if (c != null) fire = $" coolDown={c.coolDown}/{c.COOL_DOWN}";
                }
                catch { }

                // BuildBarCubes describes the bar, not remaining progress
                // (docs/developing.md); time a build with measure:build.
                string build = "";
                try { if (u.isBuilding) build = $" buildBarCubes={u.BuildBarCubes}"; }
                catch { }

                ModCore.Log.LogInfo(
                    $"STATS unit {name}: MYRANGE={(eff.HasValue ? eff.Value.ToString() : "n/a")} " +
                    $"RANGE={u.RANGE} rangeBoost={u.UPGRADE_RANGE_BOOST:0.###} ammo={u.ammo:0.##} " +
                    $"building={u.isBuilding}{build}{fire} pos=({pos.x:0.#},{pos.z:0.#})");
                if (++n >= 8) break;
            }
            catch { }
        }
        // Say so explicitly: printing nothing reads exactly like an empty map.
        if (n == 0)
            ModCore.Log.LogWarning(
                "STATS unit: none of " + string.Join("/", Watched) + " found on the map");
    }

    /// <summary>Every visible piece of UI text, with the object path that owns
    /// it, so an on-screen panel can be identified instead of guessed at.</summary>
    public static void UiText(string filter)
    {
        var texts = UnityEngine.Resources.FindObjectsOfTypeAll<TMPro.TMP_Text>();
        if (texts == null) { ModCore.Log.LogWarning("UI text: none found"); return; }
        int n = 0;
        foreach (var t in texts)
        {
            if (t == null) continue;
            try
            {
                if (!t.gameObject.activeInHierarchy) continue;
                string body = (t.text ?? "").Replace('\n', ' ').Trim();
                if (body.Length == 0) continue;
                if (!string.IsNullOrEmpty(filter)
                    && body.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                var path = t.gameObject.name;
                var tr = t.transform.parent;
                for (int up = 0; up < 4 && tr != null; up++) { path = tr.name + "/" + path; tr = tr.parent; }
                if (body.Length > 60) body = body.Substring(0, 60) + "...";
                ModCore.Log.LogInfo($"UI text: [{path}] \"{body}\"");
                if (++n >= 30) { ModCore.Log.LogInfo("UI text: ... truncated at 30"); break; }
            }
            catch { }
        }
        if (n == 0) ModCore.Log.LogInfo($"UI text: nothing active matched '{filter}'");
    }

    /// <summary>Hide the top-level object owning a piece of UI text.
    /// Test scaffolding for getting story panels out of a screenshot.</summary>
    public static void UiHide(string needle)
    {
        if (string.IsNullOrWhiteSpace(needle)) { ModCore.Log.LogWarning("UI hide: need text"); return; }
        var texts = UnityEngine.Resources.FindObjectsOfTypeAll<TMPro.TMP_Text>();
        if (texts == null) return;
        int hidden = 0;
        foreach (var t in texts)
        {
            if (t == null) continue;
            try
            {
                if (!t.gameObject.activeInHierarchy) continue;
                if ((t.text ?? "").IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                // Two levels up is the panel; the text itself is usually a child
                // of a layout row.
                var go = t.transform.parent?.parent?.gameObject ?? t.gameObject;
                go.SetActive(false);
                ModCore.Log.LogInfo($"UI hide: disabled '{go.name}'");
                hidden++;
            }
            catch { }
        }
        ModCore.Log.LogInfo($"UI hide: {hidden} object(s) hidden for '{needle}'");
    }

    /// <summary>Clear ADA's revealed messages, which is the banner across the
    /// top of the screen. ada:close only shuts the log panel.</summary>
    public static void ClearAda()
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("ADA clear: no GameSpace"); return; }
        try
        {
            var msgs = gs.adaMessages;
            if (msgs == null) { ModCore.Log.LogWarning("ADA clear: no adaMessages"); return; }
            msgs.ClearAllRevealedMessages();

            // Clearing the message LIST does not remove panels already on
            // screen: the mission's story text lives in ADATextBlockRow objects
            // that keep rendering, and they reappear as new messages fire. Hide
            // the rows too, or every screenshot has a wall of text across it.
            int rows = 0;
            foreach (var t in UnityEngine.Resources.FindObjectsOfTypeAll<TMPro.TMP_Text>())
            {
                if (t == null) continue;
                try
                {
                    if (!t.gameObject.activeInHierarchy) continue;
                    var tr = t.transform;
                    // Six levels: the banner's owner MessageArea sits four
                    // above its text (MessageArea/ControlRow/Buttons/Button/
                    // Text), one past what a 4-step walk reaches.
                    for (int up = 0; up < 6 && tr != null; up++)
                    {
                        // Two separate systems put story text on screen:
                        // ADATextBlockRow inside the A.D.A. log, and MessageArea
                        // for the dismissible banner. Hide both.
                        if (tr.name.StartsWith("ADATextBlockRow", StringComparison.Ordinal)
                            || tr.name.StartsWith("MessageArea", StringComparison.Ordinal))
                        {
                            tr.gameObject.SetActive(false);
                            rows++;
                            break;
                        }
                        tr = tr.parent;
                    }
                }
                catch { }
            }
            ModCore.Log.LogInfo($"ADA clear: revealed messages cleared, {rows} story panel(s) hidden");
        }
        catch (Exception e) { ModCore.Log.LogWarning($"ADA clear failed: {e.Message}"); }
    }

    /// <summary>Per-unit numbers the upgrades are supposed to move (RANGE vs
    /// MYRANGE: see EffectiveRange). ernDocked and CAN_ERN sit alongside because
    /// the question is also "did it change only for units with an ERN in
    /// them".</summary>
    public static void Units(string filter)
    {
        var gs = GameSpace.instance;
        if (gs == null) { ModCore.Log.LogWarning("UPGRADE units: no GameSpace"); return; }

        int n = 0;
        foreach (var u in gs.units)
        {
            if (u == null) continue;
            try
            {
                if (!GameUtil.IsPlayerUnit(u)) continue;
                string name = u.GetDataName() ?? "?";
                if (!string.IsNullOrEmpty(filter)
                    && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                int range = -1, cost = -1;
                float boost = -1f, ammo = -1f, maxAmmo = -1f;
                bool docked = false, canErn = false;
                try { range = u.RANGE; } catch { }
                var eff = EffectiveRange(u);
                string myRangeText = eff.HasValue ? $" MYRANGE={eff.Value}" : " MYRANGE=n/a";
                try { boost = u.UPGRADE_RANGE_BOOST; } catch { }
                try { cost = u.BUILD_COST; } catch { }
                try { ammo = u.ammo; } catch { }
                try { maxAmmo = u.MAX_AMMO; } catch { }
                try { docked = u.ernDocked; } catch { }
                try { canErn = u.CAN_ERN; } catch { }

                ModCore.Log.LogInfo(
                    $"UPGRADE unit {name.PadRight(16)} RANGE={range}{myRangeText} rangeBoost={boost:0.##} " +
                    $"buildCost={cost} ammo={ammo:0.#}/{maxAmmo:0.#} ernDocked={docked} canERN={canErn}");
                n++;
                if (n >= 40) { ModCore.Log.LogInfo("UPGRADE units: ... truncated at 40"); break; }
            }
            catch { }
        }
        if (n == 0) ModCore.Log.LogInfo($"UPGRADE units: nothing matched '{filter}'");
    }
}
