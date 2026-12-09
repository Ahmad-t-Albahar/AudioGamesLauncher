using System.Text;

namespace HiddenDesktopRunner;

/// <summary>
/// Builds a Windows command line that CommandLineToArgvW (and the C runtime)
/// splits back into exactly the original program and arguments.
/// </summary>
internal static class CommandLineQuoting
{
    public static string Build(string program, IEnumerable<string> arguments)
    {
        var line = new StringBuilder(QuoteProgram(program));
        foreach (var argument in arguments)
        {
            line.Append(' ').Append(QuoteArgument(argument));
        }

        return line.ToString();
    }

    /// <summary>
    /// The program name (argv[0]) is parsed without backslash escapes: quotes only
    /// group, so it is wrapped in quotes when it holds white space and can never
    /// contain a quote itself.
    /// </summary>
    public static string QuoteProgram(string program)
    {
        if (program.Length == 0)
        {
            throw new ArgumentException("The program name is empty.", nameof(program));
        }

        if (program.Contains('"'))
        {
            throw new ArgumentException("The program name cannot contain a double quote.", nameof(program));
        }

        return program.AsSpan().IndexOfAny(" \t") >= 0 ? "\"" + program + "\"" : program;
    }

    /// <summary>
    /// Quotes one argument: backslashes are literal unless they precede a quote,
    /// so a run of backslashes is doubled before a quote and before the closing quote.
    /// </summary>
    public static string QuoteArgument(string argument)
    {
        if (argument.Length > 0 && argument.AsSpan().IndexOfAny(" \t\n\v\"") < 0)
        {
            return argument;
        }

        var quoted = new StringBuilder(argument.Length + 2);
        quoted.Append('"');
        int backslashes = 0;
        foreach (char c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                quoted.Append('\\', (backslashes * 2) + 1).Append('"');
            }
            else
            {
                quoted.Append('\\', backslashes).Append(c);
            }

            backslashes = 0;
        }

        quoted.Append('\\', backslashes * 2).Append('"');
        return quoted.ToString();
    }
}
