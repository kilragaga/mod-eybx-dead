using HarmonyLib;
using Il2CppMoon.Forsaken;
using Il2CppMoon.ViewSynchronization;
using Il2CppQuantum;
using UnityEngine;
using EntityView = Il2CppMoon.Forsaken.EntityView;

namespace Necromancer.Experimental;

// Bind/unbind run on Unity's view thread. Keep full entity generations and validate
// pooled views again before reading their interpolated display transform.
internal static class NativeEntityViews
{
    private static readonly Dictionary<EntityRef, EntityView> Views = new();
    internal static void Install(HarmonyLib.Harmony patches)
    {
        var bind = AccessTools.DeclaredMethod(typeof(EntityView), "BindToEntity",
            new[] { typeof(Frame), typeof(EntityRef), typeof(EntityViewState) })
            ?? throw new MissingMethodException("EntityView.BindToEntity");
        var unbind = AccessTools.DeclaredMethod(typeof(EntityView), "UnbindFromEntity", Type.EmptyTypes)
            ?? throw new MissingMethodException("EntityView.UnbindFromEntity");
        patches.Patch(bind, postfix: new HarmonyMethod(typeof(NativeEntityViews), nameof(Bound)));
        patches.Patch(unbind, prefix: new HarmonyMethod(typeof(NativeEntityViews), nameof(Unbinding)));
    }
    private static void Bound(EntityView __instance, EntityRef __1) => Views[__1] = __instance;
    private static void Unbinding(EntityView __instance)
    {
        var entity = __instance.EntityRef;
        if (Views.TryGetValue(entity, out var view) && view.Pointer == __instance.Pointer) Views.Remove(entity);
    }
    internal static bool TryPosition(EntityRef entity, out Vector3 position)
    {
        position = default;
        if (!Views.TryGetValue(entity, out var view)) return false;
        if (view == null || view.EntityRef.Raw != entity.Raw) { Views.Remove(entity); return false; }
        var transform = view.TransformToSync;
        if (transform == null) return false;
        position = transform.position;
        return true;
    }
    internal static void Clear() => Views.Clear();
}
