namespace OverComplete;

public enum CompletionKind { Tool, Command, Option, Value, Branch, Script, Package, Version, File, Folder, Instance, Project, Container, Host }

public sealed record CompletionItem(string Label, string InsertText, string Description, CompletionKind Kind,
    string Source, int ReplacementStart, int ReplacementLength, int Score, string Example = "", string? Image = null,
    bool Dangerous = false, bool AppendSpace = true, string Tag = "", string Detail = "", string? DirectoryPath = null)
{
    // Display metadata never changes the editor replacement or its offsets.
    public string Group { get; init; } = "";
    internal string? LocalFile { get; init; }
    public string Apply(string input) => string.Concat(input.AsSpan(0, ReplacementStart), InsertText, input.AsSpan(ReplacementStart + ReplacementLength));
}

internal sealed record Candidate(string Value, string Description, CompletionKind Kind, string Example = "",
    int Priority = 0, string? Image = null, bool Dangerous = false, bool AppendSpace = true, string? Label = null,
    string Tag = "", string Detail = "", string? DirectoryPath = null, string? LocalFile = null, string Group = "");

internal static class Ranking
{
    // A prefix always beats a substring, even when a user has chosen the latter before.
    public static int Match(string text, string query)
    {
        if (query.Length == 0) return 1;
        if (text.Equals(query, StringComparison.OrdinalIgnoreCase)) return 1600;
        if (text.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1200;
        if (text.Contains(query, StringComparison.OrdinalIgnoreCase)) return 800;
        int i = 0, gaps = 0;
        foreach (var c in text)
        {
            if (char.ToUpperInvariant(c) == char.ToUpperInvariant(query[i]))
            {
                if (++i == query.Length) return 400 - Math.Min(200, gaps);
            }
            else if (i > 0) gaps++;
        }
        return -1;
    }
}
