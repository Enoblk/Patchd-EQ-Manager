using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PatchdEQManager.Models;

namespace PatchdEQManager.Services;

public static partial class EqualizerApoParser
{
    [GeneratedRegex(@"Preamp\s*:\s*(?<gain>[-+]?\d+(?:[.,]\d+)?)\s*dB", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PreampRegex();

    [GeneratedRegex(
        @"Filter\s*(?<number>\d+)\s*:\s*(?<enabled>ON|OFF)\s+(?<type>PK|LSC|HSC|LS|HS|LP|HP|NO|AP)\s+Fc\s+(?<freq>[-+]?\d+(?:[.,]\d+)?)\s*Hz\s+Gain\s+(?<gain>[-+]?\d+(?:[.,]\d+)?)\s*dB\s+Q\s+(?<q>[-+]?\d+(?:[.,]\d+)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FilterRegex();

    public static EqPreset Parse(string text, string name = "Imported EQ")
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("The selected text file is empty.");

        text = Regex.Replace(text, @"(?m)^[ \t]*#.*$", "");
        var preset = new EqPreset { Name = name };
        var preamp = PreampRegex().Match(text);
        if (preamp.Success)
            preset.PreampDb = ParseNumber(preamp.Groups["gain"].Value);

        if (Regex.Matches(text, @"\bPreamp\s*:", RegexOptions.IgnoreCase).Count != (preamp.Success ? 1 : 0) || !double.IsFinite(preset.PreampDb))
            throw new FormatException("Invalid or duplicate preamp declaration. No partial import was made.");

        var records = Regex.Matches(text, @"\bFilter\s*\d*\s*:", RegexOptions.IgnoreCase);
        var numbers = new HashSet<int>();
        for (var i = 0; i < records.Count; i++)
        {
            var start = records[i].Index;
            var end = i + 1 < records.Count ? records[i + 1].Index : text.Length;
            var record = text[start..end].Trim();
            // Allow comments and a preamp declaration after the last filter.
            record = Regex.Replace(record, @"(?m)^[ \t]*#.*$", "").Trim();
            record = PreampRegex().Replace(record, "").Trim();
            var match = FilterRegex().Match(record);
            if (!match.Success || match.Index != 0 || match.Length != record.Length)
                throw new FormatException($"Unsupported or malformed filter: {records[i].Value} No partial import was made.");
            if (!int.TryParse(match.Groups["number"].Value, out var number) || number <= 0 || !numbers.Add(number))
                throw new FormatException($"Invalid or duplicate filter number: {records[i].Value}");

            var frequency = ParseNumber(match.Groups["freq"].Value);
            var gain = ParseNumber(match.Groups["gain"].Value);
            var q = ParseNumber(match.Groups["q"].Value);
            if (!double.IsFinite(frequency) || !double.IsFinite(gain) || !double.IsFinite(q) || frequency <= 0 || q <= 0)
                throw new FormatException($"Filter {match.Groups["number"].Value} has an invalid frequency or Q.");

            preset.Filters.Add(new EqFilter
            {
                Number = number,
                Enabled = match.Groups["enabled"].Value.Equals("ON", StringComparison.OrdinalIgnoreCase),
                Type = match.Groups["type"].Value.ToUpperInvariant() switch
                {
                    "LSC" => "LS",
                    "HSC" => "HS",
                    var type => type
                },
                FrequencyHz = frequency,
                GainDb = gain,
                Q = q
            });
        }

        if (preset.Filters.Count == 0)
            throw new FormatException("No supported Equalizer APO filters were found. Expected lines such as: Filter 1: ON PK Fc 1000 Hz Gain -2.0 dB Q 1.000");

        preset.Filters = preset.Filters.OrderBy(f => f.Number).ToList();
        return preset;
    }

    public static string Export(EqPreset preset)
    {
        var sb = new StringBuilder();
        sb.Append("Preamp: ").Append(preset.PreampDb.ToString("R", CultureInfo.InvariantCulture)).AppendLine(" dB");
        var index = 1;
        foreach (var filter in preset.Filters)
        {
            sb.Append("Filter ").Append(index++).Append(": ")
              .Append(filter.Enabled ? "ON " : "OFF ")
              .Append(filter.Type).Append(" Fc ")
              .Append(filter.FrequencyHz.ToString("R", CultureInfo.InvariantCulture)).Append(" Hz Gain ")
              .Append(filter.GainDb.ToString("R", CultureInfo.InvariantCulture)).Append(" dB Q ")
              .Append(filter.Q.ToString("R", CultureInfo.InvariantCulture))
              .AppendLine();
        }
        return sb.ToString();
    }

    private static double ParseNumber(string value)
    {
        var normalized = value.Replace(',', '.');
        return double.Parse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
