namespace RebootTo;

/// <summary>A bootable Windows OS loader returned by BCDEdit.</summary>
public sealed class BootEntry
{
    public required string Type { get; init; }
    public required string Identifier { get; init; }
    public required string Description { get; init; }
    public string DisplayName => $"{Description}    ({Identifier})";
}
