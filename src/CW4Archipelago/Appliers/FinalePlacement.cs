using System.Collections.Generic;
using CW4Archipelago.Core;
using UnityEngine;

namespace CW4Archipelago.Appliers;

/// <summary>
/// Brings the stranded planet - the twentieth slot of the spiral, "Ever After"
/// in vanilla - onto the visible part of the Farsite level select.
///
/// Vanilla parks that slot far off the spiral with no line drawn to it, so a
/// player never finds it; under Archipelago it holds a mission with checks.
/// proven: ever-after-parked-off-map (docs/proven-requirements.json); see
/// docs/research-findings.md, "Ever After (story20) is parked off the galaxy
/// map".
///
/// So move it onto the map and draw the connection. It hangs off the anchor
/// (slot 18, Wallis in vanilla) rather than Founders, and to the anchor's
/// RIGHT, because Founders is the finale and the designer asked for a side
/// branch (docs/design/mission-requirements-worksheet.md, mission 20 notes).
///
/// A transform write and one line object on a menu screen, plus hiding the
/// tutorial planet (HideTutorial, story0). None of it changes an unlock, an
/// objective or mission content; clicking the moved planet launches the mission
/// on that slot exactly as before.
/// </summary>
public sealed class FinalePlacement
{
    /// <summary>The SLOT parked off the map - the twentieth position in the
    /// spiral, which vanilla builds for Ever After. A SLOT rather than a mission,
    /// because with the SPAN Experiments mixed in the twentieth position can hold
    /// any mission at all and it is still the position that is stranded.</summary>
    private const int Stranded = 20;

    /// <summary>The slot it hangs off - the eighteenth position, Wallis in
    /// vanilla. Not the nineteenth: Founders is the goal mission, and the
    /// stranded planet is a side branch rather than what follows it.</summary>
    private const int Anchor = 18;

    /// <summary>How far off the cluster a planet must be before we treat it as
    /// stranded. The campaign spans about 20 units, so anything beyond this is
    /// unambiguous - and the test means a patched or modded map that already
    /// places slot 20 near the spiral is left alone.</summary>
    private const float StrandedDistance = 30f;

    /// <summary>Directions sampled around the anchor (slot 18) when choosing the
    /// new spot. Fixed count and fixed starting angle, so the placement is deterministic:
    /// the planet must not wander between launches.</summary>
    private const int Samples = 24;

    private bool _placed;

    /// <summary>The line LinkAnchorTo made, null when there is none, and the two
    /// planets it joins.</summary>
    private SpanNetworkPlanetLine? _branch;
    private SpanNetworkPlanet? _anchor, _moved;

    /// <summary>Re-run per visit to the map: the planets are rebuilt with the
    /// scene, so a flag that survived it would skip the move on the second
    /// visit.</summary>
    public void OnSceneChanged()
    {
        _placed = false;
        _branch = null;
        _anchor = _moved = null;
    }

    public void Apply()
    {
        if (ModCore.CurrentScene != "Galaxy")
            return;
        if (_placed)
        {
            RestoreBranch();
            return;
        }

        var planets = UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanet>();
        if (planets == null || planets.Length == 0)
            return;

        // By slot, not by guid: SpiralRoster may already have rewritten every
        // guid on the map (see Stranded).
        SpanNetworkPlanet? finale = null;
        SpanNetworkPlanet? anchor = null;
        var others = new List<SpanNetworkPlanet>();
        foreach (var p in planets)
        {
            if (!GameUtil.IsAlive(p))
                continue;
            int slot = SpiralRoster.SlotOf(p);
            if (slot == Stranded) { finale = p; continue; }
            if (slot == Anchor) anchor = p;
            others.Add(p);
        }

        // Nothing to do until the whole map exists: placing against a partial
        // set would pick a spot that is free only because its neighbours have
        // not spawned yet.
        if (finale == null || anchor == null || others.Count < 2)
            return;

        var finalePos = LocalOf(finale);
        var anchorPos = LocalOf(anchor);
        if (Flat(finalePos - anchorPos).magnitude < StrandedDistance)
        {
            _placed = true;   // already reachable - leave the map alone
            return;
        }

        float radius = NearestNeighbourDistance(anchorPos, others);
        var target = FreestSpotAround(anchorPos, radius, others);

        try { finale.transform.localPosition = new Vector3(target.x, finalePos.y, target.z); }
        catch { return; }

        _anchor = anchor;
        _moved = finale;
        _branch = LinkAnchorTo(anchor, finale);
        HideTutorial(others);

        _placed = true;
        ModCore.Log.LogInfo(
            $"AP: moved slot {Stranded} ('{TrackerView.TitleOf(finale)}') " +
            $"from ({finalePos.x:0.0},{finalePos.z:0.0}) to ({target.x:0.0},{target.z:0.0}), " +
            $"beside slot {Anchor} ('{TrackerView.TitleOf(anchor)}')");
    }

    /// <summary>Draw the branch line again when the game has removed it: redrawing
    /// a planet, as an unlock does, deletes every line under it and rebuilds only
    /// the ones the game knows. Runs every frame on the map, so it is one liveness
    /// test until that happens; a failed attempt leaves _branch null and is not
    /// repeated.</summary>
    private void RestoreBranch()
    {
        if (_branch is null || GameUtil.IsAlive(_branch))
            return;
        _branch = null;
        if (GameUtil.IsAlive(_anchor) && GameUtil.IsAlive(_moved))
            _branch = LinkAnchorTo(_anchor!, _moved!);
    }

