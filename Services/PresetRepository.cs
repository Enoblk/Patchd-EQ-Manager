using System.Text.Json;
using System.Text.Json.Serialization;
using PatchdEQManager.Models;

namespace PatchdEQManager.Services;

public sealed class PresetRepository
{
    private readonly string _path;
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public PresetRepository()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PatchdEQManager");
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "presets.json");
    }

    public List<EqPreset> Load()
    {
        if (!File.Exists(_path))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<EqPreset>>(File.ReadAllText(_path), Options) ?? [];
        }
        catch
        {
            var backup = _path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(_path, backup, true);
            return [];
        }
    }

    public void Save(IEnumerable<EqPreset> presets)
    {
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(presets, Options));
        File.Move(temp, _path, true);
    }

    public string FilePath => _path;
}
