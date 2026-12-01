using System.Diagnostics;
using System.Text;
using AzCliManager.Core.Models;
using AzCliManager.Core.Parsing;

namespace AzCliManager.Core.Services;

public sealed record AzExecutableInfo(
    string ExecutablePath,
    string DisplayPath,
    string ExecutionMode,
    bool UseEmbeddedPython,
    bool UseCmdWrapper);

public interface IAzCliRunner
{
    string? CustomAzPath { get; set; }
    int MaxLogEntries { get; set; }

    event Action<CommandLogEntry>? CommandLogged;

    AzExecutableInfo? ResolveAzExecutable();
    IReadOnlyList<CommandLogEntry> GetCommandHistory();
    void ClearCommandHistory();

    Task<AzCliResult> RunAsync(
        IReadOnlyList<string> args,
        Action<string>? onOutputLine = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);
}

public sealed class AzCliRunner : IAzCliRunner
{
    private const int MaxLoggedOutputChars = 65536;
    private readonly object _logLock = new();
    private readonly LinkedList<CommandLogEntry> _history = new();

    public string? CustomAzPath { get; set; }
    public int MaxLogEntries { get; set; } = 250;

    public event Action<CommandLogEntry>? CommandLogged;

    public AzExecutableInfo? ResolveAzExecutable()
    {
        var candidate = FindCandidatePath();
        if (string.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate))
            return null;

        var fullPath = Path.GetFullPath(candidate);
        var ext = Path.GetExtension(fullPath);

        if (OperatingSystem.IsWindows() &&
            (ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
             ext.Equals(".bat", StringComparison.OrdinalIgnoreCase)))
        {
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                var embeddedPython = Path.GetFullPath(Path.Combine(dir, "..", "python.exe"));
                if (File.Exists(embeddedPython))
                {
                    return new AzExecutableInfo(
                        ExecutablePath: embeddedPython,
                        DisplayPath: fullPath,
                        ExecutionMode: "Python embutido do Azure CLI MSI (execução direta segura)",
                        UseEmbeddedPython: true,
                        UseCmdWrapper: false);
                }
            }

