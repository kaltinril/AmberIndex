using System.Globalization;
using System.Text;

namespace AmberIndex.Cli;

/// <summary>Makes text from token files, file names and arguments safe to print as plain text.</summary>
internal static class TerminalText
{
    /// <summary>
    /// Returns <paramref name="text"/> with each C0 control (tab, CR and LF included), DEL, C1 control and bidirectional
    /// override or isolate written as <c>\uXXXX</c>, so a token name can neither drive the terminal, start a line of its own
    /// (a CI workflow command such as <c>::error</c>), nor reorder what is shown. Every plain-text write of such text goes
    /// through here; the JSON output is escaped by its writer.
    /// </summary>
    public static string Escape(string text)
    {
        var i = 0;
        while (i < text.Length && !IsControl(text[i]))
        {
            i++;
        }

        if (i == text.Length)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 16).Append(text, 0, i);
        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (IsControl(c))
            {
                builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static bool IsControl(char c) => c is < ' ' or >= (char)0x7F and <= (char)0x9F or >= (char)0x202A and <= (char)0x202E or >= (char)0x2066 and <= (char)0x2069;
}