    /// <summary>Hide the tutorial planet.
    ///
    /// story0 ("09 Leo, 266") is not part of the randomizer - the missions are
    /// the twenty spiral slots - so leaving it on the map only invites a player to spend
    /// time on a level that unlocks nothing and sends no check.</summary>
    private static void HideTutorial(List<SpanNetworkPlanet> planets)
    {
        string tutorial = "story0";
        foreach (var p in planets)
        {
            string guid = GuidOf(p);
            if (guid != tutorial)
                continue;
            try
            {
                if (p.gameObject.activeSelf)
                {
                    p.gameObject.SetActive(false);
                    ModCore.Log.LogInfo("AP: hid the tutorial planet (story0) - not part of the randomizer");
                }
            }
            catch { }
            return;
        }
    }

    /// <summary>Give the anchor a line to the moved planet.
    ///
    /// Vanilla draws no line for this link, so one is created under the
    /// anchor's lineContainer, in LOCAL space from the origin to the
    /// neighbour's offset (SpanNetworkPlanet.lines is empty; the real lines
    /// are lineContainer children). See docs/research-findings.md, "Ever After
    /// (story20) is parked off the galaxy map".
    /// </summary>
    private static SpanNetworkPlanetLine? LinkAnchorTo(SpanNetworkPlanet anchor, SpanNetworkPlanet finale)
    {
        try
        {
            Transform container;
            try { container = anchor.lineContainer; } catch { return null; }
            if (container == null)
                return null;

            // Local offset, matching how every other line is built.
            var offset = Flat(finale.transform.localPosition - anchor.transform.localPosition);

            // ALWAYS add a line; never re-point one that is already there:
            // the anchor must keep its line to slot 19 and point at BOTH. Called
            // only when the branch line is missing, so lines do not stack.
            GameObject prefab;
            try { prefab = anchor.linePrefab; } catch { return null; }
            if (prefab == null)
                return null;

            var go = UnityEngine.Object.Instantiate(prefab, container, false);
            var made = go.GetComponent<SpanNetworkPlanetLine>();
            if (made == null)
                return null;
            made.SetEnd(offset);
            MatchLineAppearance(made, container);
            return made;
        }
        catch { return null; }
    }

    /// <summary>Make the new line look like the map's other lines.
    ///
    /// A freshly instantiated prefab keeps its authoring colours, which read as
    /// a different kind of link entirely - the one line on the map that looks
    /// wrong, and it would be our doing. Copy the appearance from a line the
    /// game built rather than hard-coding colours, so it follows the map's own
    /// state and any future theme change.
    ///
    /// The copy is a snapshot: it does not re-tint later if the game recolours
    /// the chain. Acceptable because the map is rebuilt on every visit and the
    /// copy is taken fresh each time.</summary>
    private static void MatchLineAppearance(SpanNetworkPlanetLine made, Transform ownContainer)
    {
        try
        {
            var target = made.lineRenderer;
            if (target == null)
                return;

            foreach (var other in UnityEngine.Object.FindObjectsOfType<SpanNetworkPlanetLine>())
            {
                if (other == null || other.Pointer == made.Pointer)
                    continue;
                // Skip anything under our own container - that is only ever the
                // line we just made.
                try { if (other.transform.parent != null && other.transform.parent.Pointer == ownContainer.Pointer) continue; }
                catch { }

                var src = other.lineRenderer;
                if (src == null)
                    continue;

                try { target.sharedMaterial = src.sharedMaterial; } catch { }
                try { target.colorGradient = src.colorGradient; } catch { }
                try { target.startColor = src.startColor; } catch { }
                try { target.endColor = src.endColor; } catch { }
                try { target.startWidth = src.startWidth; } catch { }
                try { target.endWidth = src.endWidth; } catch { }
                return;
            }
        }
        catch { }
    }

    /// <summary>Spacing to use for the new planet, taken from the map itself
    /// rather than a constant, so it sits at the same distance the campaign
    /// already uses.</summary>
    private static float NearestNeighbourDistance(Vector3 from, List<SpanNetworkPlanet> others)
    {
        float best = float.MaxValue;
        foreach (var p in others)
        {
            var d = Flat(LocalOf(p) - from).magnitude;
            if (d > 0.01f && d < best)
                best = d;
        }
        return best == float.MaxValue ? 4f : best;
    }

    /// <summary>The point on a circle around the anchor that is furthest from
    /// every other planet - the campaign is a tight inward spiral, so the gap
    /// beside a planet has to be found rather than assumed.
    ///
    /// Only the right-hand half of the circle is considered: local +x is screen
    /// right (measured against the live map), and the branch is asked to sit to
    /// the right of the anchor rather than wherever happens to be emptiest.</summary>
    private static Vector3 FreestSpotAround(Vector3 anchor, float radius, List<SpanNetworkPlanet> others)
    {
        var best = anchor + new Vector3(radius, 0f, 0f);
        float bestClearance = -1f;

        for (int i = 0; i < Samples; i++)
        {
            // Sweep -80 to +80 degrees about +x, so every candidate is to the right.
            float angle = (-80f + i * (160f / (Samples - 1))) * Mathf.Deg2Rad;
            var candidate = anchor + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);

            float clearance = float.MaxValue;
            foreach (var p in others)
            {
                var d = Flat(LocalOf(p) - candidate).magnitude;
                if (d < clearance)
                    clearance = d;
            }
            if (clearance > bestClearance)
            {
                bestClearance = clearance;
                best = candidate;
            }
        }
        return best;
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    private static Vector3 LocalOf(SpanNetworkPlanet p)
    {
        try { return p.transform.localPosition; }
        catch { return Vector3.zero; }
    }

    private static string GuidOf(SpanNetworkPlanet p)
    {
        try { return p.planetGUID ?? ""; }
        catch { return ""; }
    }
}
