namespace AltGuard.Core.Config;

public sealed class Preset
{
    public const int MaxRegexLength = 250;

    public string Name { get; set; } = "";
    public string Regex { get; set; } = "";
    public string Notes { get; set; } = "";

    public bool TooLong => Regex.Length > MaxRegexLength;
}
