using System.Collections.Concurrent;
using Il2Cpp;
using Il2CppMoon.Forsaken;
using UnityEngine;

namespace Necromancer.Experimental;

internal sealed class UnitNameCatalog
{
    private readonly ConcurrentDictionary<long, string> _names = new();
    private float _next;
    private bool _warned;
    private int _loggedCount;
    internal string Get(long guid, string fallback) => _names.TryGetValue(guid, out var name) ? name : fallback;
    // Read the NPC's own Chinese resource fields instead of depending on current
    // display-language fallback (some NPC messages otherwise resolve to English).
    internal void Refresh(Action<string> log)
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 10;
        foreach (var asset in Resources.FindObjectsOfTypeAll<NpcDataAsset>())
        {
            if (asset == null) continue;
            try
            {
                var message = asset.LocalizedName;
                if (message == null) continue;
                var name = SoldierNames.LocalizedBaseName(message.SimplifiedChinese, message.TraditionalChinese,
                    LocalizedMessageExtensions.GetText(message, ""));
                if (name.Length != 0) _names[asset.AssetGuid.Value] = name;
            }
            catch (Exception error)
            {
                if (!_warned) { _warned = true; log("NPC Chinese name unavailable for one asset; catalog will retry: " + error.Message); }
            }
        }
        if (_names.Count != _loggedCount)
        { _loggedCount = _names.Count; log("NPC localized name catalog entries: " + _loggedCount); }
    }
}
