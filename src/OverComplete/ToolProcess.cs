using System.Diagnostics;
using System.Text;

namespace OverComplete;

internal static class ToolProcess
{
    // Never resolve an executable relative to the repository under the cursor.
    public static string? Find(string name)
    {
        string leaf = OperatingSystem.IsWindows() ? name + ".exe" : name;
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var path = Path.Combine(dir.Trim('"'), leaf);
            if (Path.IsPathFullyQualified(path) && File.Exists(path)) return path;
        }
        return null;
    }

    public static async Task<string> ReadAsync(string executable, IEnumerable<string> args, string directory,
        int milliseconds, CancellationToken cancellation, bool help = false, int maxChars = 512 * 1024)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(milliseconds);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = directory,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        start.Environment["NO_COLOR"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_PAGER"] = "cat";
        start.Environment["PAGER"] = "cat";
        start.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        deadline.Token.ThrowIfCancellationRequested();
        using var process = Process.Start(start) ?? throw new IOException($"Cannot start {executable}");
        using var registration = deadline.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
        process.StandardInput.Close();
        var stdout = Drain(process.StandardOutput, deadline.Token, maxChars);
        var stderr = Drain(process.StandardError, deadline.Token, maxChars);
        await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(deadline.Token)).ConfigureAwait(false);
        deadline.Token.ThrowIfCancellationRequested();
        if (help) return string.IsNullOrWhiteSpace(stdout.Result) ? stderr.Result : stdout.Result;
        return process.ExitCode == 0 ? stdout.Result : "";
    }

    private static async Task<string> Drain(StreamReader reader, CancellationToken stop, int limit)
    {
        var builder = new StringBuilder();
        char[] buffer = new char[4096];
        while (await reader.ReadAsync(buffer.AsMemory(), stop).ConfigureAwait(false) is int n && n != 0)
            builder.Append(buffer, 0, Math.Min(n, limit - builder.Length));
        return builder.ToString();
    }
}
