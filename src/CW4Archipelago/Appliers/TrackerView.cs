using System;
using System.Collections.Generic;
using System.Linq;
using CW4Archipelago.Core;
using HarmonyLib;
using UnityEngine;

namespace CW4Archipelago.Appliers;

/// <summary>
/// Drives the mission-map planets from AP state: locked planets keep the
/// native "?" display, unlocked planets show objective glyphs colored by the
/// Archipelago tracker convention (red/yellow/green/grey). Completion is
/// answered from checked locations by patching FakeIsMissionObjectiveComplete.
/// </summary>
public sealed class TrackerView
{
    // AP/PopTracker colors.
    private static readonly Color Red = new(0.90f, 0.32f, 0.30f, 1f);      // not reachable
    private static readonly Color Yellow = new(0.95f, 0.85f, 0.30f, 1f);   // reachable, out of logic
    private static readonly Color Green = new(0.32f, 0.90f, 0.38f, 1f);    // reachable, in logic
    private static readonly Color Grey = new(0.58f, 0.58f, 0.62f, 1f);     // finished

    // Populated by the scan; read by the Harmony patch. planetGUID -> mission.
    internal static readonly Dictionary<string, int> GuidToMission = new();

    /// <summary>Set by Invalidate; the only thing checked per frame.</summary>
    private volatile bool _dirty = true;

    /// <summary>CW4's objective slot 5 is Custom - the finale's "End the
    /// Beginning", which the mission-count gate blocks.</summary>
    private const int CustomObjectiveIndex = 5;

    // Cached while the map is open: the planets, and each planet's objective
    // markers. A planet's entry is dropped whenever its markers change
    // (DropMarkerCache on Refresh, and ReconcileGlyphs).
    private SpanNetworkPlanet[]? _planets;
    private readonly Dictionary<IntPtr, SpanNetworkPlanetObjective[]> _markers = new();

    public static Color StatusColor(TrackerStatus status) => status switch
    {
        TrackerStatus.Locked => Red,
        TrackerStatus.OutOfLogic => Yellow,
        TrackerStatus.Done => Grey,
        _ => Green,
    };

    /// <summary>Forget one planet's cached marker array, because its children
    /// have changed. Called when the game refreshes a planet, which appends new
    /// markers.</summary>
    internal void DropMarkerCache(SpanNetworkPlanet p)
    {
        if (p == null) return;
        try { _markers.Remove(p.Pointer); } catch { }
    }

    /// <summary>Mark the map as needing a repaint. Safe to call from any thread:
    /// it only sets a bool, and all Unity work happens in ApplyTints on the main
    /// thread.</summary>
    public void Invalidate() => _dirty = true;