            return new AzExecutableInfo(
                ExecutablePath: fullPath,
                DisplayPath: fullPath,
                ExecutionMode: "Script batch Windows (cmd.exe)",
                UseEmbeddedPython: false,
                UseCmdWrapper: true);
        }

        return new AzExecutableInfo(
            ExecutablePath: fullPath,
            DisplayPath: fullPath,
            ExecutionMode: "Executável direto",
            UseEmbeddedPython: false,
            UseCmdWrapper: false);
    }

    public IReadOnlyList<CommandLogEntry> GetCommandHistory()
    {
        lock (_logLock)
        {
            return _history.ToList();
        }
    }

    public void ClearCommandHistory()
    {
        lock (_logLock)
        {
            _history.Clear();
        }
    }

    public async Task<AzCliResult> RunAsync(
        IReadOnlyList<string> args,
        Action<string>? onOutputLine = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var sanitizedCommand = CommandSanitizer.FormatSanitizedCommand(args);
        var sw = Stopwatch.StartNew();

        var resolved = ResolveAzExecutable();
        if (resolved is null)
        {
            sw.Stop();
            const string missingMsg =
                "Azure CLI ('az') não foi encontrado no sistema. Instale o Azure CLI ou configure o caminho manualmente em Configurações.";

            var missingResult = new AzCliResult
            {
                ExitCode = -1,
                Stdout = string.Empty,
                Stderr = missingMsg,
                Duration = sw.Elapsed,
                SanitizedCommand = sanitizedCommand
            };

            RecordLog(missingResult);
            return missingResult;
        }

        ProcessStartInfo psi;
        try
        {
            psi = BuildStartInfo(resolved, args);
        }
        catch (Exception ex)
        {
            sw.Stop();
            var invalidResult = new AzCliResult
            {
                ExitCode = -1,
                Stdout = string.Empty,
                Stderr = ex.Message,
                Duration = sw.Elapsed,
                SanitizedCommand = sanitizedCommand
            };
            RecordLog(invalidResult);
            return invalidResult;
        }

        var stdoutBuilder = new StringBuilder();
        var stderrBuilder = new StringBuilder();
        var outputSync = new object();

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var stdoutTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stderrTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                stdoutTcs.TrySetResult(true);
                return;
            }

            lock (outputSync)
            {
                stdoutBuilder.AppendLine(e.Data);
            }

            SafeInvokeOutputCallback(onOutputLine, e.Data);
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                stderrTcs.TrySetResult(true);
                return;
            }

            lock (outputSync)
            {
                stderrBuilder.AppendLine(e.Data);
            }

            SafeInvokeOutputCallback(onOutputLine, e.Data);
        };

        using var timeoutCts = timeout.HasValue
            ? new CancellationTokenSource(timeout.Value)
            : new CancellationTokenSource();
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        var wasCancelled = false;
        var timedOut = false;

        try
        {
            if (!process.Start())
            {
                sw.Stop();
                var startFailed = new AzCliResult
                {
                    ExitCode = -1,
                    Stderr = "Não foi possível iniciar o processo do Azure CLI.",
                    Duration = sw.Elapsed,
                    SanitizedCommand = sanitizedCommand
                };
                RecordLog(startFailed);
                return startFailed;
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var registration = linkedCts.Token.Register(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                    wasCancelled = true;
                else if (timeoutCts.IsCancellationRequested)
                    timedOut = true;

                try
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Process may have exited concurrently
                }
            });

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

            // Wait briefly for remaining async output buffers to flush
            await Task.WhenAny(
                Task.WhenAll(stdoutTcs.Task, stderrTcs.Task),
                Task.Delay(1500)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            lock (outputSync)
            {
                stderrBuilder.AppendLine(ex.Message);
            }
        }

        sw.Stop();

        string stdout;
        string stderr;
        lock (outputSync)
        {
            stdout = CommandSanitizer.StripAnsi(stdoutBuilder.ToString()).TrimEnd();
            stderr = CommandSanitizer.StripAnsi(stderrBuilder.ToString()).TrimEnd();
        }

        if (timedOut)
        {
            stderr = string.IsNullOrWhiteSpace(stderr)
                ? "Tempo limite excedido ao aguardar resposta do Azure CLI."
                : $"{stderr}{Environment.NewLine}Tempo limite excedido ao aguardar resposta do Azure CLI.";
        }

        int exitCode;
        try
        {
            exitCode = process.HasExited ? process.ExitCode : -1;
        }
        catch
        {
            exitCode = -1;
        }

        var result = new AzCliResult
        {
            ExitCode = wasCancelled ? -1 : exitCode,
            Stdout = stdout,
            Stderr = stderr,
            Duration = sw.Elapsed,
            WasCancelled = wasCancelled,
            SanitizedCommand = sanitizedCommand
        };

        RecordLog(result);
        return result;
    }

    private static ProcessStartInfo BuildStartInfo(AzExecutableInfo resolved, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.Environment["AZURE_CORE_NO_COLOR"] = "true";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";

        if (resolved.UseEmbeddedPython)
        {
            psi.FileName = resolved.ExecutablePath;
            psi.Environment["AZ_INSTALLER"] = "MSI";
            psi.ArgumentList.Add("-IBm");
            psi.ArgumentList.Add("azure.cli");
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);
        }
        else if (resolved.UseCmdWrapper)
        {
            psi.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            var quotedArgs = new StringBuilder();
            quotedArgs.Append('"').Append(resolved.ExecutablePath).Append('"');
            foreach (var arg in args)
            {
                if (arg.Contains('\r') || arg.Contains('\n'))
                    throw new ArgumentException("Argumentos de CLI não podem conter quebras de linha.");
                quotedArgs.Append(' ').Append(QuoteForCmd(arg));
            }

            psi.Arguments = $"/d /s /c \"{quotedArgs}\"";
        }
        else
        {
            psi.FileName = resolved.ExecutablePath;
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);
        }

        return psi;
    }

    private static string QuoteForCmd(string arg)
    {
        if (string.IsNullOrEmpty(arg))
            return "\"\"";

        var escaped = arg.Replace("\"", "\\\"");
        return $"\"{escaped}\"";
    }

    private string? FindCandidatePath()
    {
        if (!string.IsNullOrWhiteSpace(CustomAzPath) && File.Exists(CustomAzPath))
            return CustomAzPath;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var candidateNames = OperatingSystem.IsWindows()
            ? new[] { "az.cmd", "az.exe", "az.bat", "az" }
            : new[] { "az" };

        foreach (var rawDir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var dir = rawDir.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(dir))
                continue;

            foreach (var name in candidateNames)
            {
                try
                {
                    var full = Path.Combine(dir, name);
                    if (File.Exists(full))
                        return full;
                }
                catch
                {
                    // Ignore malformed PATH entries
                }
            }
        }

        if (OperatingSystem.IsWindows())
        {
            var standardLocations = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft SDKs", "Azure", "CLI2", "wbin", "az.cmd"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft SDKs", "Azure", "CLI2", "wbin", "az.cmd")
            };

            foreach (var location in standardLocations)
            {
                if (File.Exists(location))
                    return location;
            }
        }

        return null;
    }

    private void RecordLog(AzCliResult result)
    {
        var entry = new CommandLogEntry
        {
            Timestamp = DateTimeOffset.Now,
            SanitizedCommand = result.SanitizedCommand,
            ExitCode = result.ExitCode,
            Duration = result.Duration,
            Stdout = Truncate(CommandSanitizer.SanitizeOutputForLog(result.Stdout), MaxLoggedOutputChars),
            Stderr = Truncate(CommandSanitizer.SanitizeOutputForLog(result.Stderr), MaxLoggedOutputChars),
            WasCancelled = result.WasCancelled
        };

        lock (_logLock)
        {
            _history.AddFirst(entry);
            var max = Math.Max(10, MaxLogEntries);
            while (_history.Count > max)
                _history.RemoveLast();
        }

        CommandLogged?.Invoke(entry);
    }

    private static string Truncate(string value, int maxChars)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxChars)
            return value;
        return value[..maxChars] + $"{Environment.NewLine}... [saída truncada]";
    }

    private static void SafeInvokeOutputCallback(Action<string>? callback, string line)
    {
        if (callback is null)
            return;

        try { callback(line); }
        catch { /* Ignore listener errors */ }
    }
}
