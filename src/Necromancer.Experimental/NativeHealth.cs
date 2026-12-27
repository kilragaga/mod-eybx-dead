using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppPhoton.Deterministic;
using Il2CppQuantum;

namespace Necromancer.Experimental;

// HealthComponent is a boxed IL2CPP value type, but a managed reference type.
// Frame.TryGet<T> passes a pointer-sized temporary for reference T. The native
// generic method writes the entire value into it, corrupting the managed stack.
// Use the checked component pointer as the unboxed `this`, exactly as the
// generated HealthComponent instance methods do after il2cpp_object_unbox.
// Never retain this pointer beyond this synchronous call or use Frame.Set<T>.
internal static class NativeHealth
{
    private static readonly IntPtr Amount = Method("NativeMethodInfoPtr_get_Amount_Public_get_FP_0");
    private static readonly IntPtr Maximum = Method("NativeMethodInfoPtr_get_MaxAmount_Public_get_FP_0");
    private static readonly IntPtr Heal = Method("NativeMethodInfoPtr_Heal_Public_FP_Frame_EntityRef_FP_0");
    private static readonly IntPtr SetAmount = Method("NativeMethodInfoPtr_SetAmount_Public_FP_Frame_EntityRef_FP_0");
    internal static void Validate()
    {
        if (Amount == IntPtr.Zero || Maximum == IntPtr.Zero || Heal == IntPtr.Zero)
            throw new InvalidOperationException("Native health methods are unavailable.");
    }

    private static IntPtr Method(string name)
    {
        var field = typeof(HealthComponent).GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new MissingFieldException(typeof(HealthComponent).FullName, name);
        var pointer = (IntPtr)(field.GetValue(null) ?? IntPtr.Zero);
        return pointer != IntPtr.Zero ? pointer : throw new InvalidOperationException("Missing native health method: " + name);
    }

    private static unsafe IntPtr Pointer(Frame frame, EntityRef entity)
    {
        var index = ComponentTypeId.GetComponentIndex("HealthComponent");
        if (index < 0 || !frame.IsVerified || !frame.Exists(entity) || !frame.Has(entity, index)) return IntPtr.Zero;
        return (IntPtr)frame.GetPointer(entity, index);
    }

    private static unsafe long Read(IntPtr method, IntPtr component)
    {
        var exception = IntPtr.Zero;
        var result = IL2CPP.il2cpp_runtime_invoke(method, component, null, ref exception);
        Il2CppException.RaiseExceptionIfNecessary(exception);
        if (result == IntPtr.Zero) throw new InvalidOperationException("Health getter returned no value.");
        return ((FP*)IL2CPP.il2cpp_object_unbox(result))->RawValue;
    }

    internal static bool TryRead(Frame frame, EntityRef entity, out long amount, out long maximum)
    {
        amount = maximum = 0;
        var pointer = Pointer(frame, entity);
        if (pointer == IntPtr.Zero) return false;
        amount = Read(Amount, pointer);
        maximum = Read(Maximum, pointer);
        return maximum > 0 && amount >= 0;
    }

    internal static unsafe void Restore(Frame frame, EntityRef entity, long rawAmount)
    {
        var pointer = Pointer(frame, entity);
        if (pointer == IntPtr.Zero || rawAmount <= 0) return;
        var amount = FP.FromRaw(rawAmount);
        void** args = stackalloc void*[3];
        args[0] = (void*)frame.Pointer;
        args[1] = &entity;
        args[2] = &amount;
        var exception = IntPtr.Zero;
        IL2CPP.il2cpp_runtime_invoke(Heal, pointer, args, ref exception);
        Il2CppException.RaiseExceptionIfNecessary(exception);
    }

    internal static unsafe void ApplyRatio(Frame frame, EntityRef entity, long ratio)
    {
        if (!TryRead(frame, entity, out _, out var maximum)) return;
        var pointer = Pointer(frame, entity);
        if (pointer == IntPtr.Zero) return;
        var amount = FP.FromRaw(Math.Max(1, (long)((decimal)maximum * Math.Clamp(ratio, 0, 65536) / 65536)));
        void** args = stackalloc void*[3];
        args[0] = (void*)frame.Pointer; args[1] = &entity; args[2] = &amount;
        var exception = IntPtr.Zero;
        IL2CPP.il2cpp_runtime_invoke(SetAmount, pointer, args, ref exception);
        Il2CppException.RaiseExceptionIfNecessary(exception);
    }
}
