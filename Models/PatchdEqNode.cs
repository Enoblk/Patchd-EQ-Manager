namespace PatchdEQManager.Models;
public sealed record PatchdEqNode(int? Id, string Name, int Bands, bool Bypassed)
{
    public string Display => Id is null ? "+ Append new EQ" : $"{Name} · #{Id} · {Bands} bands{(Bypassed ? " · Bypassed" : "")}";
}
