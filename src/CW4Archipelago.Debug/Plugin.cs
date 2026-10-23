using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace CW4ApDebug;

/// <summary>
/// The file-command channel and the in-loop measurement probes, as a plugin of
/// their own. Test scaffolding only - the release zip never contains this DLL,
/// so a player installation simply has no debug channel. Installing it IS
/// enabling it (docs/developing.md).
///
/// BepInDependency makes BepInEx load this after the mod, so ModCore is
/// initialised before the first tick. If the mod is absent this plugin does not
/// load at all - BepInEx reports it as a missing hard dependency.
/// </summary>
[BepInPlugin("com.droha.cw4apdebug", "CW4 Archipelago Debug", Plugin.Version)]
[BepInDependency("com.droha.cw4archipelago", BepInDependency.DependencyFlags.HardDependency)]
public class Plugin : BasePlugin
{
    /// <summary>The one place this plugin's version is written in C#; the
    /// [BepInPlugin] attribute reads it rather than repeating the literal.
    ///
    /// The csproj's &lt;Version&gt; states it too, and the two must be kept
    /// equal by hand: tools/check_release.py accepts the attribute's reference
    /// without comparing this constant to the csproj. Not part of the mod's
    /// three-file version lock - see the csproj.</summary>
    public const string Version = "0.1.0";
    public override void Load()
    {
        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<DebugBehaviour>();
            AddComponent<DebugBehaviour>();
        }
        catch (Exception e)
        {
            Log.LogError($"FATAL: could not install the debug behaviour: {e.Message}");
            return;
        }

        DebugTick.Init(Log);
        // After the mod's Load (BepInDependency) and before any patched method
        // first runs - see ModHooks for why that ordering matters.
        CW4Archipelago.Appliers.ModHooks.Install(Log);
        Log.LogInfo($"CW4 Archipelago Debug loaded, watching {CW4Archipelago.Appliers.DebugChannel.FilePath}");
    }
}

/// <summary>
/// Injected MonoBehaviour, a thin shim with no statics, for the same reason as
/// ModBehaviour (proven: injected-monobehaviours-are-thin-shims
/// (docs/proven-requirements.json)). All work lives in DebugTick.
/// </summary>
public class DebugBehaviour : MonoBehaviour
{
    public DebugBehaviour(IntPtr ptr) : base(ptr) { }

    private void Update() => DebugTick.SafeTick();
}

/// <summary>Drives this plugin's per-frame work.</summary>
public static class DebugTick
{
    private static BepInEx.Logging.ManualLogSource _log = null!;
    private static readonly CW4Archipelago.Appliers.DebugChannel Channel = new();

    public static void Init(BepInEx.Logging.ManualLogSource log) => _log = log;

    public static void SafeTick()
    {
        // Independent try blocks: a throw in any one of these must not stop the
        // others. Same shape as ModCore.SafeLateTick.
        try { CW4Archipelago.Appliers.MeasureProbe.Tick(); }
        catch (Exception e) { _log.LogError($"measure tick failed: {e.Message}"); }

        // The flash watch must run in Update (see ModHooks.Tick); the emitter
        // burst restores on time.
        try { CW4Archipelago.Appliers.ModHooks.Tick(); }
        catch (Exception e) { _log.LogError($"debug hooks tick failed: {e.Message}"); }
        try { CW4Archipelago.Appliers.DebugTraps.Tick(); }
        catch (Exception e) { _log.LogError($"emit restore tick failed: {e.Message}"); }

        try { Channel.Tick(); }
        catch (Exception e) { _log.LogError($"debug tick failed: {e.Message}"); }
    }
}
