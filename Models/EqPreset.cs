namespace PatchdEQManager.Models;

public sealed class EqPreset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New preset";
    public double PreampDb { get; set; }
    public List<EqFilter> Filters { get; set; } = [];

    public EqPreset Copy(string? newName = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = newName ?? $"{Name} Copy",
        PreampDb = PreampDb,
        Filters = Filters.Select(f => f.Copy()).ToList()
    };
}
