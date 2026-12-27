// System activation approach informed by NRFW Necromancy, copyright (c) 2026
// Venompool888, MIT license; see THIRD_PARTY_NOTICES.md.
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppQuantum;

namespace Necromancer.Experimental;

internal static class SimulationBridge
{
    private static readonly List<SystemBase> Systems = new();
    private static ResurrectionMod? _mod;
    private static int _enableFrames;
    private static bool _logged;

    internal static void Install(ResurrectionMod mod, HarmonyLib.Harmony patches)
    {
        _mod = mod;
        var create = AccessTools.DeclaredMethod(typeof(SystemSetup), "CreateSystems", new[] { typeof(RuntimeConfig), typeof(SimulationConfig) })
            ?? throw new MissingMethodException("SystemSetup.CreateSystems");
        patches.Patch(create, postfix: new HarmonyMethod(typeof(SimulationBridge), nameof(Created)));
    }

    private static void Created(ref Il2CppReferenceArray<SystemBase> __result)
    {
        Systems.Clear();
        _enableFrames = 0;
        _logged = false;
        _mod?.ResetWorld();
        var stack = new Stack<SystemBase>();
        var seen = new HashSet<IntPtr>();
        foreach (var root in __result) if (root != null) stack.Push(root);
        bool corpse = false, raised = false;
        while (stack.Count != 0)
        {
            var system = stack.Pop();
            if (!seen.Add(system.Pointer)) continue;
            var name = system.GetIl2CppType().Name;
            if (name is "CorpseMarkerSystem" or "RaisedMinionSystem")
            {
                Systems.Add(system);
                corpse |= name == "CorpseMarkerSystem";
                raised |= name == "RaisedMinionSystem";
            }
            if (system._children != null) foreach (var child in system._children) if (child != null) stack.Push(child);
        }
        var missing = new List<SystemBase>();
        if (!corpse) missing.Add(new CorpseMarkerSystem());
        if (!raised) missing.Add(new RaisedMinionSystem());
        if (missing.Count != 0)
        {
            var tree = new Il2CppReferenceArray<SystemBase>(__result.Length + missing.Count);
            for (int i = 0; i < __result.Length; i++) tree[i] = __result[i];
            for (int i = 0; i < missing.Count; i++)
            {
                // Stay disabled until a verified offline frame confirms the supported game mode.
                missing[i]._startEnabled = false;
                tree[__result.Length + i] = missing[i];
                Systems.Add(missing[i]);
            }
            __result = tree;
        }
        _mod?.Note($"Simulation tree: original corpse={corpse}, raised={raised}; appended {missing.Count} disabled native systems.");
    }

    internal static bool Ready(Frame frame)
    {
        if (!frame.IsVerified) return false;
        var offline = frame.Game != null && frame.Game.IsOffline;
        if (!_logged)
        {
            _logged = true;
            _mod?.Note($"VERIFIED SIMULATION TICK observed. Offline={offline}, active players={frame.ActivePlayerCount}.");
        }
        if (!offline) return false;
        if (_enableFrames++ < 3)
            foreach (var system in Systems)
                if (!system.IsEnabledInHierarchy(frame))
                {
                    system.Enable(frame);
                    _mod?.Note($"Enabled native simulation system {system.GetIl2CppType().Name}.");
                }
        return true;
    }
}
