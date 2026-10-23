using System;
using UnityEngine;

namespace CW4Archipelago;

/// <summary>
/// The IL2CPP-injected MonoBehaviour. Kept as a THIN SHIM: no statics, no
/// logic (proven: injected-monobehaviours-are-thin-shims
/// (docs/proven-requirements.json)). All work lives in ModCore.
/// </summary>
public class ModBehaviour : MonoBehaviour
{
    public ModBehaviour(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        ModCore.SafeTick();
    }

    private void LateUpdate()
    {
        ModCore.SafeLateTick();
    }
}
