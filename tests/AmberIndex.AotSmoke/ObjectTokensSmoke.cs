using System;
using AmberIndex.Mapping;

namespace AmberIndex.AotSmoke;

// T05.4.4 and T06.6.4: a type written as tokens, and read back, by code the mapping generators emit at compile time.
public sealed class SmokeEye
{
    [TokenName("Spread")]
    public float SpreadRight { get; set; } = 1.5f;
}

public sealed class SmokeBoss
{
    [TokenDescription("Units per second")]
    public double Speed { get; set; } = 120;

    public TimeSpan Blink { get; set; } = TimeSpan.FromMilliseconds(250);

    public SmokeEye Eye { get; set; } = new SmokeEye();
}

// T06.6.4: the same context reads a SmokeBoss back from a token set through generated code.
[TokenSerializable(typeof(SmokeBoss))]
[TokenMappable(typeof(SmokeBoss))]
public static partial class SmokeTokenContext
{
    // What ToDocument writes for a new SmokeBoss, the same on the JIT and under Native AOT.
    public const string Expected =
        "{\n  \"Speed\": {\n    \"$type\": \"number\",\n    \"$value\": 120,\n    \"$description\": \"Units per second\"\n  },\n"
        + "  \"Blink\": {\n    \"$type\": \"duration\",\n    \"$value\": {\"value\": 250, \"unit\": \"ms\"}\n  },\n"
        + "  \"Eye\": {\n    \"Spread\": {\n      \"$type\": \"number\",\n      \"$value\": 1.5\n    }\n  }\n}\n";
}
