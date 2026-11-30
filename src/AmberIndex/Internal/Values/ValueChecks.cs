namespace AmberIndex.Internal.Values;

/// <summary>Number checks shared by the value types and their parsers.</summary>
internal static class ValueChecks
{
    /// <summary>Returns whether <paramref name="value"/> is a number JSON can hold (not NaN, not infinite).</summary>
    /// <remarks><c>double.IsFinite</c> does not exist on <c>netstandard2.0</c>.</remarks>
    public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>Returns <paramref name="value"/> with negative zero replaced by positive zero, for hashing values that compare equal.</summary>
    public static double HashableZero(double value) => value == 0 ? 0d : value;
}
