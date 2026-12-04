namespace AmberIndex.Editor.ValueEditors;

using System;
using System.Globalization;

/// <summary>
/// Evaluates the arithmetic a number field accepts: invariant-culture numbers (<c>1.5</c>, <c>.5</c>, <c>2e3</c>),
/// <c>+ - * /</c> with the usual precedence, unary signs and parentheses. A hand-written parser: nothing is compiled
/// or looked up at run time, so it stays Native AOT safe and cannot run anything but arithmetic.
/// </summary>
internal static class NumberExpression
{
    // Bounds the recursion: deeper nesting than any person types is refused rather than overflowing the stack.
    private const int MaxDepth = 64;

    private const string NotANumber = "Not a number: type a number such as 12.5, or arithmetic such as 16*2.";

    /// <summary>Evaluates <paramref name="text"/>; on failure <paramref name="error"/> says why.</summary>
    public static bool TryEvaluate(string text, out double value, out string? error)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Type a number.";
            return false;
        }

        var parser = new Parser(text);
        if (!parser.TryExpression(0, out var result) || !parser.AtEnd())
        {
            error = NotANumber;
            return false;
        }

        if (!double.IsFinite(result))
        {
            error = "The result is too large or not a number (a division by zero?).";
            return false;
        }

        value = result;
        error = null;
        return true;
    }

    private struct Parser(string text)
    {
        private int position;

        public bool AtEnd()
        {
            SkipSpaces();
            return position == text.Length;
        }

        public bool TryExpression(int depth, out double value)
        {
            if (!TryTerm(depth, out value))
            {
                return false;
            }

            while (true)
            {
                SkipSpaces();
                if (position >= text.Length || (text[position] != '+' && text[position] != '-'))
                {
                    return true;
                }

                var add = text[position++] == '+';
                if (!TryTerm(depth, out var right))
                {
                    return false;
                }

                value = add ? value + right : value - right;
            }
        }

        private bool TryTerm(int depth, out double value)
        {
            if (!TryFactor(depth, out value))
            {
                return false;
            }

            while (true)
            {
                SkipSpaces();
                if (position >= text.Length || (text[position] != '*' && text[position] != '/'))
                {
                    return true;
                }

                var multiply = text[position++] == '*';
                if (!TryFactor(depth, out var right))
                {
                    return false;
                }

                value = multiply ? value * right : value / right;
            }
        }

        private bool TryFactor(int depth, out double value)
        {
            value = 0;
            if (depth > MaxDepth)
            {
                return false;
            }

            SkipSpaces();
            if (position >= text.Length)
            {
                return false;
            }

            var c = text[position];
            if (c is '+' or '-')
            {
                position++;
                if (!TryFactor(depth + 1, out var operand))
                {
                    return false;
                }

                value = c == '-' ? -operand : operand;
                return true;
            }

            if (c == '(')
            {
                position++;
                if (!TryExpression(depth + 1, out value))
                {
                    return false;
                }

                SkipSpaces();
                if (position >= text.Length || text[position] != ')')
                {
                    return false;
                }

                position++;
                return true;
            }

            return TryNumber(out value);
        }

        private bool TryNumber(out double value)
        {
            value = 0;
            var start = position;
            var digits = SkipDigits();
            if (position < text.Length && text[position] == '.')
            {
                position++;
                digits += SkipDigits();
            }

            if (digits == 0)
            {
                return false;
            }

            if (position < text.Length && text[position] is 'e' or 'E')
            {
                position++;
                if (position < text.Length && text[position] is '+' or '-')
                {
                    position++;
                }

                if (SkipDigits() == 0)
                {
                    return false;
                }
            }

            return double.TryParse(text.AsSpan(start, position - start), NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value);
        }

        private int SkipDigits()
        {
            var start = position;
            while (position < text.Length && char.IsAsciiDigit(text[position]))
            {
                position++;
            }

            return position - start;
        }

        private void SkipSpaces()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
            {
                position++;
            }
        }
    }
}
