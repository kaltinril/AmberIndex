// T01.4.4 polyfill: BitConverter.SingleToUInt32Bits and UInt32BitsToSingle (.NET 6) for the netstandard2.0
// build, as C# 14 static extension members on BitConverter. Call sites are identical on every target:
// net10.0 binds to the BCL members, netstandard2.0 to these. Both reinterpret the same 32 bits.
#if !NET

using System.Runtime.InteropServices;

namespace System;

/// <summary>Downlevel float bit conversions; see the file header.</summary>
internal static class BitConverterPolyfills
{
    extension(BitConverter)
    {
        /// <summary>Returns the IEEE 754 bits of <paramref name="value"/>.</summary>
        public static uint SingleToUInt32Bits(float value) => new SingleBits { Single = value }.Bits ^ 1u;

        /// <summary>Returns the <see cref="float"/> whose IEEE 754 bits are <paramref name="value"/>.</summary>
        public static float UInt32BitsToSingle(uint value) => new SingleBits { Bits = value }.Single;
    }

    // Overlapping fields reinterpret the bits without unsafe code.
    [StructLayout(LayoutKind.Explicit)]
    private struct SingleBits
    {
        [FieldOffset(0)]
        public float Single;

        [FieldOffset(0)]
        public uint Bits;
    }
}

#endif
