// The types of the Phase 05 generator tests (tests/AmberIndex.Generators.Tests/ObjectTokensTests.cs), one namespace per
// test, with a [TokenSerializable] context each so the generated writer and the reflection route write the same type.
// Keep them in step with that file: a type added there gets its mirror here.
using System;
using System.Collections.Generic;
using AmberIndex.Mapping;

namespace AmberIndex.Reflection.Tests.Models.Golden
{
    public enum Mood
    {
        Calm = 1,
        Angry = 5,
    }

    public struct Rgb
    {
        public byte R;
        public byte G;
        public byte B;
    }

    public sealed class RgbConverter : ITokenConverter<Rgb, TokenColor>
    {
        public TokenColor ToToken(Rgb value) => new TokenColor(TokenColorSpace.Srgb, value.R / 255.0, value.G / 255.0, value.B / 255.0);

        public Rgb FromToken(TokenColor value) => throw new NotSupportedException();
    }

    public sealed class Eye
    {
        [TokenName("Spread")]
        public float SpreadRight { get; set; } = 1.5f;

        [TokenIgnore]
        public int Cache { get; set; } = 99;
    }

    public class BossEnemyAnimation
    {
        [TokenDescription("Units per second")]
        public double Speed { get; set; } = 120;

        public int Health = 300;

        public Mood Mood { get; set; } = Mood.Angry;

        public TimeSpan Blink { get; set; } = TimeSpan.FromMilliseconds(250);

        [TokenConverter(typeof(RgbConverter))]
        public Rgb Tint { get; set; } = new Rgb { R = 255, G = 0, B = 0 };

        [TokenType("fontFamily")]
        public string Font { get; set; } = "Inter";

        [TokenDeprecated("Use Speed")]
        public float? OldSpeed { get; set; } = 100;

        public float? Unset { get; set; }

        public Eye Eye { get; set; } = new Eye();

        public Eye? NoEye { get; set; }

        public Dictionary<string, double> Phases { get; set; } = new Dictionary<string, double> { ["Intro"] = 1, ["Rage"] = 2 };

        public TokenDimension Size { get; set; } = new TokenDimension(16, TokenDimensionUnit.Px);
    }

    [TokenSerializable(typeof(BossEnemyAnimation))]
    public static partial class GameTokenContext
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Small
{
    public class Eye
    {
        public float Spread { get; set; }
    }

    public class Model
    {
        [TokenDescription("Units")]
        public double Speed { get; set; }

        public float? Old { get; set; }

        public Eye? Eye { get; set; }
    }

    [TokenSerializable(typeof(Model))]
    public static partial class Context
    {
    }
}

namespace AmberIndex.Reflection.Tests.Models.Naming
{
    public class Model
    {
        public double JumpHeight { get; set; } = 1;

        [TokenName("UIScale")]
        public double Scale { get; set; } = 2;
    }

    [TokenSerializable(typeof(Model))]
    [TokenNaming(TokenNamingPolicy.KebabCase)]
    public static partial class Context
    {
    }
}

// The order reflection cannot see: a property with no backing field, then a public field, then an auto property. The
// generator writes them in source order (Computed, Field, Auto); reflection reads the field's position from metadata but
// not the property's, and places Computed just before Auto (TokenReflectionContext remarks).
namespace AmberIndex.Reflection.Tests.Models.Order
{
    public class Model
    {
        public double Computed => 1;

        public double Field = 2;

        public double Auto { get; set; } = 3;
    }

    // Every member kind the rules write, interleaved: fields, auto properties, init and get-only auto properties, a
    // computed property just before an auto property, and inherited members first.
    public class Base
    {
        public double Inherited { get; set; } = 1;

        public double InheritedField = 2;
    }

    public class Mixed : Base
    {
        public double A = 3;

        public double B { get; set; } = 4;

        public double C = 5;

        public double D => 6;

        public double E { get; } = 7;

        public double F = 8;

        public double G { get; set; } = 9;

        public readonly double H = 10;
    }

    [TokenSerializable(typeof(Model))]
    [TokenSerializable(typeof(Mixed))]
    public static partial class Context
    {
    }
}

// ObjectTokensTests.An_overridden_property_is_one_member: an override is the member it overrides.
namespace AmberIndex.Reflection.Tests.Models.Overrides
{
    public class Base
    {
        public virtual double Speed { get; set; } = 1;
    }

    public class Model : Base
    {
        public override double Speed { get; set; } = 2;
    }

    // An override of the setter alone: the property keeps the base getter, so it is written.
    public class SetterBase
    {
        public virtual double Speed { get; set; } = 1;
    }

    public class SetterOnly : SetterBase
    {
        public override double Speed
        {
            set => base.Speed = value;
        }
    }

    public class Animal
    {
        public double Legs { get; set; } = 4;
    }

    public sealed class Dog : Animal
    {
        public double Tail { get; set; } = 1;
    }

#if NET // Covariant return types need .NET 5 or later.
    public class CovariantBase
    {
        public virtual Animal Pet { get; } = new Animal();
    }

    // A covariant override (C# 9): one member, of the derived type.
    public class Covariant : CovariantBase
    {
        public override Dog Pet { get; } = new Dog();
    }
#endif

    // Integers keep every digit, ulong included.
    public class Digits
    {
        public long Big { get; set; } = 9007199254740993L;

        public ulong Huge { get; set; } = ulong.MaxValue;
    }

    [TokenSerializable(typeof(SetterOnly))]
#if NET
    [TokenSerializable(typeof(Covariant))]
#endif
    [TokenSerializable(typeof(Digits))]
    [TokenSerializable(typeof(Model))]
    public static partial class Context
    {
    }
}

// The members the Phase 05 generator test rejects, one type each, with no context (the generator would fail the build).
namespace AmberIndex.Reflection.Tests.Models.Unmappable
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

    public class DollarName
    {
        [TokenName("$x")]
        public double Dollar { get; set; }
    }

    public class TwinNames
    {
        public double Twin { get; set; }

        [TokenName("Twin")]
        public double Other { get; set; }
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