    /// <summary>Called from LateUpdate, but does NOTHING unless Invalidate was
    /// called. SpanStartPatch and PlanetRefreshPatch drive repaints, so the
    /// per-frame cost is one bool test; tools/eventdriven-test.sh asserts zero
    /// LOGGED scans on the menu. See docs/developing.md "The audit was measured,
    /// not just reasoned".</summary>
    public void ApplyTints()
    {
        if (!_dirty)
            return;
        _dirty = false;

        if (ModCore.CurrentScene != "Galaxy")
        {
            _planets = null;          // planets die with the scene
            _markers.Clear();
            return;
        }

        // Searched for once, after Span.Start tells us the map opened, not
        // every frame.
        if (_planets == null || _planets.Length == 0 || !GameUtil.IsAlive(_planets[0]))
        {
            _planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
            _markers.Clear();
            // Logged so the claim is checkable at runtime rather than asserted.
            if (_planets != null && _planets.Length > 0)
                ModCore.Log.LogInfo($"TRACKER: scanned the map ({_planets.Length} planets)");
        }
        var planets = _planets;
        if (planets == null || planets.Length == 0)
            return;

        var state = ModCore.Client.State;
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p))
                continue;
            Paint(p, state);
        }
    }

    /// <summary>Everything one planet needs: unlock flag, visuals, glyph colours.
    /// Shared by the full repaint and by the Refresh patch, so the game cannot
    /// leave a planet in a state we did not choose.</summary>
    internal void Paint(SpanNetworkPlanet p, SlotState state)
    {
        int mission = ResolveMission(p);
        if (mission == 0)
            return;

        bool unlocked = MissionRules.IsUnlocked(state, mission);
        try
        {
            if (p.forceUnlocked != unlocked)
            {
                p.forceUnlocked = unlocked;
                // Refresh re-enters this method through the patch, which is
                // where the visuals below get re-applied.
                try { p.Refresh(); } catch { }
            }
        }
        catch { }

        // Mutually-exclusive visuals: locked = only the "?", unlocked = only the
        // sphere plus coloured glyphs.
        SetVisuals(p, unlocked);
        if (unlocked)
        {
            ReconcileGlyphs(p, mission, state);
            ColorGlyphs(p, mission, state);
        }
    }

    private static void SetVisuals(SpanNetworkPlanet p, bool unlocked)
    {
        try { if (p.lockedPlanet != null) p.lockedPlanet.gameObject.SetActive(!unlocked); } catch { }
        try { if (p.planet != null) p.planet.gameObject.SetActive(unlocked); } catch { }
        try { if (p.objectiveContainer != null) p.objectiveContainer.gameObject.SetActive(unlocked); } catch { }
    }

    /// <summary>Spacing between objective icons, in the container's local units:
    /// icon k sits at x = GlyphSpacing * k. proven:
    /// objective-marker-setter-retextures (docs/proven-requirements.json)</summary>
    private const float GlyphSpacing = 0.55f;

    /// <summary>Name given to the markers we add, so a later pass recognises its
    /// own work instead of cloning a second one.</summary>
    private const string AddedGlyphName = "APObjectiveGlyph";

    /// <summary>Make the planet's icon set match the objective slots that have
    /// checks in this slot, or before a server has said, the slots the mission
    /// contains (MissionRules.ExpectedObjectiveIndices).
    ///
    /// The map draws the MAP FILE's authored markers, which can differ from the
    /// mission's real objectives (Farsite). Driven by the locations, so it is a
    /// no-op wherever the game already agrees. Writing `objective` re-textures a
    /// marker (proven: objective-marker-setter-retextures
    /// (docs/proven-requirements.json)), a clone keeps its source's position so
    /// position is always written, and the game's Refresh appends duplicate
    /// markers that this hides (proven: planet-refresh-appends-markers). Runs
    /// from Paint, never per frame. See docs/developing.md "The icon set, not
    /// just its colour".</summary>
    private void ReconcileGlyphs(SpanNetworkPlanet p, int mission, SlotState state)
    {
        var want = MissionRules.ExpectedObjectiveIndices(state, mission);
        if (want.Count == 0)
            return;   // the mission has no known objectives; leave the map alone

        Transform container;
        try { container = p.objectiveContainer; } catch { return; }
        if (container == null)
            return;

        // includeInactive MUST be true: markers this method hid on a previous
        // pass must be found again to be reused.
        SpanNetworkPlanetObjective[] markers;
        try { markers = container.GetComponentsInChildren<SpanNetworkPlanetObjective>(true); }
        catch { return; }
        if (markers == null || markers.Length == 0)
            return;

        // Already correct? Then touch nothing. This is the case on most
        // planets, and it keeps the common path to a handful of field reads.
        if (Matches(markers, want, mission))
            return;

        var live = new List<SpanNetworkPlanetObjective>();
        foreach (var m in markers)
            if (GameUtil.IsAlive(m))
                live.Add(m);
        if (live.Count == 0)
            return;

        // The first want.Count markers become the icons we want, in order; any
        // beyond that are surplus (vanilla extras, or Refresh's duplicates) and
        // get hidden rather than destroyed - the game owns them, and hiding is
        // reversible.
        for (int k = 0; k < want.Count; k++)
        {
            SpanNetworkPlanetObjective slot;
            if (k < live.Count)
            {
                slot = live[k];
            }
            else
            {
                var made = CloneGlyph(live[0], container);
                if (made == null)
                    break;      // could not clone; the icons placed so far still stand
                slot = made;
                live.Add(made);
            }
            Configure(slot, mission, want[k], k);
        }
        for (int k = want.Count; k < live.Count; k++)
        {
            try { live[k].gameObject.SetActive(false); } catch { }
        }

        // This planet's markers just changed; drop its cached array.
        _markers.Remove(p.Pointer);
        ModCore.Log.LogInfo(
            $"TRACKER: reconciled {MissionRules.Specifier(mission)} icons to " +
            $"[{string.Join(",", want)}] ({live.Count} markers present)");
    }

    /// <summary>Whether the active markers are already exactly the wanted slots,
    /// in order. Cheap enough to run on every paint of every planet.</summary>
    private static bool Matches(SpanNetworkPlanetObjective[] markers, List<int> want, int mission)
    {
        int seen = 0;
        foreach (var m in markers)
        {
            if (!GameUtil.IsAlive(m)) continue;
            bool active;
            try { active = m.gameObject.activeSelf; } catch { continue; }
            if (!active) continue;              // hidden surplus is fine
            int obj;
            try { obj = m.objective; } catch { return false; }
            if (seen >= want.Count || obj != ObjectiveIcons.DisplayObjective(mission, want[seen]))
                return false;
            seen++;
        }
        return seen == want.Count;
    }

    /// <summary>Point one marker at an objective slot and put it where the game
    /// would have put it. Writing `objective` is what changes the icon.</summary>
    private static void Configure(SpanNetworkPlanetObjective m, int mission, int objective, int ordinal)
    {
        // Draw the ALIASED index (ObjectiveIcons.IconAlias). ColorGlyphs inverts
        // this when it reads the marker back.
        int drawn = ObjectiveIcons.DisplayObjective(mission, objective);
        try { if (!m.gameObject.activeSelf) m.gameObject.SetActive(true); } catch { }
        try { if (m.objective != drawn) m.objective = drawn; } catch { }
        try { m.transform.localPosition = new Vector3(GlyphSpacing * ordinal, 0f, 0f); } catch { }
    }

    /// <summary>Add one more marker to a planet that has fewer than it needs.
    ///
    /// Clones a marker the game itself built - they are all
    /// SpanNetworkPlanetObjective(Clone) already, so this is the same operation
    /// the game performs - following the Instantiate pattern FinalePlacement uses
    /// for the extra connector line: parent at instantiation, configure after.
    /// The clone shares the source's material instance, so it is given its own;
    /// otherwise a later colour write would tint both.</summary>
    private static SpanNetworkPlanetObjective? CloneGlyph(SpanNetworkPlanetObjective source, Transform container)
    {
        try
        {
            var go = UnityEngine.Object.Instantiate(source.gameObject, container, false);
            go.name = AddedGlyphName;
            var made = go.GetComponent<SpanNetworkPlanetObjective>();
            if (made == null)
            {
                UnityEngine.Object.Destroy(go);   // ours, never the game's
                return null;
            }
            try
            {
                var mr = go.GetComponent<MeshRenderer>();
                mr.material = new Material(mr.material);
            }
            catch { }
            return made;
        }
        catch (Exception e)
        {
            ModCore.Log.LogWarning($"TRACKER: could not add an objective icon: {e.Message}");
            return null;
        }
    }

    private void ColorGlyphs(SpanNetworkPlanet p, int mission, SlotState state)
    {
        Transform container;
        try { container = p.objectiveContainer; } catch { return; }
        if (container == null)
            return;
        // Cached: GetComponentsInChildren allocates and walks the hierarchy. The
        // entry is dropped whenever this planet's markers change.
        SpanNetworkPlanetObjective[]? markers;
        if (!_markers.TryGetValue(p.Pointer, out markers) || markers == null)
        {
            markers = container.GetComponentsInChildren<SpanNetworkPlanetObjective>(true);
            if (markers == null)
                return;
            _markers[p.Pointer] = markers;
        }
        foreach (var m in markers)
        {
            if (!GameUtil.IsAlive(m))
                continue;
            int drawnIndex;
            try { drawnIndex = m.objective; } catch { continue; }
            if (drawnIndex < 0 || drawnIndex >= MissionRules.ObjectiveTypes.Length)
                continue;
            // Undo the cosmetic alias: a totem icon on Farsite stands for its
            // Custom check, and colouring it from Farsite's (nonexistent) totem
            // locations would leave it permanently green.
            int objIndex = ObjectiveIcons.LogicalObjective(mission, drawnIndex);
            // One marker stands for every instance of that objective, so
            // aggregate them.
            var locations = MissionRules.LocationsForObjective(state, mission, objIndex);

            TrackerStatus status;
            if (mission == MissionRules.FinalMission
                && objIndex == CustomObjectiveIndex
                && !MissionRules.FinaleCounts(state))
            {
                // The finale's custom objective is what the mission-count gate
                // blocks, so it reads as not-reachable until the gate opens.
                // Only that marker: the other objectives' checks are
                // collectable, except the neutron reactor's own Nullify check
                // (see FinaleLock), and colouring them red would be a lie.
                status = TrackerStatus.Locked;
            }
            else if (locations.Count == 0)
            {
                // A marker that stands for no location in this slot (no server
                // yet, or an objective this seed excludes) takes the mission's
                // overall status, so every visible icon is one of the four
                // tracker colours rather than the game's own green.
                status = TrackerRules.MissionStatus(state, mission);
            }
            else
            {
                status = TrackerRules.Aggregate(
                    locations.Select(l => TrackerRules.LocationStatus(state, mission, l)));
            }
            var color = StatusColor(status);
            try { m.GetComponent<MeshRenderer>().material.SetColor("_color", color); }
            catch { }
        }
    }

    private static int ResolveMission(SpanNetworkPlanet p)
    {
        string title = TitleOf(p);
        string guid = "";
        try { guid = p.planetGUID ?? ""; } catch { }
        int mission = MissionByTitle(title);
        if (mission != 0 && !string.IsNullOrEmpty(guid))
            GuidToMission[guid] = mission;
        return mission;
    }

    /// <summary>Planet title: the TextMeshPro label (map_title is blank on the map).</summary>
    internal static string TitleOf(SpanNetworkPlanet p)
    {
        try { if (p.title != null && !string.IsNullOrEmpty(p.title.text)) return p.title.text.Trim(); }
        catch { }
        try { return (p.map_title ?? "").Trim(); }
        catch { return ""; }
    }

    internal static int MissionByTitle(string title)
    {
        if (string.IsNullOrEmpty(title))
            return 0;
        foreach (var kv in MissionRules.Titles)
            if (kv.Value == title)
                return kv.Key;
        return 0;
    }
}

