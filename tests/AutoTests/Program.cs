using Il2CppQuantum;
using Necromancer.Experimental;

var frame = new Frame();
var mod = new ResurrectionMod();
AutoResurrection.Install(mod, new HarmonyLib.Harmony());
int passed = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); Console.WriteLine("PASS " + name); passed++; }
void Reset() { AutoResurrection.Reset(); CorpseTracking.Map.Clear(); CorpseTracking.Blocked.Clear(); frame.Markers.Clear(); RaiseMinionActionData.Calls.Clear(); frame.IsVerified = true; frame.TimeSinceStart = default; AutoResurrection.SetEnabled(true); }
void Corpse(int dead, int marker, EnemyType type = EnemyType.Normal) { CorpseTracking.Map[new(dead)] = new(marker); frame.Markers[new(marker)] = new() { OriginalNpcData = (int)type }; }
void Kill(int id) => AutoResurrection.RecordPlayerKill(frame, new(id));
void Signal(int dead, int credited) => typeof(AutoResurrection).GetMethod("Killed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, new object[] { new Frame.FrameSignals { _f = frame }, new EntityRef(dead), new EntityRef(credited) });

Check(SoldierNames.Prefix(false) == "[亡灵奴仆] " && SoldierNames.Prefix(true) == "[亡灵奴仆队长] ", "slave and captain nameplate prefixes are distinct");
Check(SoldierNames.LocalizedBaseName("强盗", "強盜", "Bandit") == "强盗", "NPC simplified Chinese overrides English display fallback");
Check(SoldierNames.LocalizedBaseName("", "強盜", "Bandit") == "強盜", "NPC traditional Chinese is used when simplified text is absent");
Check(SoldierNames.LocalizedBaseName(null, " ", "Bandit") == "Bandit", "missing Chinese keeps source identity rather than inventing a translation");
var gate = new PanelInputGate();
Check(!gate.Observe(false, false, 0), "closed panel leaves gameplay input available");
Check(gate.Observe(true, false, 10), "open panel blocks keyboard and pointer gameplay commands");
Check(gate.Observe(false, true, 1000), "closing panel while holding click keeps gameplay blocked");
Check(gate.Observe(false, true, 5000), "held close click cannot attack after a fixed timeout");
Check(gate.Observe(false, false, 5010), "release starts a short input grace interval");
Check(gate.Observe(false, false, 5159), "release frame cannot leak an attack command");
Check(!gate.Observe(false, false, 5160), "gameplay resumes after release and grace interval");
Check(gate.Observe(true, false, 5200), "reopening captures gameplay input again");
Check(gate.Observe(false, false, 5300) && !gate.Observe(false, false, 5450), "keyboard close resumes after grace without a pointer click");

Reset(); Corpse(1, 11); Kill(1); Kill(1); Signal(1, 99); AutoResurrection.Tick(frame); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 1, "duplicate death and kill signals spawn once");
Reset(); Kill(1); Kill(2); Corpse(2, 12); AutoResurrection.Tick(frame); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.SequenceEqual(new[] { new EntityRef(12) }), "missing first corpse does not block a later corpse");
Reset(); Kill(1); frame.TimeSinceStart = new(131073); AutoResurrection.Tick(frame); Corpse(1, 11); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "expired pending corpse is not resurrected later");
Reset(); Kill(1); Corpse(1, 11); AutoResurrection.SetEnabled(false); AutoResurrection.Tick(frame); AutoResurrection.SetEnabled(true); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "switching off clears queued work");
Reset(); Corpse(1, 11); frame.IsVerified = false; Kill(1); AutoResurrection.Tick(frame); frame.IsVerified = true; AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "unverified frame never enqueues or spawns");
Reset(); Corpse(1, 11); Signal(1, 42); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "another actor's kill is ignored");
Signal(1, 99); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 1, "local kill signal enqueues resurrection");
Reset(); Corpse(1, 11); Signal(1, 88); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 1, "appointed captain kill enqueues resurrection");
Reset(); Corpse(1, 11); Signal(1, 87); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "unappointed minion kill does not expand the army");
Reset(); Corpse(1, 11); CorpseTracking.Blocked.Add(new(1)); Signal(1, 99); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "ordinary minion death credit overrides a hero-credited kill signal");
Reset(); Corpse(1, 11); AutoResurrection.SetEnabled(false); Signal(1, 88); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "global auto-revive switch also disables captain recruitment");
Check(!EnemySupport.Supports(EnemyType.Critters), "new critter resurrection is excluded");
Check(EnemySupport.CanRestore(EnemyType.Critters), "existing saved critter companions remain deployable");
foreach (var type in Enum.GetValues<EnemyType>()) {
    Reset(); Corpse(1, 11, type); Kill(1); AutoResurrection.Tick(frame);
    Check(RaiseMinionActionData.Calls.Count == (type is EnemyType.Normal or EnemyType.Elite ? 1 : 0), "enemy support " + type);
}
Reset(); Corpse(1, 11); frame.Markers[new(11)].IsConsumed = true; Kill(1); AutoResurrection.Tick(frame);
Check(RaiseMinionActionData.Calls.Count == 0, "already consumed corpse is ignored");
Console.WriteLine($"{passed} policy checks passed. Stubbed host: native gameplay and IL2CPP memory behavior are NOT tested.");
LedgerTests.Run();
SupportTests.Run();
ReliabilityTests.Run();

