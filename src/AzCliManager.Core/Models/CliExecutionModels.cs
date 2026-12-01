namespace AzCliManager.Core.Models;

public sealed record CommandLogEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string SanitizedCommand { get; init; } = string.Empty;
    public int ExitCode { get; init; }
    public TimeSpan Duration { get; init; }
    public string Stdout { get; init; } = string.Empty;
    public string Stderr { get; init; } = string.Empty;
    public bool WasCancelled { get; init; }

    public bool IsSuccess => ExitCode == 0 && !WasCancelled;

    public string StatusLabel => WasCancelled
        ? "Cancelado"
        : ExitCode == 0 ? "Sucesso" : $"Erro ({ExitCode})";
}

public sealed record AzCliResult
{
    public int ExitCode { get; init; }
    public string Stdout { get; init; } = string.Empty;
    public string Stderr { get; init; } = string.Empty;
    public TimeSpan Duration { get; init; }
    public bool WasCancelled { get; init; }
    public string SanitizedCommand { get; init; } = string.Empty;

    public bool IsSuccess => ExitCode == 0 && !WasCancelled;

    public string GetBestErrorMessage()
    {
        if (WasCancelled)
            return "Operação cancelada pelo usuário.";
        if (!string.IsNullOrWhiteSpace(Stderr))
            return Stderr.Trim();
        if (!string.IsNullOrWhiteSpace(Stdout))
            return Stdout.Trim();
        return $"O comando az CLI retornou código de saída {ExitCode}.";
    }
}

public sealed record DeviceCodeChallenge(string VerificationUrl, string UserCode, string RawMessage);

public sealed record AzEnvironmentDiagnostics
{
    public bool IsAzAvailable { get; init; }
    public string? AzCliVersion { get; init; }
    public string? AzCliPath { get; init; }
    public string? ExecutionMode { get; init; }
    public string AzureConfigDir { get; init; } = string.Empty;
    public bool AzureConfigDirExists { get; init; }
    public bool IsWatcherActive { get; init; }
    public string? ErrorMessage { get; init; }
}
