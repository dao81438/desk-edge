using System;
using System.Globalization;

namespace DesktopPanel;

// Only decimal arithmetic is supported. No expression is passed to a shell.
internal sealed class Calculator(string expression)
{
    private int position;

    public static decimal Evaluate(string expression)
    {
        if (expression.Length > 200)
            throw new FormatException();
        var parser = new Calculator(expression);
        decimal result = parser.Sum();
        if (parser.position != expression.Length)
            throw new FormatException();
        return result;
    }

    private decimal Sum()
    {
        decimal result = Product();
        while (true)
        {
            if (Take('+'))
                result += Product();
            else if (Take('-'))
                result -= Product();
            else
                return result;
        }
    }

    private decimal Product()
    {
        decimal result = Factor();
        while (true)
        {
            if (Take('*'))
                result *= Factor();
            else if (Take('/'))
                result /= Factor();
            else if (Take('%'))
                result %= Factor();
            else
                return result;
        }
    }

    private decimal Factor()
    {
        if (Take('-'))
            return -Factor();
        if (Take('+'))
            return Factor();
        if (Take('('))
        {
            decimal nested = Sum();
            if (!Take(')'))
                throw new FormatException();
            return nested;
        }
        int start = position;
        while (position < expression.Length && (char.IsAsciiDigit(expression[position]) || expression[position] == '.'))
            position++;
        return decimal.Parse(expression.AsSpan(start, position - start), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture);
    }

    private bool Take(char token)
    {
        while (position < expression.Length && char.IsWhiteSpace(expression[position]))
            position++;
        if (position == expression.Length || expression[position] != token)
            return false;
        position++;
        return true;
    }
}
