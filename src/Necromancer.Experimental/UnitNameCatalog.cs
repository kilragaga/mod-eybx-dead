using System.Collections.Concurrent;
using Il2Cpp;
using Il2CppMoon.Forsaken;
using UnityEngine;

namespace Necromancer.Experimental;

internal sealed class UnitNameCatalog
{
    private readonly ConcurrentDictionary<long, string> _names = new();
    private float _next;
    private bool _failed;
    internal string Get(long guid, string fallback) => _names.TryGetValue(guid, out var name) ? name : fallback;
    // Asset/localization/Unity access is kept on the presentation thread.
    internal void Refresh(Action<string> log)
    {
        if (_failed || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 10;
        try
        {
            foreach (var asset in Resources.FindObjectsOfTypeAll<NpcDataAsset>())
            {
                if (asset == null) continue;
                var name = LocalizedMessageExtensions.GetText(asset.LocalizedName, "");
                if (!string.IsNullOrWhiteSpace(name)) _names[asset.AssetGuid.Value] = SoldierNames.Clean(name);
            }
        }
        catch (Exception error) { _failed = true; log("NPC localized name catalog unavailable; using source names: " + error.Message); }
    }
}