namespace HarmonyLib {
    public class Harmony { public void Patch(object method, HarmonyMethod postfix) { } }
    public class HarmonyMethod { public HarmonyMethod(Type type, string method) { } }
    public static class AccessTools { public static object DeclaredMethod(Type type, string name, Type[] args) => new(); }
}
namespace Il2CppQuantum {
    public readonly record struct EntityRef(int Raw) { public bool IsValid => Raw != 0; }
    public readonly record struct Clock(long RawValue);
    public enum EnemyType { Normal, Giant, Elite, Boss, Critters, PlotEnemy }
    public class CorpseMarkerComponent { public bool IsConsumed; public int OriginalNpcData; }
    public struct TransformComponent { public int Position; }
    public class NpcData { public EnemyType EnemyType; }
    public class Storage { public NpcData Get(int id) => new() { EnemyType = (EnemyType)id }; }
    public class Game { public bool IsOffline => true; public List<int> GetLocalPlayers() => new() { 0 }; }
    public class Frame {
        public bool IsVerified = true;
        public Game Game = new();
        public Clock TimeSinceStart;
        public Storage InstanceDataStorage = new();
        public Dictionary<EntityRef, CorpseMarkerComponent> Markers = new();
        public EntityRef GetPlayerHero(int index) => new(99);
        public bool TryGet<T>(EntityRef entity, out T value) {
            if (typeof(T) == typeof(CorpseMarkerComponent) && Markers.TryGetValue(entity, out var marker)) { value = (T)(object)marker; return true; }
            if (typeof(T) == typeof(TransformComponent)) { value = (T)(object)new TransformComponent(); return true; }
            value = default!; return false;
        }
        public class FrameSignals { public Frame _f = null!; public void OnEnemyKilled(EntityRef enemy, EntityRef player) { } }
    }
    public struct RaiseMinionInstanceData { public EntityRef TargetCorpseEntity; public int SpawnPosition; }
    public class RaiseMinionActionData {
        public bool UseCorpseNpcType; public bool ApplyTintOverlay;
        public static List<EntityRef> Calls = new();
        public unsafe void SpawnMinion(Frame frame, EntityRef owner, RaiseMinionInstanceData* instance) { Calls.Add(instance->TargetCorpseEntity); frame.Markers[instance->TargetCorpseEntity].IsConsumed = true; }
    }
}
namespace Necromancer.Experimental {
    internal static class ArmyController { internal static bool IsCaptain(Frame frame, EntityRef entity) => entity.Raw == 88; }
    internal class ResurrectionMod { internal void Note(string text) { } }
    internal static class NativeSkills { internal static bool Local(Frame frame, EntityRef entity) => entity.Raw == 99; internal static RaiseMinionActionData CreateRaise(Frame frame) => new(); }
    internal static class CorpseTracking {
        internal static HashSet<EntityRef> Blocked = new();
        internal static bool IsAutoBlocked(EntityRef dead) => Blocked.Contains(dead);
        internal static Dictionary<EntityRef, EntityRef> Map = new();
        internal static EntityRef Resolve(EntityRef dead) => Map.GetValueOrDefault(dead);
        internal static void Prepare(EntityRef owner, EntityRef corpse) { }
    }
}
