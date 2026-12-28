using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using HarmonyLib;
using Il2CppQuantum;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(Necromancer.Experimental.ResurrectionMod), "Necromancer Experimental", "0.5.6", "Local Mod Project")]
[assembly: MelonGame("Moon Studios", "NoRestForTheWicked")]

namespace Necromancer.Experimental;

/// <summary>Build-specific single-player experiment. Gameplay acceptance remains unverified.</summary>
public sealed class ResurrectionMod : MelonMod
{
    private static ResurrectionMod? _mod;
    private MelonPreferences_Entry<bool>? _enabled;
    private MelonPreferences_Entry<bool>? _debug;
    private MelonPreferences_Entry<bool>? _autoEnabled;
    private HarmonyLib.Harmony? _patches;
    private RaiseMinionActionData? _action;
    private int _request;
    private long _requestTime;
    private bool _ready;
    private bool _faulted;
    private ArmyController? _army;
    private NativeSkillChinese? _skillChinese;

    public override void OnInitializeMelon()
    {
        try
        {
            var directory = Environment.CurrentDirectory;
            var manifest = Path.GetFullPath(Path.Combine(directory, "..", "..", "appmanifest_1371980.acf"));
            var build = Regex.Match(File.ReadAllText(manifest), "\"buildid\"\\s+\"(\\d+)\"").Groups[1].Value;
            var native = Path.Combine(directory, "GameAssembly.dll");
            var metadata = Path.Combine(directory, "NoRestForTheWicked_Data", "il2cpp_data", "Metadata", "global-metadata.dat");
            if (build != "22928553" || Digest(native) != "5B00EE90833B1BE2EA73E01CB83E710E09E86199D12AC769BE3C0E82ADD8B4BB"
                || Digest(metadata) != "4C8DFE07E5F5178F8EEFD3D079412EC164EBA5DA798EFD2A2AE03AA37DC79502")
                throw new InvalidOperationException("Unsupported game build/files. Expected Steam build 22928553. Gameplay module disabled.");

            var preferences = MelonPreferences.CreateCategory("Necromancer");
            _enabled = preferences.CreateEntry("Enabled", true, "Enable F6 resurrection experiment");
            _debug = preferences.CreateEntry("DebugLogs", false, "Log scene changes");
            _autoEnabled = preferences.CreateEntry("AutoResurrection", false, "Automatically raise supported enemies killed by the local player (F8)");
            var method = AccessTools.DeclaredMethod(typeof(EndOfFrameSystem), "Update", new[] { typeof(Frame) })
                ?? throw new MissingMethodException("EndOfFrameSystem.Update(Frame)");
            _patches = new HarmonyLib.Harmony("local.necromancer.experimental.build22928553");
            _mod = this;
            NativeHealth.Validate();
            NativeLayout.Validate(LoggerInstance.Msg);
            _skillChinese = new NativeSkillChinese(_patches, Note);
            LoggerInstance.Msg("Health native invokers resolved; unsafe Frame generic health copies disabled.");
            _patches.Patch(method, postfix: new HarmonyMethod(typeof(ResurrectionMod).GetMethod(nameof(AfterCorpseUpdate), BindingFlags.NonPublic | BindingFlags.Static)));
            _army = new ArmyController(this, _patches);
            SimulationBridge.Install(this, _patches);
            AutoResurrection.Install(this, _patches);
            AutoResurrection.SetEnabled(_autoEnabled.Value);
            CorpseTracking.Install(this, _patches);
            _ready = true;
            LoggerInstance.Msg("Build/files verified. Compact tabbed panel starts closed; F7 opens it. F6 is a debug revive request. Offline simulation only. Gameplay acceptance pending.");
        }
        catch (Exception error)
        {
            _patches?.UnpatchSelf();
            _mod = null;
            LoggerInstance.Error($"Module disabled: {error.GetType().Name}: {error.Message}");
        }
    }

    public override void OnUpdate()
    {
        _skillChinese?.Refresh();
        _army?.ReadInput();
        if (ArmyController.TextEntryActive || ArmyController.TargetingActive) return;
        if (!_ready || _faulted || _enabled?.Value != true) return;
        try
        {
            if (UnityEngine.Input.GetKeyDown(KeyCode.F8)) AutoResurrection.Toggle();
            if (_autoEnabled != null && _autoEnabled.Value != AutoResurrection.Enabled)
            {
                _autoEnabled.Value = AutoResurrection.Enabled;
                MelonPreferences.Save();
            }
            if (!UnityEngine.Input.GetKeyDown(KeyCode.F6)) return;
            _requestTime = Stopwatch.GetTimestamp();
            Interlocked.Exchange(ref _request, 1);
            LoggerInstance.Msg("F6 request queued; waiting for an offline simulation tick.");
        }
        catch (Exception error) { Fail(error); }
    }

