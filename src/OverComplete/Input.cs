using System.Management.Automation.Language;
using System.Text;

namespace OverComplete;

// PSReadLine, the PowerShell parser and .NET strings all use UTF-16 offsets.
// Keep those separate from display columns (a single glyph can occupy two cells).
internal sealed record Input(string Tool, string[] Before, string Prefix, int Start, int Length, char Quote = '\0')
{
    public static Input? Parse(string line, int cursor, Ast? ast = null)
    {
        if (cursor < 0 || cursor > line.Length || line.Length > 16384) return null;
        ast ??= Parser.ParseInput(line, out _, out _);
        // Use only the command being edited, even after a pipeline or inside a subexpression.
        var command = ast.FindAll(a => a is CommandAst && a.Extent.StartOffset <= cursor, true)
            .Cast<CommandAst>().Where(c => c.Extent.EndOffset >= cursor ||
                line.AsSpan(c.Extent.EndOffset, cursor - c.Extent.EndOffset).IndexOfAnyExcept(' ', '\t') < 0)
            .MaxBy(c => c.Extent.StartOffset);
        if (command == null)
            return line.AsSpan(0, cursor).IsWhiteSpace() ? new("", [], "", cursor, 0) : null;
        // Error recovery can invent a new pipeline for the tail of "$variable x".
        // Only accept a new statement at a real statement boundary.
        var head = line.AsSpan(0, command.Extent.StartOffset).TrimEnd(' ');
        if (!head.IsEmpty && head[^1] is not (';' or '|' or '&' or '=' or '\n' or '(' or '{' or '\t')) return null;
        var elements = command.CommandElements;
        var name = command.GetCommandName();
        if (name is null || elements.Count == 0 || command.Redirections.Any(r => r.Extent.StartOffset < cursor)) return null;
        var args = new List<string>();
        string tool = ToolName(name);
        for (int i = 0; i < elements.Count; i++)
        {
            var element = elements[i];
            var span = element.Extent;
            if (span.StartOffset > cursor) break;
            if (cursor <= span.EndOffset)
            {
                if (element is not (StringConstantExpressionAst or CommandParameterAst)) return null;
                var raw = line[span.StartOffset..cursor];
                char quote = raw.Length > 0 && raw[0] is '\'' or '"' ? raw[0] : '\0';
                var prefix = quote == '\0' ? raw : raw[1..].TrimEnd(quote);
                if (cursor == span.EndOffset && element is StringConstantExpressionAst str) prefix = str.Value;
                else if (quote == '\'') prefix = prefix.Replace("''", "'");
                return new(i == 0 ? "" : tool, args.ToArray(), prefix, span.StartOffset, span.EndOffset - span.StartOffset, quote);
            }
            if (i > 0) args.Add(element is StringConstantExpressionAst s ? s.Value : span.Text);
        }
        return new(tool, args.ToArray(), "", cursor, 0);
    }

    public static string ToolName(string text)
    {
        string leaf = text[(text.LastIndexOfAny(['/', '\\']) + 1)..];
        return Path.GetExtension(leaf).ToLowerInvariant() is ".exe" or ".cmd" or ".bat" or ".ps1" ? Path.GetFileNameWithoutExtension(leaf) : leaf;
    }

    public static bool SafeText(string value) => !string.IsNullOrWhiteSpace(value) && value.Length < 4096 &&
        !value.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069');

    public static string Literal(string value, char quote)
    {
        if (quote == '"' && value.IndexOfAny(['“', '”', '„', '‟']) < 0)
            return "\"" + value.Replace("`", "``").Replace("$", "`$").Replace("\"", "`\"") + "\"";
        if (quote == '\0' && value[0] != '@' && value.All(c => char.IsLetterOrDigit(c) || "_./\\:@+-%=".Contains(c))) return value;
        // PowerShell recognizes typographical quotes as delimiters too.
        var sb = new StringBuilder("'");
        foreach (var c in value)
        {
            if (c is '\'' or '‘' or '’' or '‚' or '‛') sb.Append(c);
            sb.Append(c);
        }
        return sb.Append('\'').ToString();
    }
}
