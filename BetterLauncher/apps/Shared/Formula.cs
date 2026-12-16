using System.Globalization;

namespace Better;

sealed class Formula
{
    readonly string s;
    readonly Func<string, double?> lookup;
    int i;

    Formula(string text, Func<string, double?> lookup) { s = text; this.lookup = lookup; }

    public static double Eval(string text, Func<string, double?> lookup)
    {
        var f = new Formula(text, lookup);
        double v = f.Sum();
        if (f.Peek() != '\0') throw new FormatException($"Unexpected '{f.Peek()}'");
        return double.IsFinite(v) ? v : throw new ArithmeticException("Not a finite number");
    }

    char Peek() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; return i < s.Length ? s[i] : '\0'; }
    bool Eat(char c) { if (Peek() != c) return false; i++; return true; }
    void Need(char c) { if (!Eat(c)) throw new FormatException($"Missing '{c}'"); }

    double Sum()
    {
        double v = Term();
        while (true)
            if (Eat('+')) v += Term();
            else if (Eat('-')) v -= Term();
            else return v;
    }

    double Term()
    {
        double v = Unary();
        while (true)
            if (Eat('*')) v *= Unary();
            else if (Eat('/')) v /= Unary();
            else if (Eat('%')) v %= Unary();
            else return v;
    }

    double Unary()
    {
        if (Eat('-')) return -Unary();
        if (Eat('+')) return Unary();
        double v = Primary();
        return Eat('^') ? Math.Pow(v, Unary()) : v;
    }

    string Name()
    {
        Peek();
        int start = i;
        while (i < s.Length && char.IsLetterOrDigit(s[i])) i++;
        return s[start..i].ToUpperInvariant();
    }

    double Primary()
    {
        if (Eat('(')) { double inner = Sum(); Need(')'); return inner; }
        char c = Peek();
        if (char.IsDigit(c) || c == '.') return Number();
        if (!char.IsLetter(c)) throw new FormatException("Incomplete expression");
        string name = Name();
        if (!Eat('('))
            return name switch { "PI" => Math.PI, "E" => Math.E, _ => lookup(name) ?? 0 };

        var args = new List<double>();
        do Argument(args); while (Eat(','));
        Need(')');
        double One() => args.Count == 1 ? args[0] : throw new FormatException($"{name} takes one value");
        return name switch
        {
            "SUM" => args.Sum(),
            "AVERAGE" => args.Count > 0 ? args.Average() : throw new ArithmeticException("Nothing to average"),
            "MIN" => args.Count > 0 ? args.Min() : 0,
            "MAX" => args.Count > 0 ? args.Max() : 0,
            "COUNT" => args.Count,
            "MEDIAN" => args.Count > 0 ? (args.Order().ElementAt((args.Count - 1) / 2) + args.Order().ElementAt(args.Count / 2)) / 2 : throw new ArithmeticException("Nothing to rank"),
            "PRODUCT" => args.Aggregate(1.0, (a, b) => a * b),
            "FLOOR" => Math.Floor(One()),
            "CEILING" => Math.Ceiling(One()),
            "ASIN" => Math.Asin(One()),
            "ACOS" => Math.Acos(One()),
            "ATAN" => Math.Atan(One()),
            "SQRT" => Math.Sqrt(One()),
            "ABS" => Math.Abs(One()),
            "ROUND" => args.Count == 2 ? Math.Round(args[0], (int)Math.Clamp(args[1], 0, 15), MidpointRounding.AwayFromZero) : Math.Round(One(), MidpointRounding.AwayFromZero),
            "SIN" => Math.Sin(One()),
            "COS" => Math.Cos(One()),
            "TAN" => Math.Tan(One()),
            "LN" => Math.Log(One()),
            "LOG" => Math.Log10(One()),
            _ => throw new FormatException($"Unknown function {name}"),
        };
    }

    void Argument(List<double> args)
    {
        Peek();
        int start = i;
        string from = Name();
        if (from.Length > 0 && Eat(':'))
        {
            var (c1, r1) = Cell(from);
            var (c2, r2) = Cell(Name());
            for (int r = Math.Min(r1, r2); r <= Math.Max(r1, r2); r++)
                for (int c = Math.Min(c1, c2); c <= Math.Max(c1, c2); c++)
                    if (lookup($"{(char)('A' + c)}{r + 1}") is double v) args.Add(v);
            return;
        }
        i = start;
        if (from.Length > 1 && char.IsDigit(from[^1]) && char.IsLetter(from[0]))
        {
            i += from.Length;
            if (Peek() is ',' or ')') { if (lookup(from) is double v) args.Add(v); return; }
            i = start;
        }
        args.Add(Sum());
    }

    public static (int Col, int Row) Cell(string name) =>
        name.Length > 1 && name[0] is >= 'A' and <= 'Z' && int.TryParse(name.AsSpan(1), NumberStyles.None, null, out int row) && row > 0
            ? (name[0] - 'A', row - 1)
            : throw new FormatException($"Bad cell {name}");

    double Number()
    {
        int start = i;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
        if (i + 1 < s.Length && s[i] is 'e' or 'E' && (char.IsDigit(s[i + 1]) || s[i + 1] is '+' or '-'))
            for (i += 2; i < s.Length && char.IsDigit(s[i]); i++) { }
        return double.Parse(s.AsSpan(start, i - start), CultureInfo.InvariantCulture);
    }
}
