using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Necromancer.Experimental;

internal sealed class ArmySaveStore
{
    private readonly string _directory;
    private readonly Action<string> _log;
    private readonly object _gate = new();
    private Task _writer = Task.CompletedTask;
    private string? _lastError;
    internal bool IsWriting { get { lock (_gate) return !_writer.IsCompleted; } }
    internal string? LastError => Volatile.Read(ref _lastError);
    private readonly HashSet<string> _preserveBackup = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal ArmySaveStore(string directory, Action<string> log) { _directory = directory; _log = log; }
    private string PathFor(string character, string realm)
        => Path.Combine(_directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(character + ":" + realm))) + ".json");

    internal ArmyDocument Load(string character, string realm)
    {
        Flush();
        var path = PathFor(character, realm);
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return new() { CharacterId = character, RealmId = realm };
        Exception? first = null;
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var document = JsonSerializer.Deserialize<ArmyDocument>(File.ReadAllText(candidate), Json)
                    ?? throw new InvalidDataException("Empty army document.");
                if (document.CharacterId != character || document.RealmId != realm) throw new InvalidDataException("Army profile mismatch.");
                _ = new ArmyLedger(document);
                if (candidate != path)
                {
                    _preserveBackup.Add(path);
                    _log("Army save recovered from backup; damaged primary will not replace that backup.");
                }
                return document;
            }
            catch (Exception error) when (error is IOException or JsonException or InvalidDataException or ArgumentException)
            { first ??= error; }
        }
        throw new InvalidDataException("Army save could not be loaded; files preserved and saving blocked for this profile.", first);
    }

    internal void Save(ArmyDocument document)
    {
        // Snapshots contain immutable member records and private collection copies.
        // Serialize/write off the simulation thread, preserving request order.
        lock (_gate)
            _writer = _writer.ContinueWith(_ =>
            {
                try { Write(document); Volatile.Write(ref _lastError, null); }
                catch (Exception error) { Volatile.Write(ref _lastError, error.Message); _log("Army save FAILED; previous file retained: " + error); }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private void Write(ArmyDocument document)
    {
        Directory.CreateDirectory(_directory);
        var path = PathFor(document.CharacterId, document.RealmId);
        var temporary = path + ".tmp";
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, Json));
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        { file.Write(bytes); file.Flush(true); }
        if (File.Exists(path))
        {
            if (_preserveBackup.Remove(path)) File.Move(temporary, path, true);
            else File.Replace(temporary, path, path + ".bak");
        }
        else File.Move(temporary, path);
    }
    internal void Flush() { Task writer; lock (_gate) writer = _writer; writer.GetAwaiter().GetResult(); }
}
