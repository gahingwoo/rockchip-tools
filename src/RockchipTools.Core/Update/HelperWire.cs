// SPDX-License-Identifier: GPL-2.0-only
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RockchipTools.Core.Update;

// The talk between the window and the elevated helper over one named pipe.
// A frame is a length (4 bytes, little endian), a kind (1 byte) and the
// content: 'J' is a JSON object, 'D' a piece of a file.
public sealed class HelperWire(Stream stream)
{
    public const byte Json = (byte)'J';
    public const byte Data = (byte)'D';
    public const int MaxFrame = 1 << 20;

    private readonly SemaphoreSlim _sending = new(1, 1);

    public Task SendAsync(JsonObject message, CancellationToken ct = default) =>
        SendAsync(Json, Encoding.UTF8.GetBytes(message.ToJsonString()), ct);

    public async Task SendAsync(byte kind, ReadOnlyMemory<byte> content, CancellationToken ct = default)
    {
        if (content.Length > MaxFrame) throw new ArgumentException("frame too large");
        var frame = new byte[5 + content.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, content.Length);
        frame[4] = kind;
        content.CopyTo(frame.AsMemory(5));
        await _sending.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(frame, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _sending.Release();
        }
    }

    // Null when the other side is gone.
    public async Task<(byte Kind, byte[] Content)?> ReceiveAsync(CancellationToken ct = default)
    {
        var head = new byte[5];
        if (await stream.ReadAtLeastAsync(head, 5, false, ct).ConfigureAwait(false) < 5) return null;
        var length = BinaryPrimitives.ReadInt32LittleEndian(head);
        if (length is < 0 or > MaxFrame) throw new InvalidDataException("bad frame");
        var content = new byte[length];
        if (await stream.ReadAtLeastAsync(content, length, false, ct).ConfigureAwait(false) < length) return null;
        return (head[4], content);
    }

    public static JsonElement ReadJson(byte[] content)
    {
        using var doc = JsonDocument.Parse(content);
        return doc.RootElement.Clone();
    }
}
