using System;
using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;

namespace CW4Archipelago;

[BepInPlugin("com.droha.cw4archipelago", "CW4 Archipelago", Plugin.Version)]
public class Plugin : BasePlugin
{
    /// <summary>The one place in C# this plugin's version is written;
    /// [BepInPlugin] reads it. Must equal the csproj Version and world_version in
    /// apworld/cw4/archipelago.json; tools/package-release.ps1 and CI's version
    /// job refuse a mismatch.</summary>
    public const string Version = "0.2.4";

    public override void Load()
    {
        // Log the BUILD, not just the version: the SDK stamps
        // AssemblyInformationalVersion as "<version>+<commit sha>", and a local
        // `dotnet build` claims the same version as the release. Only the short
        // commit is logged; players still see just the version.
        var info = typeof(Plugin).Assembly
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        var plus = info?.IndexOf('+') ?? -1;
        var commit = plus > 0 && info!.Length > plus + 7
            ? info.Substring(plus + 1, 7)
            : "";
        Log.LogInfo(commit.Length > 0
            ? $"CW4 Archipelago v{Version} loading (commit {commit})"
            : $"CW4 Archipelago v{Version} loading");

        var mcnet = typeof(Archipelago.MultiClient.Net.ArchipelagoSessionFactory).Assembly.GetName();
        Log.LogInfo($"Archipelago.MultiClient.Net {mcnet.Version} available");

        var config = new ModConfig(Config);
        ModCore.Init(Log, config);

        // Each patch is applied independently and guarded: if a future game
        // update changes one patched method, that feature degrades but the
        // rest of the mod (connection, items, checks) still loads.
        TryPatch("MissionGate", typeof(Appliers.MissionGate));
        TryPatch("FakeComplete", typeof(Appliers.FakeCompletePatch));
        TryPatch("PlanetClick", typeof(Appliers.PlanetClickPatch));
        TryPatch("InputBlock", typeof(Appliers.InputBlock));
        TryPatch("nullifier targets", typeof(Appliers.NullifierTargetPatch));
        TryPatch("objective row", typeof(Appliers.ObjectiveRowPatch));
        TryPatch("ERN efficiency", typeof(Appliers.ErnEffPatch));
        // Both ERN efficiency accessors: the static one is what the sim reads,
        // the instance one above feeds the port's UI (see ErnEfficiencyPatch).
        TryPatch("ERN efficiency (static)", typeof(Appliers.ErnEfficiencyPatch));
        // Event hooks. If the map hooks fail, the map stops repainting when it
        // opens or refreshes; if the totem/cache hooks fail, LocationWatcher's
        // once-a-second poll still sends the checks. Worth reading the log after
        // a game update.
        TryPatch("map opened", typeof(Appliers.SpanStartPatch));
        TryPatch("planet refresh", typeof(Appliers.PlanetRefreshPatch));
        TryPatch("totem complete", typeof(Appliers.TotemCompletePatch));
        TryPatch("cache destroyed", typeof(Appliers.CacheDestroyedPatch));
        // Refuse a mission's grant of a locked unit at source, rather than
        // rebuilding the build strip to remove a button that should never have
        // been created.
        TryPatch("unit grant", typeof(Appliers.UnitGrantPatch));

        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<ModBehaviour>();
            AddComponent<ModBehaviour>();
        }
        catch (Exception e)
        {
            Log.LogError($"FATAL: could not install the mod behaviour: {e.Message}");
            return;
        }

        Log.LogInfo("CW4 Archipelago loaded");
    }

    private void TryPatch(string name, Type patchType)
    {
        try
        {
            Harmony.CreateAndPatchAll(patchType, "com.droha.cw4archipelago");
        }
        catch (Exception e)
        {
            Log.LogError($"Harmony patch '{name}' failed (feature disabled, mod continues): {e.Message}");
        }
    }
}
