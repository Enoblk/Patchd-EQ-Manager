using System.Diagnostics;
using System.Threading;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

namespace PatchdEQManager.Services;

internal static class PatchdRestartService
{
    private static Process[] Running() => Process.GetProcessesByName("patchd");
    public static string BackupFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PatchdEQManager", "Backups");
    public static string Backup(string path, string kind)
    {
        Directory.CreateDirectory(BackupFolder);
        var destination = Path.Combine(BackupFolder, $"{kind}-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.json");
        File.Copy(path, destination, false);
        return destination;
    }
    public static string Apply(string path, int index, int? nodeId, Func<string> write, int? targetIndex = null, int? targetId = null)
    {
        var before = Identity(path, index, nodeId);
        var target = targetIndex.HasValue ? Identity(path, targetIndex.Value, targetId) : null;
        return Execute(path, () => {
            if (before != Identity(path, index, nodeId) || (targetIndex.HasValue && target != Identity(path, targetIndex.Value, targetId)))
                throw new InvalidOperationException("Selected channel or EQ changed; refresh and retry.");
            return write();
        });
    }
    public static string Execute(string path, Func<string> write)
    {
        var processes = Running();
        if (processes.Length == 0) return write();
        var exe = DiscoverExecutable(processes);
        foreach (var p in processes) Verify(p, exe);
        var backup = Backup(path, "before-restart");
        try
        {
            foreach (var p in processes) if (!p.HasExited && p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow();
            Thread.Sleep(700);
            if (Running().Length > 0)
            {
                // Stability is a heuristic, not proof that all in-memory settings were saved.
                var timer = Stopwatch.StartNew();
                var previous = ""; int stable = 0;
                while (timer.Elapsed < TimeSpan.FromSeconds(6))
                {
                    var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
                    stable = hash == previous ? stable + 1 : 0;
                    previous = hash;
                    if (stable >= 3) break;
                    Thread.Sleep(350);
                }
                if (stable < 3) throw new InvalidOperationException("Patchd configuration is still changing; no EQ changes made.");
                Backup(path, "before-terminate");
                foreach (var p in Running())
                {
                    Verify(p, exe);
                    if (!p.HasExited) { p.Kill(); if (!p.WaitForExit(5000)) throw new InvalidOperationException("Patchd did not exit."); }
                }
            }
            if (Running().Length != 0) throw new InvalidOperationException("Patchd is still running; no write performed.");
            return write();
        }
        finally
        {
            if (Running().Length == 0)
            {
                try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
                catch (Exception ex) { throw new InvalidOperationException($"Patchd relaunch failed. Original backup: {backup}. Launch manually. {ex.Message}", ex); }
            }
        }
    }
    // Resolve the executable from the running instance, not a hardcoded installation directory.
    // Refuse ambiguous instances or unexpected executable metadata before touching the mixer.
    private static string DiscoverExecutable(Process[] processes)
    {
        var paths = processes.Where(p => !p.HasExited)
            .Select(p => p.MainModule?.FileName ?? throw new InvalidOperationException("Cannot identify the running Patchd executable."))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length != 1) throw new InvalidOperationException("Patchd installation is ambiguous or no longer running.");
        var exe = Path.GetFullPath(paths[0]);
        if (!File.Exists(exe) || !string.Equals(Path.GetFileName(exe), "patchd.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected Patchd executable; refusing to restart.");
        var info = FileVersionInfo.GetVersionInfo(exe);
        if (!string.Equals(info.ProductName?.Trim(), "Patchd", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(info.FileDescription?.Trim(), "Patchd", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot verify Patchd executable metadata; close Patchd manually before applying.");
        return exe;
    }
    private static void Verify(Process p, string exe)
    {
        if (!p.HasExited && !string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected Patchd executable path; refusing to terminate.");
    }
    private static string Identity(string path, int index, int? nodeId)
    {
        var root = JsonNode.Parse(File.ReadAllText(path));
        var snap = JsonNode.Parse(root!["mixer"]!["snapshot"]!.GetValue<string>());
        var channel = PatchdStoreService.GetInput(snap!.AsObject(), index);
        var node = nodeId.HasValue ? (channel["dspRack"] as JsonArray)?.OfType<JsonObject>().SingleOrDefault(n => n["id"]?.GetValue<int>() == nodeId && n["nodeType"]?.GetValue<int>() == 3) : null;
        if (nodeId.HasValue && node is null) throw new InvalidOperationException("Selected EQ node no longer exists.");
        return string.Join("|", index, channel["sourceType"]?.ToString(), channel["deviceId"]?.ToString(), channel["deviceContainerId"]?.ToString(), channel["customLabel"]?.ToString(), nodeId?.ToString());
    }
    public static void ReplaceFromFile(string path, string source)
    {
        var root = JsonNode.Parse(File.ReadAllText(source))!.AsObject();
        _ = JsonNode.Parse(root["mixer"]!["snapshot"]!.GetValue<string>())!.AsObject();
        if (Running().Length != 0) throw new InvalidOperationException("Patchd still running.");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.Copy(source, temp); File.Replace(temp, path, null); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
