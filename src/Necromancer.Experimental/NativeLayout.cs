using System.Runtime.InteropServices;
using Il2CppQuantum;

namespace Necromancer.Experimental;

internal static class NativeLayout
{
    internal static void Validate(Action<string> log)
    {
        // These are the only components copied through Frame's generic API.
        // IsValueType alone is insufficient: generated fixed buffers can lose size.
        Match<TransformComponent>(TransformComponent.SIZE);
        Match<RaisedMinionComponent>(RaisedMinionComponent.SIZE);
        Match<HumanoidEnemyComponent>(HumanoidEnemyComponent.SIZE);
        Match<CorpseMarkerComponent>(CorpseMarkerComponent.SIZE);
        Match<TeamComponent>(TeamComponent.SIZE);
        log($"Native component copy sizes checked. HeroComponent managed={Marshal.SizeOf<HeroComponent>()}, native={HeroComponent.SIZE}; hero access uses current-frame pointers, never generic copies.");
    }
    private static void Match<T>(int native) where T : struct
    {
        var managed = Marshal.SizeOf<T>();
        if (native <= 0 || managed != native)
            throw new InvalidOperationException($"Unsafe component layout {typeof(T).Name}: managed={managed}, native={native}. Gameplay module disabled.");
    }
}
