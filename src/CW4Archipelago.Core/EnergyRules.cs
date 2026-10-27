using System;

namespace CW4Archipelago.Core;

/// <summary>
/// Turns received energy upgrades into the two numbers the game actually uses.
///
/// Both levers live on the rift lab, which is the only place CW4 exposes the
/// energy economy (proven: energy-store-is-riftlab-ammo
/// (docs/proven-requirements.json)):
///
///   storage    -> commandBase.MAX_AMMO   the ceiling construction draws from
///   generation -> commandBase.ammo       added per second
///
/// A unit under construction draws from that store (proven:
/// construction-draws-from-store (docs/proven-requirements.json)), so a higher
/// ceiling is more building before a stall.
///
/// The item names carry no amounts (item ids must be identical across every
/// yaml); the amounts arrive in slot_data (SlotData) and are passed in here.
/// </summary>
public static class EnergyRules
{
    public const string StorageItem = "Progressive Energy Storage";
    public const string GenerationItem = "Progressive Base Generation";

    public static int Count(SlotState state, string item)
    {
        if (state == null) return 0;
        int n = 0;
        foreach (var received in state.ReceivedItems)
            if (string.Equals(received, item, StringComparison.Ordinal))
                n++;
        return n;
    }

    /// <summary>Total storage bonus, added to the rift lab's MAX_AMMO.
    ///
    /// The settings are the MAXIMUM and the COPY COUNT THAT REACHES IT, so each
    /// copy is worth maxTotal/copiesForMax and the last lands exactly on the
    /// maximum - no copy is ever dead.</summary>
    public static float StorageBonus(SlotState state, int maxTotal, int copiesForMax)
        => Bonus(Count(state, StorageItem), maxTotal, copiesForMax);

    /// <summary>Total generation bonus, in energy per second, added to the rift
    /// lab's ammo every frame, scaled by frame time (EnergyGranter). Same shape
    /// as StorageBonus.</summary>
    public static float GenerationBonus(SlotState state, int maxTotal, int copiesForMax)
        => Bonus(Count(state, GenerationItem), maxTotal, copiesForMax);

    /// <summary>maxTotal * min(held, copiesForMax) / copiesForMax.
    ///
    /// Integer settings, exact at the cap, and monotonic in between. Nothing
    /// below zero and nothing above the maximum, whatever a hand-edited yaml
    /// asks for.</summary>
    private static float Bonus(int held, int maxTotal, int copiesForMax)
    {
        if (held <= 0 || maxTotal <= 0 || copiesForMax <= 0) return 0f;
        if (held > copiesForMax) held = copiesForMax;
        return (float)maxTotal * held / copiesForMax;
    }
}
