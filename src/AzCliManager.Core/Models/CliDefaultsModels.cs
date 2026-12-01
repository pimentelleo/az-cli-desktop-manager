namespace AzCliManager.Core.Models;

public sealed record CliDefaultItem
{
    public string Name { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
}

public sealed record AzureResourceGroup
{
    public string Name { get; init; } = string.Empty;
    public string Location { get; init; } = string.Empty;
}

public sealed record AzureLocation
{
    public string Name { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;

    public string Label => string.IsNullOrWhiteSpace(DisplayName)
        ? Name
        : $"{DisplayName} ({Name})";
}
