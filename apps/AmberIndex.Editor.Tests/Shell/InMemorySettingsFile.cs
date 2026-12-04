using System;
using AmberIndex.Editor.Shell;

namespace AmberIndex.Editor.Tests.Shell;

/// <summary>A settings file held in memory: what was last written, a count of writes, and optional failures.</summary>
internal sealed class InMemorySettingsFile : ISettingsFile
{
    public string? Content { get; set; }

    public int Writes { get; private set; }

    public Exception? ReadFailure { get; set; }

    public Exception? WriteFailure { get; set; }

    public string? Read() => ReadFailure is { } failure ? throw failure : Content;

    public void Write(string content)
    {
        if (WriteFailure is { } failure)
        {
            throw failure;
        }

        Content = content;
        Writes++;
    }
}
