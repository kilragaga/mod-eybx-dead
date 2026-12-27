using Il2CppQuantum;
namespace Necromancer.Experimental;
internal static class ComponentAccess
{
    // The generated HeroComponent fixed buffers lost their native sizes.
    // Never copy this type by value; inspect only current-frame native fields.
    internal static unsafe bool TryHeroComponent(Frame frame, EntityRef entity, out HeroComponent* pointer)
    {
        var index = ComponentTypeId.GetComponentIndex("HeroComponent");
        pointer = null;
        if (index < 0 || !frame.Exists(entity) || !frame.Has(entity, index)) return false;
        pointer = (HeroComponent*)frame.GetPointer(entity, index);
        return pointer != null;
    }
    internal static unsafe bool TryWeaponComponent(Frame frame, EntityRef entity, out WeaponComponent* pointer)
    {
        var index = ComponentTypeId.GetComponentIndex("WeaponComponent");
        pointer = null;
        if (index < 0 || !frame.Exists(entity) || !frame.Has(entity, index)) return false;
        pointer = (WeaponComponent*)frame.GetPointer(entity, index);
        return pointer != null;
    }
    internal static unsafe bool TryRaisedMinionComponent(Frame frame, EntityRef entity, out RaisedMinionComponent* pointer)
    {
        var index = ComponentTypeId.GetComponentIndex("RaisedMinionComponent");
        pointer = null;
        if (index < 0 || !frame.Exists(entity) || !frame.Has(entity, index)) return false;
        pointer = (RaisedMinionComponent*)frame.GetPointer(entity, index);
        return pointer != null;
    }
    // Opaque native pointer only: never dereference/read/write the generated managed fields.
    // It is forwarded unchanged to the native MoveTowardPosition method's MovementComponent* argument.
#pragma warning disable CS8500
    internal static unsafe bool TryMovementComponent(Frame frame, EntityRef entity, out MovementComponent* pointer)
    {
        var index = ComponentTypeId.GetComponentIndex("MovementComponent");
        pointer = null;
        if (index < 0 || !frame.Exists(entity) || !frame.Has(entity, index)) return false;
        pointer = (MovementComponent*)frame.GetPointer(entity, index);
        return pointer != null;
    }
#pragma warning restore CS8500
    internal static unsafe bool TryAiControllerComponent(Frame frame, EntityRef entity, out AiControllerComponent* pointer)
    {
        var index = ComponentTypeId.GetComponentIndex("AiControllerComponent");
        pointer = null;
        if (index < 0 || !frame.Exists(entity) || !frame.Has(entity, index)) return false;
        pointer = (AiControllerComponent*)frame.GetPointer(entity, index);
        return pointer != null;
    }
    internal static unsafe bool TryActionComponent(Frame frame, EntityRef entity, out ActionComponent* pointer)
    {
        var index = ComponentTypeId.GetComponentIndex("ActionComponent");
        pointer = null;
        if (index < 0 || !frame.Exists(entity) || !frame.Has(entity, index)) return false;
        pointer = (ActionComponent*)frame.GetPointer(entity, index);
        return pointer != null;
    }
}
