using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using MelonLoader;

[assembly: MelonInfo(typeof(Necromancer.Diagnostics.DiagnosticsMod), "Necromancer Diagnostics", "0.1.0", "Local Mod Project")]
[assembly: MelonGame("Moon Studios", "NoRestForTheWicked")]

namespace Necromancer.Diagnostics;

/// <summary>Read-only P0 probe. Does not hook gameplay, create entities, or edit saves.</summary>
public sealed class DiagnosticsMod : MelonMod
{
    private const string ExpectedBuild = "22928553";
    private const string ExpectedMetadata = "4C8DFE07E5F5178F8EEFD3D079412EC164EBA5DA798EFD2A2AE03AA37DC79502";
    private const string ExpectedNative = "5B00EE90833B1BE2EA73E01CB83E710E09E86199D12AC769BE3C0E82ADD8B4BB";
    private bool _verified;

    public override void OnInitializeMelon()
    {
        try
        {
            var game = AppContext.BaseDirectory;
            // AppContext can point at the host directory; game working directory is checked explicitly.
            if (!File.Exists(Path.Combine(game, "NoRestForTheWicked.exe")))
                game = Environment.CurrentDirectory;
            var native = Path.Combine(game, "GameAssembly.dll");
            var metadata = Path.Combine(game, "NoRestForTheWicked_Data", "il2cpp_data", "Metadata", "global-metadata.dat");
            var manifest = Path.GetFullPath(Path.Combine(game, "..", "..", "appmanifest_1371980.acf"));
            var build = File.Exists(manifest)
                ? System.Text.RegularExpressions.Regex.Match(File.ReadAllText(manifest), "\\\"buildid\\\"\\s+\\\"(\\d+)\\\"").Groups[1].Value
                : "unknown";
            if (build != ExpectedBuild || FileDigest(metadata) != ExpectedMetadata || FileDigest(native) != ExpectedNative)
            {
                LoggerInstance.Error($"Unsupported game files/build {build}. Expected build {ExpectedBuild}. Diagnostics disabled; regenerate evidence before updating compatibility.");
                return;
            }

            var assembly = Assembly.Load("Il2Cppmoon.quantum.forsaken");
            string[] types = {
                "Il2CppQuantum.RaiseMinionActionData", "Il2CppQuantum.CorpseMarkerSystem",
                "Il2CppQuantum.CorpseMarkerComponent", "Il2CppQuantum.RaisedMinionSystem",
                "Il2CppQuantum.RaisedMinionComponent", "Il2CppQuantum.MinionComponent",
                "Il2CppQuantum.TeamData", "Il2CppQuantum.TeamUtils", "Il2CppQuantum.SpawningAPI"
            };
            var report = new List<object>();
            foreach (var name in types)
            {
                var type = assembly.GetType(name, throwOnError: true)!;
                report.Add(new {
                    Type = name,
                    Methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                        .Where(m => !m.IsSpecialName).Select(m => m.ToString()).ToArray(),
                    Properties = type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                        .Select(p => p.ToString()).ToArray()
                });
            }
            // Only our own diagnostic file is written. It contains signatures, not player data.
            var output = Path.Combine(game, "UserData", "Necromancer");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "runtime-api-report.json"), JsonSerializer.Serialize(new {
                Build = build, Mode = "ReadOnlyDiagnostics", GameplayHooks = 0, Types = report
            }, new JsonSerializerOptions { WriteIndented = true }));
            _verified = true;
            LoggerInstance.Msg($"Build {build} verified. Resolved {types.Length} API types. READ-ONLY DIAGNOSTICS: gameplay hooks=0, resurrection not implemented.");
        }
        catch (Exception error)
        {
            LoggerInstance.Error($"Diagnostics stopped: {error.GetType().Name}: {error.Message}");
        }
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        if (_verified) LoggerInstance.Msg($"Scene loaded: {sceneName} (index {buildIndex}).");
    }

    private static string FileDigest(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }
}