    private static void AfterCorpseUpdate(Frame __0)
    {
        var mod = _mod;
        if (mod is null || !mod._ready || mod._faulted) return;
        if (!SimulationBridge.Ready(__0)) return;
        try { mod._army?.Tick(__0); AutoResurrection.Tick(__0); }
        catch (Exception error) { mod.Fail(error); return; }
        if (Interlocked.Exchange(ref mod._request, 0) == 0) return;
        if (mod._enabled?.Value != true) return;
        try
        {
            if ((Stopwatch.GetTimestamp() - mod._requestTime) / (double)Stopwatch.Frequency > 5)
            {
                mod.LoggerInstance.Warning("Request expired without a gameplay tick; press F6 again near a corpse.");
                return;
            }
            mod.Raise(__0);
        }
        catch (Exception error) { mod.Fail(error); }
    }

    private unsafe void Raise(Frame frame)
    {
        var game = frame.Game;
        if (game == null || !game.IsOffline || frame.ActivePlayerCount != 1)
        {
            LoggerInstance.Warning("Resurrection rejected: this experiment requires an offline game with one active player.");
            return;
        }
        var players = game.GetLocalPlayers();
        if (players == null || players.Count != 1)
        {
            LoggerInstance.Warning("Resurrection rejected: exactly one local player must be resolved.");
            return;
        }
        var owner = frame.GetPlayerHero(players[0]);
        if (!frame.Exists(owner))
        {
            LoggerInstance.Warning("No live local hero in this frame.");
            return;
        }
        // Constructor and every method used here were found in this build's metadata/native binary.
        // This data object is never inserted into the asset database or a save file by this Mod.
        _action ??= NativeSkills.CreateRaise(frame);
        if (!_action.TryFindNearbyCorpse(frame, owner, out var corpse, out var position))
        {
            LoggerInstance.Msg("No eligible nearby corpse. Native search radius/age rules still apply.");
            return;
        }
        if (!frame.TryGet<CorpseMarkerComponent>(corpse, out var marker) || marker.IsConsumed)
        {
            LoggerInstance.Warning("Corpse marker missing or already consumed.");
            return;
        }
        var npc = frame.InstanceDataStorage.Get(marker.OriginalNpcData);
        if (npc == null || !EnemySupport.Supports(npc.EnemyType))
        {
            LoggerInstance.Warning("Supported types: Normal, Elite. Critters, Giant, Boss and PlotEnemy are skipped.");
            return;
        }
        var instance = new RaiseMinionInstanceData { TargetCorpseEntity = corpse, SpawnPosition = position };
        CorpseTracking.Prepare(owner, corpse);
        // SpawnMinion contains the native team/owner/AI setup. It does not perform the count checks
        // in Execute/CanRaiseNearby. No MaxActiveMinions rewrite, false count, or old-unit replacement.
        _action.SpawnMinion(frame, owner, &instance);
        LoggerInstance.Msg("Native SpawnMinion returned. Verify model, friendly targeting, combat, following and prior minions in-game; this log is not an acceptance result.");
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        Interlocked.Exchange(ref _request, 0);
        _action = null;
        if (sceneName.Contains("mainMenu", StringComparison.OrdinalIgnoreCase)) _army?.Reset();
        if (_debug?.Value == true) LoggerInstance.Msg($"Scene: {sceneName}; pending request cleared.");
    }

    public override void OnDeinitializeMelon()
    {
        _ready = false;
        Interlocked.Exchange(ref _request, 0);
        _patches?.UnpatchSelf();
        _action = null;
        _skillChinese?.Dispose();
        _army?.Dispose();
        _mod = null;
    }

    internal void ResetWorld() { _army?.Reset(); AutoResurrection.Reset(); CorpseTracking.Reset(); }

    internal void Note(string text) => LoggerInstance.Msg(text);

    private void Fail(Exception error)
    {
        _faulted = true;
        Interlocked.Exchange(ref _request, 0);
        LoggerInstance.Error($"Experiment stopped until restart: {error}");
    }

    private static string Digest(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }
}
