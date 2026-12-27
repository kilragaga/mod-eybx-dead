using Il2CppQuantum;
namespace Necromancer.Experimental;
internal static class EnemySupport
{
    internal static bool Supports(EnemyType type) => type is EnemyType.Normal or EnemyType.Elite or EnemyType.Critters;
}
