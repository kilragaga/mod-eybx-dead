using Il2CppInterop.Runtime;
using Il2CppQuantum;

namespace Necromancer.Experimental;

internal static class NativeRecoveryCollision
{
    internal static unsafe void SetGhost(Frame frame, EntityRef entity, ref bool[]? original, bool ghost)
    {
        var index = ComponentTypeId.GetComponentIndex("PhysicsColliderComponent");
        if (!frame.IsVerified || !frame.Exists(entity) || index < 0 || !frame.Has(entity, index)) return;
        // Explicitly box a native value copy. Never treat an unboxed component address
        // as an Il2CppObjectBase, or ask Frame.Get<T> to copy into a reference-sized T.
        // The copied list handle resolves only in this frame; no pointer is retained.
        var boxed = IL2CPP.il2cpp_value_box(Il2CppClassPointerStore<PhysicsColliderComponent>.NativeClassPtr,
            (IntPtr)frame.GetPointer(entity, index));
        var component = new PhysicsColliderComponent(boxed);
        var colliders = frame.ResolveList(component.Colliders);
        if (original == null)
        {
            if (!ghost) return;
            original = new bool[colliders.Count];
            for (int i = 0; i < original.Length; i++) original[i] = colliders.GetPointer(i)->Enabled;
        }
        else if (ghost && original.Length < colliders.Count)
        {
            var previous = original.Length;
            Array.Resize(ref original, colliders.Count);
            for (int i = previous; i < original.Length; i++) original[i] = colliders.GetPointer(i)->Enabled;
        }
        for (int i = 0; i < colliders.Count; i++)
        {
            var collider = colliders.GetPointer(i);
            if (ghost) collider->Enabled = false;
            else if (i < original.Length) collider->Enabled = original[i];
        }
        if (!ghost) original = null;
    }
}
