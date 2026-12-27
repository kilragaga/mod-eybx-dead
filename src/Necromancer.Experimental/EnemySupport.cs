using Il2CppQuantum;
namespace Necromancer.Experimental;
internal static class EnemySupport
{
    internal static bool Supports(EnemyType type) => type is EnemyType.Normal or EnemyType.Elite;
    // Existing saved companions remain deployable; excluding new recruits must not strand them.
    internal static bool CanRestore(EnemyType type) => Supports(type) || type == EnemyType.Critters;
}
