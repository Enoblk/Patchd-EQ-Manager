namespace PatchdEQManager.Models;

public sealed class PatchdChannel
{
    public int Index { get; init; }
    public string Name { get; init; } = "";
    public int EqBandCount { get; init; }
    public override string ToString() => Name;
}
