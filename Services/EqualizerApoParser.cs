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
        @"Filter\s*(?<number>\d+)\s*:\s*(?<enabled>ON|OFF)\s+(?<type>PK|LS|HS|LP|HP|NO|AP)\s+Fc\s+(?<freq>[-+]?\d+(?:[.,]\d+)?)\s*Hz\s+Gain\s+(?<gain>[-+]?\d+(?:[.,]\d+)?)\s*dB\s+Q\s+(?<q>[-+]?\d+(?:[.,]\d+)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FilterRegex();

    public static EqPreset Parse(string text, string name = "Imported EQ")
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("The selected text file is empty.");

        var preset = new EqPreset { Name = name };
        var preamp = PreampRegex().Match(text);
        if (preamp.Success)
            preset.PreampDb = ParseNumber(preamp.Groups["gain"].Value);

        foreach (Match match in FilterRegex().Matches(text))
        {
            var frequency = ParseNumber(match.Groups["freq"].Value);
            var gain = ParseNumber(match.Groups["gain"].Value);
            var q = ParseNumber(match.Groups["q"].Value);
            if (frequency <= 0 || q <= 0)
                throw new FormatException($"Filter {match.Groups["number"].Value} has an invalid frequency or Q.");

            preset.Filters.Add(new EqFilter
            {
                Number = int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture),
                Enabled = match.Groups["enabled"].Value.Equals("ON", StringComparison.OrdinalIgnoreCase),
                Type = match.Groups["type"].Value.ToUpperInvariant(),
                FrequencyHz = frequency,
                GainDb = gain,
                Q = q
            });
        }

        if (Regex.Matches(text, @"\bFilter\s*\d+\s*:", RegexOptions.IgnoreCase).Count != preset.Filters.Count)
            throw new FormatException("One or more filter records could not be parsed. No partial import was made.");

        if (preset.Filters.Count == 0)
            throw new FormatException("No supported Equalizer APO filters were found. Expected lines such as: Filter 1: ON PK Fc 1000 Hz Gain -2.0 dB Q 1.000");

        preset.Filters = preset.Filters.OrderBy(f => f.Number).ToList();
        return preset;
    }

    public static string Export(EqPreset preset)
    {
        var sb = new StringBuilder();
        sb.Append("Preamp: ").Append(preset.PreampDb.ToString("0.###", CultureInfo.InvariantCulture)).AppendLine(" dB");
        var index = 1;
        foreach (var filter in preset.Filters)
        {
            sb.Append("Filter ").Append(index++).Append(": ")
              .Append(filter.Enabled ? "ON " : "OFF ")
              .Append(filter.Type).Append(" Fc ")
              .Append(filter.FrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)).Append(" Hz Gain ")
              .Append(filter.GainDb.ToString("0.###", CultureInfo.InvariantCulture)).Append(" dB Q ")
              .Append(filter.Q.ToString("0.###", CultureInfo.InvariantCulture))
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
