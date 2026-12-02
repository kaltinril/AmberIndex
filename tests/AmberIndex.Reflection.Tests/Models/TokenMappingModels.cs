// The types of the Phase 06 generator tests (tests/AmberIndex.Generators.Tests/TokenMappingTests.cs and
// BossEnemyAnimationTests.cs), one namespace per test, with a [TokenMappable] context each so the generated mapper and
// the reflection route read the same type. Keep them in step with those files: a type added there gets its mirror here.
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using AmberIndex.Mapping;

namespace AmberIndex.Reflection.Tests.Models.Matching
{
    public sealed class Eye
    {
        [TokenName("Spread")]
        public float SpreadRight { get; set; }

        public float Blink { get; set; }
    }

    public sealed class Boss
    {
        public double Speed { get; set; }

        public Eye Eye { get; set; } = new Eye();

        [TokenIgnore]
        public double Cache { get; set; } = 7;
    }

    [TokenMappable(typeof(Boss))]
    public static partial class Context
    {
    }
}

// TokenMappingTests.An_overridden_property_is_one_member: an override is the member it overrides.
namespace AmberIndex.Reflection.Tests.Models.ReadOverrides
{
    public class Base
    {
        public virtual double Speed { get; set; }
    }

    public sealed class Boss : Base
    {
        public override double Speed { get; set; }
    }

    // Overrides of one accessor: the property keeps the other from the base, so it is still read.
    public class PartialBase
    {
        public virtual double Speed { get; set; }

        public virtual double Range { get; set; }
    }

    public sealed class Partial : PartialBase
    {
        public override double Speed => base.Speed;

        public override double Range
        {
            set => base.Range = value;
        }
    }

