using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using Il2CppMoon.Forsaken;
using UnityEngine;

namespace Necromancer.Experimental;

// Presentation-only overrides for two known rune resource IDs. Existing books
// resolve the same resources: no replacement inventory item or save edit needed.
internal sealed class NativeSkillChinese : IDisposable
{
    private static NativeSkillChinese? _current;
    private readonly ConcurrentDictionary<string, string> _messages = new(StringComparer.Ordinal);
    private readonly Action<string> _log;
    private float _next;
    private bool _warned;
    internal NativeSkillChinese(HarmonyLib.Harmony patches, Action<string> log)
    {
        _current = this; _log = log;
        foreach (var name in new[] { "GetName", "GetDescription" })
        {
            var target = AccessTools.DeclaredMethod(typeof(HeroItemDataAsset), name, Type.EmptyTypes)
                ?? throw new MissingMethodException(typeof(HeroItemDataAsset).FullName, name);
            patches.Patch(target, postfix: new HarmonyMethod(typeof(NativeSkillChinese), name == "GetName" ? nameof(Name) : nameof(Description)));
        }
        // Covers both direct LocalizedMessage and its ILocalizedMessage display path.
        foreach (var method in typeof(LocalizedMessage).GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(m => m.Name.StartsWith("Moon_Forsaken_ILocalizedMessage_GetLocalized", StringComparison.Ordinal) && m.ReturnType == typeof(string)))
            patches.Patch(method, prefix: new HarmonyMethod(typeof(NativeSkillChinese), nameof(Message)));
    }
    internal void Refresh()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 10;
        try
        {
            foreach (var asset in Resources.FindObjectsOfTypeAll<HeroRuneDataAsset>())
                if (asset != null) Register(asset);
        }
        catch (Exception error) { Warn(error); }
    }
    private void Register(HeroItemDataAsset asset)
    {
        if (!SkillChinese.TryGet(asset.AssetGuid.Value, out var text)) return;
        void Add(LocalizedMessage? message, string value)
        {
            if (message == null || string.IsNullOrWhiteSpace(message.Id)) return;
            _messages[message.Id] = value;
        }
        Add(asset.ItemNameMsg, text.Name);
        Add(asset.DescriptionData?.Description, text.Description);
    }
    private void Warn(Exception error)
    {
        if (_warned) return;
        _warned = true;
        _log("Skill Chinese display override unavailable: " + error.Message);
    }
    private static void Name(HeroItemDataAsset __instance, ref string __result) => ItemText(__instance, ref __result, true);
    private static void Description(HeroItemDataAsset __instance, ref string __result) => ItemText(__instance, ref __result, false);
    private static void ItemText(HeroItemDataAsset asset, ref string result, bool name)
    {
        if (_current == null) return;
        try
        {
            if (!SkillChinese.TryGet(asset.AssetGuid.Value, out var text)) return;
            _current.Register(asset);
            result = name ? text.Name : text.Description;
        }
        catch (Exception error) { _current.Warn(error); }
    }
    private static bool Message(LocalizedMessage __instance, ref string __result)
    {
        if (_current == null) return true;
        try
        {
            var id = __instance.Id;
            if (id == null || !_current._messages.TryGetValue(id, out var text)) return true;
            __result = text; return false;
        }
        catch (Exception error) { _current.Warn(error); return true; }
    }
    public void Dispose() { if (ReferenceEquals(_current, this)) _current = null; _messages.Clear(); }
}
