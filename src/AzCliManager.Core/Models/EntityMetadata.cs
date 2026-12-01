namespace AzCliManager.Core.Models;

public sealed class EntityMetadata
{
    public bool IsFavorite { get; set; }
    public string? Alias { get; set; }
    public string? TagLabel { get; set; }
    public string? TagColorHex { get; set; }
    public bool IsWarningHighlight { get; set; }

    public bool IsEmpty =>
        !IsFavorite &&
        string.IsNullOrWhiteSpace(Alias) &&
        string.IsNullOrWhiteSpace(TagLabel) &&
        string.IsNullOrWhiteSpace(TagColorHex) &&
        !IsWarningHighlight;
}

public sealed record TagPreset(string Label, string ColorHex, bool IsWarningHighlight)
{
    public static IReadOnlyList<TagPreset> Defaults { get; } =
    [
        new("Produção", "#DC2626", true),
        new("Homologação", "#D97706", false),
        new("Desenvolvimento", "#059669", false),
        new("Sandbox", "#7C3AED", false),
        new("Compartilhado", "#0284C7", false)
    ];
}
