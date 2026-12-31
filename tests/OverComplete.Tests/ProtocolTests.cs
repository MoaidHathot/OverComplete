using OverComplete.Wire;

namespace OverComplete.Tests;

public sealed class ProtocolTests
{
    [Fact]
    public async Task FramingPreservesRevisionsAndRejectsTruncation()
    {
        using var stream = new MemoryStream();
        await Protocol.Write(stream, new Reply(7, "select", 2), default);
        await Protocol.Write(stream, new Reply(8, "accept", 1), default);
        stream.Position = 0;
        Assert.Equal(new Reply(7, "select", 2), await Protocol.Read<Reply>(stream, default));
        stream.SetLength(stream.Length - 1);
        await Assert.ThrowsAsync<EndOfStreamException>(() => Protocol.Read<Reply>(stream, default));
    }

    [Fact]
    public async Task NoAllocationForUnboundedWireLength()
    {
        using var stream = new MemoryStream(BitConverter.GetBytes(int.MaxValue));
        await Assert.ThrowsAsync<InvalidDataException>(() => Protocol.Read<Frame>(stream, default));
    }
}
