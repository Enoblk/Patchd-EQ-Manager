using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PatchdEQManager.Models;

namespace PatchdEQManager.Services;

public sealed class PatchdStoreService
{
    // In the supplied Patchd store, nodeType 3 contains EQ "bands".
    // Band type 0/1/2 is inferred as PK/LS/HS from the saved data.
    // Verify against a disposable test channel before relying on shelf mappings.
    private static readonly Dictionary<string, int> TypeToPatchd = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PK"] = 0,
        ["LS"] = 1,
        ["HS"] = 2
    };

    private static readonly Dictionary<int, string> PatchdToType = new()
    {
        [0] = "PK",
        [1] = "LS",
        [2] = "HS"
    };

    public string DefaultStorePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "com.patchd.app",
        "store.json");

    public List<PatchdChannel> LoadChannels(string path)
    {
        var snapshot = ReadSnapshot(path);
        var inputs = snapshot["selectableInputs"] as JsonArray
            ?? throw new InvalidDataException("The Patchd snapshot has no selectableInputs array.");
        var result = new List<PatchdChannel>();
        int visible = VisibleSelectableCount(snapshot, inputs);
        for (int i = 0; i < visible; i++)
        {
            if (inputs[i] is JsonObject channel)
                AddChannel(result, channel, i, $"Input {i + 1}");
        }
        if (snapshot["fixedInputs"] is JsonArray fixedInputs)
        {
            for (int i = 0; i < fixedInputs.Count; i++)
            {
                if (fixedInputs[i] is not JsonObject channel) continue;
                string fallback = GetInt(channel["sourceType"], -1) switch
                {
                    5 => "Desktop",
                    2 => "Communications",
                    _ => $"Fixed input {i + 1}"
                };
                AddChannel(result, channel, -1 - i, fallback);
            }
        }
        return result;
    }

    private static int VisibleSelectableCount(JsonObject snapshot, JsonArray inputs) =>
        Math.Clamp(GetInt(snapshot["selectableVisible"], inputs.Count), 0, inputs.Count);

    private static void AddChannel(List<PatchdChannel> result, JsonObject channel, int key, string fallback)
    {
        var label = GetString(channel["customLabel"]);
        var device = GetString(channel["deviceName"]);
        string name = !string.IsNullOrWhiteSpace(label) ? label :
            !string.IsNullOrWhiteSpace(device) ? device : fallback;
        int count = FindEqNode(channel)?["bands"] is JsonArray bands ? bands.Count : 0;
        result.Add(new PatchdChannel { Index = key, Name = name, EqBandCount = count });
    }

    public EqPreset LoadChannelEq(string path, int channelIndex, string name, int nodeId)
    {
        var snapshot = ReadSnapshot(path);
        var channel = GetInput(snapshot, channelIndex);
        var node = RequireEq(channel, nodeId);
        var preset = new EqPreset { Name = name };
        if (node?["bands"] is not JsonArray bands)
            return preset;

        var number = 1;
        foreach (var item in bands.OfType<JsonObject>())
        {
            var rawType = GetInt(item["type"], -1);
            preset.Filters.Add(new EqFilter
            {
                Number = number++,
                Enabled = GetBool(item["enabled"], true),
                Type = PatchdToType.TryGetValue(rawType, out var mapped) ? mapped : $"PATCHD_{rawType}",
                FrequencyHz = GetDouble(item["frequency"], 1000),
                GainDb = GetDouble(item["gainDb"], 0),
                Q = GetDouble(item["Q"], 1)
            });
        }
        return preset;
    }

    public string ApplyPresetToInput(string path, int channelIndex, EqPreset preset, int? nodeId)
    {
        foreach (var filter in preset.Filters)
        {
            if (!double.IsFinite(filter.FrequencyHz) || filter.FrequencyHz < 20 || filter.FrequencyHz > 20000 || !double.IsFinite(filter.GainDb) || Math.Abs(filter.GainDb) > 24 || !double.IsFinite(filter.Q) || filter.Q <= 0 || filter.Q > 30)
                throw new InvalidOperationException("Filter values outside the supported editor range; check frequency, gain and Q.");
            if (!TypeToPatchd.ContainsKey(filter.Type))
                throw new InvalidOperationException($"Patchd mapping for {filter.Type} is not verified. This filter was not applied.");
        }

        var (root, snapshot, mixer) = ReadDocument(path);
        var channel = GetInput(snapshot, channelIndex);
        var rack = channel["dspRack"] as JsonArray;
        if (rack is null)
        {
            rack = new JsonArray();
            channel["dspRack"] = rack;
        }

        var eqNode = nodeId is int existing ? RequireEq(channel, existing) : null;
        var nextId = GetNextId(snapshot, rack);
        if (eqNode is null)
        {
            eqNode = new JsonObject
            {
                ["id"] = nextId++,
                ["nodeType"] = 3,
                ["bypassed"] = false,
                ["params"] = new JsonObject(),
                ["bands"] = new JsonArray()
            };
            rack.Add(eqNode);
        }

        var newBands = new JsonArray();
        foreach (var filter in preset.Filters)
        {
            newBands.Add(new JsonObject
            {
                ["id"] = nextId++,
                ["type"] = TypeToPatchd[filter.Type],
                ["frequency"] = filter.FrequencyHz,
                ["gainDb"] = filter.GainDb,
                ["Q"] = filter.Q,
                ["enabled"] = filter.Enabled
            });
        }

        eqNode["bands"] = newBands;
        snapshot["nextNodeId"] = nextId;

        SaveDocument(path, root, snapshot, mixer);
        return MakeBackupPath(path);
    }

    public string CopyEqBetweenInputs(string path, int sourceIndex, int targetIndex, int sourceId, int? targetId)
    {
        if (sourceIndex == targetIndex && sourceId == targetId)
            throw new InvalidOperationException("Choose two different channels.");

        var (root, snapshot, mixer) = ReadDocument(path);
        var source = GetInput(snapshot, sourceIndex);
        var target = GetInput(snapshot, targetIndex);
        var sourceEq = RequireEq(source, sourceId);
        if (sourceEq is null)
            throw new InvalidOperationException("The source channel does not contain a Patchd EQ node.");

        var targetRack = target["dspRack"] as JsonArray;
        if (targetRack is null)
        {
            targetRack = new JsonArray();
            target["dspRack"] = targetRack;
        }

        var targetEq = targetId is int existing ? RequireEq(target, existing) : null;
        var nextId = GetNextId(snapshot, targetRack);
        var clone = (JsonObject)sourceEq.DeepClone();
        clone["id"] = targetId ?? nextId++;
        if (clone["bands"] is JsonArray bands)
        {
            foreach (var band in bands.OfType<JsonObject>())
                band["id"] = nextId++;
        }

        if (targetEq is not null)
        {
            var targetPosition = targetRack.IndexOf(targetEq);
            targetRack[targetPosition] = clone;
        }
        else
        {
            targetRack.Add(clone);
        }

        snapshot["nextNodeId"] = nextId;
        SaveDocument(path, root, snapshot, mixer);
        return MakeBackupPath(path);
    }

    public List<PatchdEqNode> LoadNodes(string path, int index)
    {
        var channel = GetInput(ReadSnapshot(path), index);
        var result = new List<PatchdEqNode>();
        if (channel["dspRack"] is JsonArray rack)
            foreach (var node in rack.OfType<JsonObject>().Where(n => GetInt(n["nodeType"], -1) == 3))
                result.Add(new PatchdEqNode(GetInt(node["id"], -1), $"EQ {result.Count + 1}", (node["bands"] as JsonArray)?.Count ?? 0, GetBool(node["bypassed"], false)));
        result.Add(new PatchdEqNode(null, "New EQ", 0, false));
        return result;
    }
    private static JsonObject RequireEq(JsonObject channel, int id) =>
        (channel["dspRack"] as JsonArray)?.OfType<JsonObject>().SingleOrDefault(n => GetInt(n["nodeType"], -1) == 3 && GetInt(n["id"], -1) == id)
        ?? throw new InvalidOperationException("Selected EQ no longer exists; refresh channels.");
    public string EditNode(string path, int index, int id, string action)
    {
        var (root, snapshot, mixer) = ReadDocument(path);
        var channel = GetInput(snapshot, index);
        var node = RequireEq(channel, id);
        var rack = channel["dspRack"]!.AsArray();
        var position = rack.IndexOf(node);
        switch (action)
        {
            case "Delete": rack.RemoveAt(position); break;
            case "Bypass": node["bypassed"] = !GetBool(node["bypassed"], false); break;
            case "Up": case "Down":
                var destination = position + (action == "Up" ? -1 : 1);
                if (destination < 0 || destination >= rack.Count) throw new InvalidOperationException("Already at the end of the rack.");
                rack.RemoveAt(position); rack.Insert(destination, node); break;
            default: throw new InvalidOperationException("Unknown action.");
        }
        SaveDocument(path, root, snapshot, mixer);
        return MakeBackupPath(path);
    }
    private static JsonObject ReadSnapshot(string path) => ReadDocument(path).Snapshot;

    private static (JsonObject Root, JsonObject Snapshot, JsonObject Mixer) ReadDocument(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Patchd store.json was not found.", path);

        var root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidDataException("Patchd store.json is not a JSON object.");
        var mixer = root["mixer"] as JsonObject
            ?? throw new InvalidDataException("The store file has no mixer object.");
        var snapshotText = GetString(mixer["snapshot"]);
        if (string.IsNullOrWhiteSpace(snapshotText))
            throw new InvalidDataException("The mixer snapshot is empty.");

        var snapshot = JsonNode.Parse(snapshotText) as JsonObject
            ?? throw new InvalidDataException("The mixer snapshot is not a JSON object.");
        return (root, snapshot, mixer);
    }

    // Non-negative keys address selectableInputs; negative keys encode fixedInputs
    // as -(array index + 1). Keys remain stable when selectableVisible changes.
    internal static JsonObject GetInput(JsonObject snapshot, int index)
    {
        var fixedInput = index < 0;
        var arrayName = fixedInput ? "fixedInputs" : "selectableInputs";
        var inputs = snapshot[arrayName] as JsonArray
            ?? throw new InvalidDataException($"No {arrayName} array exists.");
        int slot = fixedInput ? -(index + 1) : index;
        int count = fixedInput ? inputs.Count : VisibleSelectableCount(snapshot, inputs);
        if (slot < 0 || slot >= count || inputs[slot] is not JsonObject channel)
            throw new ArgumentOutOfRangeException(nameof(index), "The selected input channel is missing or hidden. Refresh channels.");
        return channel;
    }

    private static JsonObject? FindEqNode(JsonObject channel)
    {
        if (channel["dspRack"] is not JsonArray rack)
            return null;

        // Prefer the first nodeType 3 with bands; otherwise use the first empty EQ node.
        return rack.OfType<JsonObject>()
            .Where(n => GetInt(n["nodeType"], -1) == 3)
            .OrderByDescending(n => n["bands"] is JsonArray a && a.Count > 0)
            .FirstOrDefault();
    }

    private static int GetNextId(JsonObject snapshot, JsonArray rack)
    {
        var next = GetInt(snapshot["nextNodeId"], 1);
        foreach (var node in rack.OfType<JsonObject>())
        {
            next = Math.Max(next, GetInt(node["id"], 0) + 1);
            if (node["bands"] is JsonArray bands)
                foreach (var band in bands.OfType<JsonObject>())
                    next = Math.Max(next, GetInt(band["id"], 0) + 1);
        }
        return next;
    }

    private static void SaveDocument(string path, JsonObject root, JsonObject snapshot, JsonObject mixer)
    {
        var running = Process.GetProcesses()
            .Where(p => p.Id != Environment.ProcessId &&
                        p.ProcessName.Contains("patchd", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (running.Count > 0)
            throw new InvalidOperationException("Patchd appears to be running. Close Patchd before applying changes so its in-memory mixer state cannot overwrite this file.");

        mixer["snapshot"] = snapshot.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
        mixer["savedAtUtc"] = DateTime.UtcNow.ToString("O");

        var directory = Path.GetDirectoryName(path)!;
        var temp = Path.Combine(directory, $"store.json.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        var backup = path + ".backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6];
        try
        {
            File.Replace(temp, path, backup, true);
        }
        catch
        {
            if (File.Exists(temp))
                File.Delete(temp);
            throw;
        }
    }

    private static string MakeBackupPath(string path)
    {
        var directory = Path.GetDirectoryName(path)!;
        var pattern = Path.GetFileName(path) + ".backup-*";
        var newest = Directory.GetFiles(directory, pattern)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        return newest ?? "(backup path unavailable)";
    }

    private static string GetString(JsonNode? node)
    {
        try { return node?.GetValue<string>() ?? ""; }
        catch { return node?.ToString() ?? ""; }
    }

    private static int GetInt(JsonNode? node, int fallback)
    {
        try { return node?.GetValue<int>() ?? fallback; }
        catch
        {
            return int.TryParse(node?.ToString(), out var value) ? value : fallback;
        }
    }

    private static double GetDouble(JsonNode? node, double fallback)
    {
        try { return node?.GetValue<double>() ?? fallback; }
        catch
        {
            return double.TryParse(node?.ToString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
        }
    }

    private static bool GetBool(JsonNode? node, bool fallback)
    {
        try { return node?.GetValue<bool>() ?? fallback; }
        catch { return fallback; }
    }
}