    [TokenMappable(typeof(Partial))]
    [TokenMappable(typeof(Boss))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Policy
{
    public sealed class Eye
    {
        public float SpreadRight { get; set; }
    }

    public sealed class Boss
    {
        public double Speed { get; set; }

        public Eye Eye { get; set; } = new Eye();
    }

    [TokenMappable(typeof(Boss))]
    [TokenNaming(TokenNamingPolicy.CamelCase)]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Ambiguity
{
    public sealed class Boss
    {
        public double Speed { get; set; } = 5;

        public double Health { get; set; }
    }

    [TokenMappable(typeof(Boss))]
    [TokenCaseInsensitive]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Attributes
{
    public struct Rgb
    {
        public byte R;
        public byte G;
        public byte B;
    }

    public sealed class RgbConverter : ITokenConverter<Rgb, TokenColor>
    {
        public TokenColor ToToken(Rgb value) => throw new NotSupportedException();

        public Rgb FromToken(TokenColor value) => new Rgb
        {
            R = (byte)Math.Round((value.Component0 ?? 0) * 255),
            G = (byte)Math.Round((value.Component1 ?? 0) * 255),
            B = (byte)Math.Round((value.Component2 ?? 0) * 255),
        };
    }

    // A converter that throws is a conversion problem in the result, never an exception out of a read.
    public sealed class ThrowingConverter : ITokenConverter<double, double>
    {
        public double ToToken(double value) => value;

        public double FromToken(double value) => value < 0 ? throw new ArgumentOutOfRangeException(nameof(value), "No negative speeds.") : value;
    }

    public sealed class Boss
    {
        [TokenPath("Shared.Gravity")]
        public double Gravity { get; set; }

        [TokenRequired]
        public double Armor { get; set; } = 4;

        [TokenConverter(typeof(RgbConverter))]
        public Rgb Tint { get; set; }

        [TokenConverter(typeof(ThrowingConverter))]
        public double Checked { get; set; } = 1;
    }

    [TokenMappable(typeof(Boss))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Conversion
{
    public enum Mood
    {
        Calm = 1,
        Angry = 5,
        Livid = 5,
    }

    public enum Wide : ulong
    {
        Low = 0,
        High = 18446744073709551615,
    }

    public sealed class IntBox
    {
        public int Value { get; set; }
    }

    public sealed class LongBox
    {
        public long Value { get; set; }
    }

    public sealed class ShortBox
    {
        public short Value { get; set; }
    }

    public sealed class ByteBox
    {
        public byte Value { get; set; }
    }

    public sealed class SByteBox
    {
        public sbyte Value { get; set; }
    }

    public sealed class UShortBox
    {
        public ushort Value { get; set; }
    }

    public sealed class UIntBox
    {
        public uint Value { get; set; }
    }

    public sealed class ULongBox
    {
        public ulong Value { get; set; }
    }

    public sealed class FloatBox
    {
        public float Value { get; set; }
    }

    public sealed class DecimalBox
    {
        public decimal Value { get; set; }
    }

    public sealed class DoubleBox
    {
        public double Value { get; set; }
    }

    public sealed class MoodBox
    {
        public Mood Value { get; set; } = Mood.Calm;
    }

    public sealed class WideBox
    {
        public Wide Value { get; set; }
    }

    public sealed class NullableFloatBox
    {
        public float? Value { get; set; }
    }

    [TokenMappable(typeof(IntBox))]
    [TokenMappable(typeof(LongBox))]
    [TokenMappable(typeof(ShortBox))]
    [TokenMappable(typeof(ByteBox))]
    [TokenMappable(typeof(SByteBox))]
    [TokenMappable(typeof(UShortBox))]
    [TokenMappable(typeof(UIntBox))]
    [TokenMappable(typeof(ULongBox))]
    [TokenMappable(typeof(FloatBox))]
    [TokenMappable(typeof(DecimalBox))]
    [TokenMappable(typeof(DoubleBox))]
    [TokenMappable(typeof(MoodBox))]
    [TokenMappable(typeof(WideBox))]
    [TokenMappable(typeof(NullableFloatBox))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Typed
{
    public sealed class Boss
    {
        public TimeSpan WindUp { get; set; }

        public TokenDimension Size { get; set; }

        public TokenColor? Tint { get; set; }

        public RawTokenValue Flag { get; set; }

        [TokenType("fontFamily")]
        public string Font { get; set; } = string.Empty;

        public float Mistyped { get; set; } = 3;

        public TokenDuration Duration { get; set; }

        public TokenFontWeight Weight { get; set; }

        public TokenFontFamily Family { get; set; }

        public TokenCubicBezier Curve { get; set; }

        public TokenStrokeStyle Stroke { get; set; }

        public TokenBorder Border { get; set; }

        public TokenTransition Transition { get; set; }

        public TokenShadow Shadow { get; set; }

        public TokenGradient Gradient { get; set; }

        public TokenTypography Typography { get; set; }

        public Dictionary<string, TokenDimension> Gaps { get; set; } = new Dictionary<string, TokenDimension>();

        public IReadOnlyDictionary<string, double> Weights { get; set; } = new Dictionary<string, double>();

        public IDictionary<string, double>? Extra { get; set; }
    }

    [TokenMappable(typeof(Boss))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.InError
{
    public sealed class Boss
    {
        public double Speed { get; set; } = 3;

        public double Health { get; set; }
    }

    [TokenMappable(typeof(Boss))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Records
{
    public sealed record Limb(double Reach, int Joints)
    {
        public double Weight { get; init; } = 2;

        public double Grip { get; init; } = 6;

        public double Total => Reach + Weight;
    }

    public struct Point
    {
        public double X;
        public double Y;
    }

    // A struct is created with its parameterless constructor (here the default value), never a parameterized one.
    public readonly struct Size
    {
        public Size(double width, double height)
        {
            Width = width;
            Height = height;
        }

        public double Width { get; }

        public double Height { get; }
    }

    public sealed class Body
    {
        public Limb? Arm { get; set; }

        public Point Center { get; set; }

        public Point Fixed { get; }

        public Dictionary<string, Limb> Legs { get; set; } = new Dictionary<string, Limb>();
    }

    [TokenMappable(typeof(Limb))]
    [TokenMappable(typeof(Point))]
    [TokenMappable(typeof(Size))]
    [TokenMappable(typeof(Body))]
    public static partial class Context
    {
    }
}

// TokenMappingTests.Create_sets_required_members_and_a_required_member_is_a_required_token, and the constructor that
// sets required members, which lets Create leave an ignored one alone.
namespace AmberIndex.Reflection.Tests.Models.Required
{
    public sealed class Boss
    {
        public required double Speed { get; set; }

        public required double Armor { get; init; } = 4;

        public double Health { get; init; } = 10;
    }

    public sealed class Seeded
    {
        [SetsRequiredMembers]
        public Seeded()
        {
            Seed = 7;
        }

        [TokenIgnore]
        public required double Seed { get; set; }

        public double Speed { get; set; }
    }

    // TokenMappingTests.A_required_member_that_is_a_constructor_parameter_takes_its_token_over_the_constructor.
    public sealed class Doubled
    {
        public Doubled(int x)
        {
            X = x * 2;
        }

        public required int X { get; init; }
    }

    [TokenMappable(typeof(Boss))]
    [TokenMappable(typeof(Seeded))]
    [TokenMappable(typeof(Doubled))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Binding
{
    public sealed class Boss
    {
        private double speed;

        public int SpeedSets;

        public double Speed
        {
            get => speed;
            set
            {
                speed = value;
                SpeedSets++;
            }
        }

        public double Health { get; set; }
    }

    [TokenMappable(typeof(Boss))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Many
{
    // Fields and auto properties interleaved, as the generator test's twenty primitive members are.
    public sealed class Many
    {
        public double M0;

        public float M1 { get; set; }

        public int M2;

        public long M3 { get; set; }

        public double M4;

        public float M5 { get; set; }

        public int M6;

        public long M7 { get; set; }
    }

    [TokenMappable(typeof(Many))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.NotCreatable
{
    public class Model
    {
        public Model(int unrelated)
        {
            Unrelated = unrelated;
        }

        public double Speed { get; set; }

        internal int Unrelated { get; }
    }

    // The generator's AMB0610 warning (only Populate is generated) is expected here; the test project's NoWarn lists it.
    [TokenMappable(typeof(Model))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Snapshot
{
    public sealed class Eye
    {
        [TokenName("Spread")]
        public float SpreadRight { get; set; }
    }

    public sealed class Model
    {
        public int Health { get; set; }

        public Eye? Eye { get; set; }
    }

    [TokenMappable(typeof(Model))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Boss
{
    public enum AttackPhase
    {
        Idle = 0,
        WindUp = 1,
        Strike = 2,
        Recover = 3,
    }

    public struct Rgba
    {
        public float R;
        public float G;
        public float B;
        public float A;
    }

    public sealed class RgbaConverter : ITokenConverter<Rgba, TokenColor>
    {
        public TokenColor ToToken(Rgba value) => new TokenColor(TokenColorSpace.Srgb, value.R, value.G, value.B, value.A);

        public Rgba FromToken(TokenColor value) => new Rgba { R = (float)(value.Component0 ?? 0), G = (float)(value.Component1 ?? 0), B = (float)(value.Component2 ?? 0), A = (float)value.Alpha };
    }

    public sealed class EyeAnimation
    {
        public float Spread { get; set; }

        public float BlinkRate { get; set; }
    }

    public sealed class LimbAnimation
    {
        public float Reach { get; set; }

        public int Joints { get; set; }
    }

    public sealed class BossEnemyAnimation
    {
        public float Speed { get; set; }

        public int Health { get; set; }

        public AttackPhase OpeningPhase { get; set; }

        public TimeSpan WindUp { get; set; }

        public TokenDimension ShadowOffset { get; set; }

        [TokenConverter(typeof(RgbaConverter))]
        public Rgba Tint { get; set; }

        public EyeAnimation Eye { get; set; } = new EyeAnimation();

        public Dictionary<string, LimbAnimation> Limbs { get; set; } = new Dictionary<string, LimbAnimation>();

        [TokenPath("Shared.Gravity")]
        public float Gravity { get; set; }

        public float Unused { get; set; } = 42;
    }

    [TokenMappable(typeof(BossEnemyAnimation))]
    [TokenSerializable(typeof(BossEnemyAnimation))]
    public static partial class GameTokenContext
    {
    }
}

// The members the Phase 06 generator test rejects, one type each, with no context (the generator would fail the build).
namespace AmberIndex.Reflection.Tests.Models.Unreadable
{
    public class ObjectMember
    {
        public object Thing { get; set; } = new object();
    }

    public class ListMember
    {
        public List<double> Items { get; set; } = new List<double>();
    }

    public class BoolMember
    {
        public bool Flag { get; set; }
    }

    public class StringMember
    {
        public string Name { get; set; } = string.Empty;
    }

    public class BadConverter
    {
        [TokenConverter(typeof(string))]
        public double Bad { get; set; }
    }

    public class SelfMember
    {
        public SelfMember? Self { get; set; }
    }

    public class DottedName
    {
        [TokenName("a.b")]
        public double Dotted { get; set; }
    }

    public class EmptyPathName
    {
        [TokenPath("a..b")]
        public double Path { get; set; }
    }

    public class IgnoredAndRequired
    {
        [TokenIgnore]
        [TokenRequired]
        public double Both { get; set; }
    }

    public class NameAndPath
    {
        [TokenName("X")]
        [TokenPath("A.X")]
        public double Both { get; set; }
    }

    public class TwinNames
    {
        public double Twin { get; set; }

        [TokenName("Twin")]
        public double Other { get; set; }
    }

    // Under a camelCase policy, Speed also reads "speed", which Other reads.
    public class PolicyTwins
    {
        public double Speed { get; set; }

        [TokenName("speed")]
        public double Other { get; set; }
    }

    // A required member that is not mapped, and no constructor that sets required members: Create has no value for it.
    public class UnsetRequired
    {
        [TokenIgnore]
        public required double Seed { get; set; }

        public double Speed { get; set; }
    }

    public class Mistyped
    {
        [TokenType("color")]
        public double Value { get; set; }
    }

    // [TokenType] beside a converter is checked against the converter's TValue.
    public sealed class Half : ITokenConverter<double, double>
    {
        public double ToToken(double value) => value / 2;

        public double FromToken(double value) => value * 2;
    }

    public class MistypedConverter
    {
        [TokenConverter(typeof(Half))]
        [TokenType("color")]
        public double Value { get; set; }
    }
}
