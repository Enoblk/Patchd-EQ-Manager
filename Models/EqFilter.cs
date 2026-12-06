namespace PatchdEQManager.Models;

public sealed class EqFilter
{
    public int Number { get; set; }
    public bool Enabled { get; set; } = true;
    public string Type { get; set; } = "PK";
    public double FrequencyHz { get; set; } = 1000;
    public double GainDb { get; set; }
    public double Q { get; set; } = 1.0;

    public EqFilter Copy() => new()
    {
        Number = Number,
        Enabled = Enabled,
        Type = Type,
        FrequencyHz = FrequencyHz,
        GainDb = GainDb,
        Q = Q
    };
}
