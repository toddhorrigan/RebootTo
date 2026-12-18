using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace RebootTo;

/// <summary>Read Windows OS loader entries and request a single-use boot selection.</summary>
public sealed class BcdService
{
    // BCDEdit property names are parsed as tokens; values can contain spaces.
    private static readonly Regex PropertyLine = new(
        @"^\s*(?<key>\S+)\s+(?<value>\S.*)$", RegexOptions.Compiled);
    private static readonly Regex Divider = new(@"^\s*-{3,}\s*$", RegexOptions.Compiled);

    public async Task<IReadOnlyList<BootEntry>> GetBootEntriesAsync(CancellationToken cancellationToken = default)
    {
        // /v requests full identifiers; /enum osloader excludes firmware and resume objects.
        var result = await RunAsync("bcdedit.exe", ["/enum", "osloader", "/v"], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException("Unable to read Windows boot entries. " + result.ErrorText);

        var entries = ParseEntries(result.Output);
        AppLog.Write($"Read {entries.Count} OS loader entries.");
        return entries;
    }

    public async Task SetNextBootAsync(BootEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry is null || !IsValidIdentifier(entry.Identifier))
            throw new ArgumentException("The selected boot entry has an invalid identifier.", nameof(entry));

        var result = await RunAsync("bcdedit.exe", ["/bootsequence", entry.Identifier], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException("Windows could not set the next boot selection. " + result.ErrorText);
        AppLog.Write($"One-time boot sequence set for {entry.Identifier}.");
    }

    public async Task RestartAsync(CancellationToken cancellationToken = default)
    {
        // No /f: do not forcibly close other programs with unsaved work.
        var result = await RunAsync("shutdown.exe", ["/r", "/t", "0"], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException("Windows could not initiate restart. " + result.ErrorText);
        AppLog.Write("Restart command accepted.");
    }

    internal static List<BootEntry> ParseEntries(string output)
    {
        var lines = output.Replace("\r", "").Split('\n');
        var entries = new List<BootEntry>();
        for (var i = 1; i < lines.Length; i++)
        {
            if (!Divider.IsMatch(lines[i])) continue;
            var heading = lines[i - 1].Trim();
            if (heading.Length == 0) continue;

            var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var j = i + 1; j < lines.Length; j++)
            {
                if (Divider.IsMatch(lines[j])) break;
                var match = PropertyLine.Match(lines[j]);
                if (match.Success)
                    properties[match.Groups["key"].Value] = match.Groups["value"].Value.Trim();
            }
            if (properties.TryGetValue("identifier", out var id) &&
                properties.TryGetValue("description", out var description) &&
                IsValidIdentifier(id) && !string.IsNullOrWhiteSpace(description))
            {
                entries.Add(new BootEntry { Type = heading, Identifier = id, Description = description });
            }
        }
        return entries.GroupBy(e => e.Identifier, StringComparer.OrdinalIgnoreCase)
                      .Select(g => g.First()).ToList();
    }

    private static bool IsValidIdentifier(string id)
    {
        if (id.Equals("{current}", StringComparison.OrdinalIgnoreCase) ||
            id.Equals("{default}", StringComparison.OrdinalIgnoreCase)) return true;
        return id.Length >= 3 && id[0] == '{' && id[^1] == '}' &&
               Guid.TryParse(id[1..^1], out _);
    }

    private static async Task<CommandResult> RunAsync(string program, IReadOnlyList<string> args,
        CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = info };
        AppLog.Write($"Running {program} {string.Join(" ", args)}");
        if (!process.Start()) throw new InvalidOperationException($"Could not start {program}.");
        // Drain both streams concurrently to avoid pipe-buffer deadlocks.
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            await Task.WhenAll(stdout, stderr);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
        var result = new CommandResult(process.ExitCode, stdout.Result, stderr.Result);
        if (result.ExitCode != 0) AppLog.Write($"{program} failed ({result.ExitCode}): {result.ErrorText}");
        return result;
    }

    private sealed record CommandResult(int ExitCode, string Output, string Error)
    {
        public string ErrorText => string.IsNullOrWhiteSpace(Error) ? Output.Trim() : Error.Trim();
    }
}
