using CW4Archipelago.Core;

namespace CW4Archipelago.Appliers;

/// <summary>
/// Fires a trap when its item arrives.
///
/// Two rules shape this:
///
/// FIRE ONCE. Reconnecting re-delivers the whole received-items list, so firing
/// on the receive event alone would replay every trap the player has ever been
/// sent. Progress is a persisted high-water mark over the received list instead,
/// which also survives quitting and reloading.
///
/// FIRE IN A MISSION. A trap received at the menu has nothing to act on - a
/// spore strike with no map is simply lost. Those wait until the next mission
/// has a placed rift lab, then fire one per frame.
/// </summary>
public sealed class TrapApplier
{
    public void Tick()
    {
        var gs = GameSpace.instance;
        if (gs == null || GameSpace.editMode)
            return;                      // no mission: hold the queue
        if (gs.commandBase == null)
            return;                      // no rift lab placed yet (a campaign mission starts with it in hand)

        var state = ModCore.Client.State;
        if (state.TrapsApplied >= state.ReceivedItems.Count)
            return;

        // One per frame, so each effect gets its own call and log line.
        var item = state.ReceivedItems[state.TrapsApplied];
        state.TrapsApplied++;

        // Boons share TrapsApplied deliberately (see BoonRules). Checked BEFORE
        // the trap test, which returns for anything that is not a trap.
        if (BoonRules.IsBoon(item))
        {
            ModCore.Log.LogInfo($"BOON: {item}");
            FireBoon(item);
            return;
        }

        if (!TrapRules.IsTrap(item))
            return;

        ModCore.Log.LogInfo($"TRAP: {item}");
        Fire(item);
    }

    private static void FireBoon(string item)
    {
        // Surges are prefix-matched rather than listed, because there is one
        // per upgrade and the upgrade order lives in ErnUpgradeRules.
        int surge = BoonRules.SurgeIndex(item);
        if (surge >= 0) { ErnUpgrades.StartSurge(surge); return; }

        switch (item)
        {
            case BoonRules.AmmoResupply: BoonEffects.Resupply(); return;
            // 0 means "use the tuned default fraction", same convention the
            // traps use for their amounts.
            case BoonRules.EnergyCache: BoonEffects.EnergyCache(0f); return;
            case BoonRules.FieldShield: BoonEffects.Shield(); return;
            // Grants every ware the factory has a channel for; see
            // BoonRules.ResourceCache for why this is one item, not one per ware.
            case BoonRules.ResourceCache: BoonEffects.ResourceCache(); return;
        }
    }

    private static void Fire(string item)
    {
        // 0 means "use the tuned default", which is what the feasibility spike
        // calibrated against the game's own values.
        switch (item)
        {
            case TrapRules.SporeStrike: TrapEffects.SporeStrikeBuilding(0, 0); return;
            case TrapRules.SporeScatter: TrapEffects.SporeStrikeScatter(0, 0); return;
            case TrapRules.RiftBreach: TrapEffects.Creep(0, 0); return;
            case TrapRules.EnergyDrain: TrapEffects.Energy(0f); return;
            case TrapRules.UnitStun: TrapEffects.Stun(0f); return;
            case TrapRules.AmmoDrain: TrapEffects.Drain(); return;
        }
    }
}
