using System.Buffers.Binary;
using System.Text.Json;

// Linked into the optional WPF extension. No reference to either application's
// assemblies goes across the boundary. Only the editor can supply insert text.
namespace OverComplete.Wire;

internal sealed record Row(string Label, string Kind, string Tag, int Color, bool Dangerous,
    string Group = "", string Glyph = "", string Summary = "");
internal sealed record Frame(int Revision, int Left, int Top, int Columns, int Rows, int Selected,
    string Context, string Description, string Detail, string Example, Row[] Items,
    int Panel, int Text, int Accent, int Secondary, int ImageWidth, int ImageHeight, byte[]? Pixels,
    bool Clean = false, int First = 0, int Total = 0, string FullLabel = "", int Inspect = -1, int GroupSlots = 0,
    bool HasPaths = false, int LabelColumns = 0);
internal sealed record Space(string Name, int Tabs, bool Connected, string? Label = null);
internal sealed record Reply(int Revision, string Event, int Index = -1, Space[]? Spaces = null);

internal static class Protocol
{
    internal const int MaxSize = 192 * 1024;
    internal static string Pipe(string tab) => "OverComplete.v1." + tab;

    public static async Task Write<T>(Stream stream, T value, CancellationToken stop)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(value);
        if (body.Length > MaxSize) throw new InvalidDataException("Oversize message");
        byte[] length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, body.Length);
        await stream.WriteAsync(length, stop).ConfigureAwait(false);
        await stream.WriteAsync(body, stop).ConfigureAwait(false);
        await stream.FlushAsync(stop).ConfigureAwait(false);
    }

    public static async Task<T> Read<T>(Stream stream, CancellationToken stop)
    {
        byte[] size = new byte[4];
        await stream.ReadExactlyAsync(size, stop).ConfigureAwait(false);
        int n = BinaryPrimitives.ReadInt32LittleEndian(size);
        if (n <= 0 || n > MaxSize) throw new InvalidDataException("Malformed message length");
        byte[] body = new byte[n];
        await stream.ReadExactlyAsync(body, stop).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(body) ?? throw new InvalidDataException("Missing message");
    }
}
