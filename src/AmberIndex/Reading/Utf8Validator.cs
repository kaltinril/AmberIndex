using System;

namespace AmberIndex.Reading;

/// <summary>
/// Strict UTF-8 validation (RFC 3629): no overlong forms, no surrogates, nothing above U+10FFFF, no truncated
/// sequences. Utf8JsonReader does not check strings, names or comments, and <c>Utf8.IsValid</c> does not exist
/// on netstandard2.0, so every target has this one byte walk, which also finds where the first bad sequence is; on
/// .NET the runtime's vectorized check answers first for the well-formed text, which is nearly all of it.
/// </summary>
internal static class Utf8Validator
{
    /// <summary>Returns the offset of the first byte that does not start a well-formed sequence, or -1.</summary>
    public static int IndexOfInvalid(ReadOnlySpan<byte> bytes)
    {
#if NET
        // The same well-formedness rules (the Unicode standard's, RFC 3629), so the walk gives the same answer; it runs
        // only to position the error.
        if (System.Text.Unicode.Utf8.IsValid(bytes))
        {
            return -1;
        }

        var index = Walk(bytes);
        if (index < 0)
        {
            // Fail closed: bytes the runtime calls invalid are never let through, even if the walk disagreed.
            System.Diagnostics.Debug.Assert(false, "Utf8.IsValid found invalid UTF-8 that the walk did not.");
            return 0;
        }

        return index;
#else
        return Walk(bytes);
#endif
    }

    /// <summary>The byte walk of <see cref="IndexOfInvalid"/>, without the runtime's check first.</summary>
    internal static int Walk(ReadOnlySpan<byte> bytes)
    {
        var i = 0;
        while (i < bytes.Length)
        {
            var lead = bytes[i];
            if (lead < 0x80)
            {
                i++;
                continue;
            }

            int length;
            byte secondMin = 0x80;
            byte secondMax = 0xBF;
            if (lead >= 0xC2 && lead <= 0xDF)
            {
                length = 2;
            }
            else if (lead >= 0xE0 && lead <= 0xEF)
            {
                length = 3;
                if (lead == 0xE0)
                {
                    secondMin = 0xA0; // overlong below U+0800
                }
                else if (lead == 0xED)
                {
                    secondMax = 0x9F; // U+D800 to U+DFFF are surrogates
                }
            }
            else if (lead >= 0xF0 && lead <= 0xF4)
            {
                length = 4;
                if (lead == 0xF0)
                {
                    secondMin = 0x90; // overlong below U+10000
                }
                else if (lead == 0xF4)
                {
                    secondMax = 0x8F; // above U+10FFFF
                }
            }
            else
            {
                return i;
            }

            if (i + length > bytes.Length)
            {
                return i;
            }

            var second = bytes[i + 1];
            if (second < secondMin || second > secondMax)
            {
                return i;
            }

            for (var k = 2; k < length; k++)
            {
                if ((bytes[i + k] & 0xC0) != 0x80)
                {
                    return i;
                }
            }

            i += length;
        }

        return -1;
    }
}
