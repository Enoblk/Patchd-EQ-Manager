using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows;
using PatchdEQManager.Infrastructure;
using PatchdEQManager.Models;
using PatchdEQManager.Services;

namespace PatchdEQManager.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly PresetRepository _repository = new();
    private readonly PatchdStoreService _patchd = new();
    private EqPreset? _selectedPreset;
    private PatchdChannel? _selectedChannel;
    private PatchdChannel? _copyTargetChannel;
    private EqFilter? _selectedFilter;
    private string _presetName = "New preset";
    private string _status = "Ready";
    private string _storePath;
    private double _preampDb;

    public ObservableCollection<EqPreset> Presets { get; } = [];
    public ObservableCollection<EqFilter> Filters { get; } = [];
    public ObservableCollection<PatchdChannel> Channels { get; } = [];

    public EqPreset? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (!Set(ref _selectedPreset, value) || value is null) return;
            PresetName = value.Name;
            PreampDb = value.PreampDb;
            Filters.Clear();
            foreach (var filter in value.Filters.Select(f => f.Copy()))
                Filters.Add(filter);
            OnPropertyChanged(nameof(FilterCountText));
        }
    }

    public ObservableCollection<PatchdEqNode> SourceNodes { get; } = [];
    public ObservableCollection<PatchdEqNode> TargetNodes { get; } = [];
    private PatchdEqNode? _sourceNode, _targetNode;
    public PatchdEqNode? SourceNode { get => _sourceNode; set => Set(ref _sourceNode, value); }
    public PatchdEqNode? TargetNode { get => _targetNode; set => Set(ref _targetNode, value); }
    private string LabelPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PatchdEQManager", "node-labels.json");
    private Dictionary<string,string> Labels = new();
    private string Key(int id) => Path.GetFullPath(StorePath).ToUpperInvariant() + "|" + id;
    private void ReloadNodes(bool target)
    {
        var channel = target ? CopyTargetChannel : SelectedChannel;
        var items = target ? TargetNodes : SourceNodes;
        var oldId = (target ? TargetNode : SourceNode)?.Id;
        items.Clear();
        try {
            if (channel is not null) foreach(var node in _patchd.LoadNodes(StorePath, channel.Index))
                items.Add(node.Id is int id && Labels.TryGetValue(Key(id), out var label) ? node with { Name = label } : node);
        } catch(Exception ex) { Status = ex.Message; }
        var choice = items.FirstOrDefault(n => n.Id == oldId && oldId != null) ?? (target ? items.LastOrDefault() : items.FirstOrDefault());
        if(target) TargetNode = choice; else SourceNode = choice;
    }
    public void NameNode()
    {
        if(SourceNode?.Id is not int id) return;
        Labels[Key(id)] = PresetName.Trim();
        File.WriteAllText(LabelPath, System.Text.Json.JsonSerializer.Serialize(Labels));
        ReloadNodes(false); ReloadNodes(true); Status = "Local EQ label saved.";
    }
    public void EditNode(string action)
    {
        if(SelectedChannel is null || SourceNode?.Id is not int id) return;
        if(MessageBox.Show($"{action} EQ #{id} on {SelectedChannel.Name}? Patchd will restart; its tray process may be terminated after backup.", "EQ rack", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try {
            var index = SelectedChannel.Index;
            var backup = PatchdRestartService.Apply(StorePath, index, id, () => action == "Duplicate" ? _patchd.CopyEqBetweenInputs(StorePath, index, index, id, null) : _patchd.EditNode(StorePath, index, id, action));
            ReloadNodes(false); ReloadNodes(true); Status = $"{action} completed. Backup: {backup}";
        } catch(Exception ex) { Status = ex.Message; }
    }
    public PatchdChannel? SelectedChannel
    {
        get => _selectedChannel;
        set { if(Set(ref _selectedChannel, value)) ReloadNodes(false); }
    }

    public PatchdChannel? CopyTargetChannel
    {
        get => _copyTargetChannel;
        set { if(Set(ref _copyTargetChannel, value)) ReloadNodes(true); }
    }

    public EqFilter? SelectedFilter
    {
        get => _selectedFilter;
        set => Set(ref _selectedFilter, value);
    }

    public string PresetName
    {
        get => _presetName;
        set => Set(ref _presetName, value);
    }

    public double PreampDb
    {
        get => _preampDb;
        set => Set(ref _preampDb, value);
    }

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    public string StorePath
    {
        get => _storePath;
        set => Set(ref _storePath, value);
    }

    public string FilterCountText => $"{Filters.Count} filters";

    public ICommand SaveCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand DuplicateCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand AddFilterCommand { get; }
    public ICommand RemoveFilterCommand { get; }
    public ICommand LoadChannelEqCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand CopyChannelEqCommand { get; }
    public ICommand RefreshChannelsCommand { get; }

    public MainViewModel()
    {
        _storePath = _patchd.DefaultStorePath;
        try { if(File.Exists(LabelPath)) Labels = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(LabelPath)) ?? new(); } catch { }

        foreach (var preset in _repository.Load())
            Presets.Add(preset);

        if (Presets.Count == 0)
        {
            var starter = new EqPreset { Name = "New EQ preset" };
            Presets.Add(starter);
        }
        SelectedPreset = Presets[0];

        SaveCommand = new RelayCommand(_ => SaveSelected());
        SaveAsCommand = new RelayCommand(_ => SaveAs());
        DuplicateCommand = new RelayCommand(_ => Duplicate());
        DeleteCommand = new RelayCommand(_ => DeleteSelected());
        AddFilterCommand = new RelayCommand(_ => AddFilter());
        RemoveFilterCommand = new RelayCommand(_ => RemoveSelectedFilter());
        LoadChannelEqCommand = new RelayCommand(_ => LoadSelectedChannelEq());
        ApplyCommand = new RelayCommand(_ => ApplyToSelectedChannel());
        CopyChannelEqCommand = new RelayCommand(_ => CopyToTargetChannel());
        RefreshChannelsCommand = new RelayCommand(_ => RefreshChannels());

        RefreshChannels();
    }

    public void ImportText(string text, string name)
    {
        var imported = EqualizerApoParser.Parse(text, name);
        SelectedPreset = null;
        PresetName = imported.Name;
        PreampDb = imported.PreampDb;
        Filters.Clear();
        foreach (var filter in imported.Filters)
            Filters.Add(filter);
        Status = $"Imported {Filters.Count} filters. Save As to add this to your preset library.";
        OnPropertyChanged(nameof(FilterCountText));
    }

    public void ExportPreset(string path)
    {
        var preset = BuildCurrentPreset();
        File.WriteAllText(path, EqualizerApoParser.Export(preset));
        Status = $"Exported {preset.Name} to {path}";
    }

    public void SetStorePath(string path)
    {
        StorePath = path;
        RefreshChannels();
    }

    public void RefreshChannels()
    {
        Channels.Clear();
        try
        {
            if (File.Exists(StorePath))
            {
                foreach (var channel in _patchd.LoadChannels(StorePath))
                    Channels.Add(channel);
                SelectedChannel = Channels.FirstOrDefault();
                CopyTargetChannel = Channels.Skip(1).FirstOrDefault() ?? Channels.FirstOrDefault();
                Status = $"Loaded {Channels.Count} Patchd input channels.";
            }
            else
            {
                Status = "Patchd store.json not found. Select the file using Open Store.";
            }
        }
        catch (Exception ex)
        {
            Status = "Could not read Patchd store: " + ex.Message;
        }
    }

    private EqPreset BuildCurrentPreset() => new()
    {
        Id = Guid.NewGuid(),
        Name = string.IsNullOrWhiteSpace(PresetName) ? "Untitled EQ" : PresetName.Trim(),
        PreampDb = PreampDb,
        Filters = Filters.Select(f => f.Copy()).ToList()
    };

    private void SaveSelected()
    {
        if (SelectedPreset is null)
        {
            SaveAs();
            return;
        }

        SelectedPreset.Name = string.IsNullOrWhiteSpace(PresetName) ? "Untitled EQ" : PresetName.Trim();
        SelectedPreset.PreampDb = PreampDb;
        SelectedPreset.Filters = Filters.Select(f => f.Copy()).ToList();
        _repository.Save(Presets);
        System.Windows.Data.CollectionViewSource.GetDefaultView(Presets).Refresh();
        PresetsViewRefresh();
        Status = $"Saved preset: {SelectedPreset.Name}";
    }

    private void SaveAs()
    {
        var preset = BuildCurrentPreset();
        var baseName = preset.Name;
        int suffix = 2;
        while (Presets.Any(p => p.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase)))
            preset.Name = $"{baseName} ({suffix++})";
        Presets.Add(preset);
        _repository.Save(Presets);
        SelectedPreset = preset;
        Status = $"Saved new preset: {preset.Name}";
    }

    private void Duplicate()
    {
        var source = BuildCurrentPreset();
        var copy = source.Copy($"{source.Name} Copy");
        var suffix = 2;
        var baseName = copy.Name;
        while (Presets.Any(p => p.Name.Equals(copy.Name, StringComparison.OrdinalIgnoreCase)))
            copy.Name = $"{baseName} {suffix++}";
        Presets.Add(copy);
        _repository.Save(Presets);
        SelectedPreset = copy;
        Status = $"Duplicated preset: {copy.Name}";
    }

    private void DeleteSelected()
    {
        if (SelectedPreset is null) return;
        var removed = SelectedPreset;
        Presets.Remove(removed);
        if (Presets.Count == 0)
            Presets.Add(new EqPreset { Name = "New EQ preset" });
        SelectedPreset = Presets[0];
        _repository.Save(Presets);
        Status = $"Deleted preset: {removed.Name}";
    }

    private void AddFilter()
    {
        var next = Filters.Count == 0 ? 1 : Filters.Max(f => f.Number) + 1;
        var filter = new EqFilter { Number = next, FrequencyHz = 1000, GainDb = 0, Q = 1 };
        Filters.Add(filter);
        SelectedFilter = filter;
        OnPropertyChanged(nameof(FilterCountText));
    }

    private void RemoveSelectedFilter()
    {
        if (SelectedFilter is null) return;
        Filters.Remove(SelectedFilter);
        SelectedFilter = null;
        OnPropertyChanged(nameof(FilterCountText));
    }

    private void LoadSelectedChannelEq()
    {
        if (SelectedChannel is null || SourceNode?.Id is not int id) return;
        try
        {
            var loaded = _patchd.LoadChannelEq(StorePath, SelectedChannel.Index, SourceNode.Name, id);
            SelectedPreset = null;
            PresetName = $"{SelectedChannel.Name} — {SourceNode.Name}";
            PreampDb = 0;
            Filters.Clear();
            foreach (var filter in loaded.Filters)
                Filters.Add(filter);
            Status = $"Loaded {Filters.Count} EQ bands from {SelectedChannel.Name}. Patchd store does not expose preamp in the inspected EQ node.";
            OnPropertyChanged(nameof(FilterCountText));
        }
        catch (Exception ex)
        {
            Status = "Could not load channel EQ: " + ex.Message;
        }
    }

    private void ApplyToSelectedChannel()
    {
        if (SelectedChannel is null || SourceNode is null) return;
        var confirmation = MessageBox.Show(
            $"Apply the current EQ to {SelectedChannel.Name} / {SourceNode.Display}?\n\nPatchd will restart automatically if running; its tray process may be terminated after backup. A timestamped store.json backup will be created. Preamp is NOT applied; set gain manually to avoid clipping.",
            "Apply EQ to Patchd", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes) return;
        try
        {
            var index = SelectedChannel.Index;
            var nodeId = SourceNode.Id;
            var preset = BuildCurrentPreset();
            var backup = PatchdRestartService.Apply(StorePath, index, nodeId, () => _patchd.ApplyPresetToInput(StorePath, index, preset, nodeId));
            Status = $"Applied EQ to {SelectedChannel.Name}. Backup: {backup}. Preamp remains in the preset/export only.";
            RefreshChannelsAfterWrite();
        }
        catch (Exception ex)
        {
            Status = "Apply failed: " + ex.Message;
        }
    }

    private void CopyToTargetChannel()
    {
        if (SelectedChannel is null || CopyTargetChannel is null || SourceNode?.Id is not int id || TargetNode is null) return;
        var confirmation = MessageBox.Show(
            $"Copy the EQ node from {SelectedChannel.Name} / {SourceNode.Display} to {CopyTargetChannel.Name} / {TargetNode.Display}?\n\nPatchd will restart; its tray process may be terminated after backup. A timestamped store.json backup will be created.",
            "Copy EQ between Patchd channels", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes) return;
        try
        {
            var source = SelectedChannel.Index; var target = CopyTargetChannel.Index; var targetId = TargetNode.Id;
            var backup = PatchdRestartService.Apply(StorePath, source, id, () => _patchd.CopyEqBetweenInputs(StorePath, source, target, id, targetId), target, targetId);
            Status = $"Copied EQ from {SelectedChannel.Name} to {CopyTargetChannel.Name}. Backup: {backup}";
            RefreshChannelsAfterWrite();
        }
        catch (Exception ex)
        {
            Status = "Copy failed: " + ex.Message;
        }
    }

    private void RefreshChannelsAfterWrite()
    {
        var selectedIndex = SelectedChannel?.Index;
        var targetIndex = CopyTargetChannel?.Index;
        var refreshed = _patchd.LoadChannels(StorePath);
        Channels.Clear();
        foreach (var channel in refreshed)
            Channels.Add(channel);
        SelectedChannel = Channels.FirstOrDefault(c => c.Index == selectedIndex);
        CopyTargetChannel = Channels.FirstOrDefault(c => c.Index == targetIndex);
    }

    private void PresetsViewRefresh()
    {
        var current = SelectedPreset;
        OnPropertyChanged(nameof(Presets));
        SelectedPreset = null;
        SelectedPreset = current;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