/// <summary>
/// The mission map just opened, so the planets now exist.
///
/// Span is the map's own controller and its Start runs when the panel opens.
/// The Galaxy scene is both the menu and the map, so this is the cheap signal
/// that the planets are there.
/// </summary>
[HarmonyPatch(typeof(Span), nameof(Span.Start))]
public static class SpanStartPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        try { ModCore.InvalidateTracker(); }
        catch { }
    }
}

/// <summary>
/// The game repainted a planet, so re-apply our version - to the WHOLE map.
///
/// SpanNetworkPlanet.Refresh rebuilds a planet's display from the player's
/// vanilla save, which would re-show spheres for missions Archipelago has locked.
/// The whole map is repainted because refreshing one planet also reveals its
/// neighbours (proven: planet-refresh-repaints-neighbours
/// (docs/proven-requirements.json)). Refresh runs a couple of dozen times per
/// visit to the map, not per frame. See docs/developing.md "The flashing
/// planet: one hook was not enough".
/// </summary>
[HarmonyPatch(typeof(SpanNetworkPlanet), nameof(SpanNetworkPlanet.Refresh))]
public static class PlanetRefreshPatch
{
    /// <summary>Guards against recursion: Paint may call Refresh, which lands
    /// back here.</summary>
    private static bool _painting;

