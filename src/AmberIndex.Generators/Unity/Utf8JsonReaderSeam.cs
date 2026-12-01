// The Unity build only (AmberIndexRoslyn=3.8): Unity's compiler provides System.Text.Json 6.0.0-preview, which lacks the
// two Utf8JsonReader members the core's sources use that arrived in System.Text.Json 7. The rest of the core compiles
// unchanged (phase-09 Decisions, T09.1.2).
namespace System.Text.Json;

internal static class Utf8JsonReaderSeam
{
    extension(Utf8JsonReader reader)
    {
        // A JSON string holds a backslash only in an escape sequence. The core reads contiguous buffers, never a sequence.
        public bool ValueIsEscaped => reader.ValueSpan.IndexOf((byte)92) >= 0;

        public int CopyString(Span<char> destination)
        {
            var text = reader.GetString() ?? string.Empty;
            text.AsSpan().CopyTo(destination);
            return text.Length;
        }
    }
}
