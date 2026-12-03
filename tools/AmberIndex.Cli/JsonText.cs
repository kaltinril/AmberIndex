using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AmberIndex.Cli;

/// <summary>How the tool prints token values and JSON documents, without reflection-based serialization.</summary>
internal static class JsonText
{
    private static readonly JsonReaderOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    // Escapes only what JSON requires, so paths and messages stay readable; stdout is UTF-8.
    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Returns a value's JSON text on one line, without whitespace, comments or trailing commas, keeping each number and
    /// string exactly as written (<c>0.50</c> stays <c>0.50</c>), so the result is also valid strict JSON.
    /// </summary>
    public static string Compact(RawTokenValue value)
    {
        var reader = new Utf8JsonReader(value.Utf8.Span, Lenient);
        var output = new ArrayBufferWriter<byte>(value.Utf8.Length);
        var separate = false;
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.EndObject:
                    output.Write("}"u8);
                    separate = true;
                    continue;
                case JsonTokenType.EndArray:
                    output.Write("]"u8);
                    separate = true;
                    continue;
            }

            if (separate)
            {
                output.Write(","u8);
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    output.Write("{"u8);
                    separate = false;
                    break;
                case JsonTokenType.StartArray:
                    output.Write("["u8);
                    separate = false;
                    break;
                case JsonTokenType.PropertyName:
                    // ValueSpan holds a string's text as written, escapes included.
                    output.Write("\""u8);
                    output.Write(reader.ValueSpan);
                    output.Write("\":"u8);
                    separate = false;
                    break;
                case JsonTokenType.String:
                    output.Write("\""u8);
                    output.Write(reader.ValueSpan);
                    output.Write("\""u8);
                    separate = true;
                    break;
                default:
                    output.Write(reader.ValueSpan);
                    separate = true;
                    break;
            }
        }

        return Encoding.UTF8.GetString(output.WrittenSpan);
    }

    /// <summary>Writes one JSON document, built by <paramref name="write"/>, to <paramref name="stdout"/> on one line.</summary>
    public static void WriteDocument(TextWriter stdout, Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            write(writer);
        }

        stdout.WriteLine(Encoding.UTF8.GetString(buffer.WrittenSpan));
    }
}