    [HarmonyPostfix]
    public static void Postfix(SpanNetworkPlanet __instance)
    {
        if (_painting)
            return;
        try
        {
            _painting = true;
            // Refresh APPENDS markers to the objective container without
            // clearing it, so this planet's cached marker array is now short by
            // however many it just added.
            ModCore.DropPlanetMarkerCache(__instance);
            // This planet now; its neighbours on the next LateUpdate.
            //
            // This terminates: Paint calls Refresh only when a planet's
            // forceUnlocked actually CHANGES. A Refresh from inside this postfix
            // is swallowed by the guard; one from the LateUpdate sweep comes back
            // here and schedules one more sweep, which finds nothing left to
            // change. So the worst case is one extra repaint frame, not a loop.
            ModCore.RepaintPlanet(__instance);
            ModCore.InvalidateTracker();
        }
        catch { }
        finally { _painting = false; }
    }
}

/// <summary>
/// Swallows clicks on a locked planet so the mission popup (with its
/// non-functional Play button) never opens. Unlocked planets click normally.
/// </summary>
[HarmonyPatch(typeof(SpanNetworkPlanet), nameof(SpanNetworkPlanet.OnPointerClick))]
public static class PlanetClickPatch
{
    [HarmonyPrefix]
    public static bool Prefix(SpanNetworkPlanet __instance)
    {
        try
        {
            var title = TrackerView.TitleOf(__instance);
            var mission = TrackerView.MissionByTitle(title);
            if (mission == 0)
                return true;   // not one of ours (e.g. the tutorial) - native behavior
            if (!MissionRules.IsUnlocked(ModCore.Client.State, mission))
            {
                ModCore.Log.LogInfo($"PLANET CLICK IGNORED: '{title}' locked");
                return false;  // skip the native click -> no popup
            }
        }
        catch { }
        return true;
    }
}

/// <summary>
/// Answers the map's display-time completion query from AP checked-state so the
/// native completion indicators reflect the multiworld, not local save data.
///
/// An objective is complete when every one of its locations is checked
/// (MissionRules.TryObjectiveComplete). tools/objective-complete-test.sh
/// asserts it.
/// </summary>
[HarmonyPatch(typeof(SpanNetworkPlanet), nameof(SpanNetworkPlanet.FakeIsMissionObjectiveComplete))]
public static class FakeCompletePatch
{
    [HarmonyPrefix]
    public static bool Prefix(string guid, int obj, ref bool __result)
    {
        if (!TrackerView.GuidToMission.TryGetValue(guid ?? "", out var mission))
            return true;   // unknown planet -> let the game answer
        if (obj < 0 || obj >= MissionRules.ObjectiveTypes.Length)
            return true;
        if (!MissionRules.TryObjectiveComplete(ModCore.Client.State, mission, obj, out var complete))
            return true;   // non-tracked objective -> native behavior
        __result = complete;
        return false;
    }
}
