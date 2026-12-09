using System.Globalization;

namespace HiddenDesktopRunner;

/// <summary>
/// Parsed form of <c>HiddenDesktopRunner [--timeout-seconds N] [--] &lt;program&gt; [args...]</c>.
/// Options are read only before the program; everything from the program on is passed through.
/// </summary>
internal sealed record RunnerArguments(int TimeoutSeconds, string Program, IReadOnlyList<string> Arguments)
{
    public const int DefaultTimeoutSeconds = 900;

    // Keeps the timeout in milliseconds well inside WaitForSingleObject's range.
    public const int MaxTimeoutSeconds = 2_000_000;

    public const string Usage =
        "Usage: HiddenDesktopRunner [--timeout-seconds N] [--] <program> [args...]";

    /// <exception cref="ArgumentException">The arguments are not valid; the message says why.</exception>
    public static RunnerArguments Parse(IReadOnlyList<string> args)
    {
        int timeout = DefaultTimeoutSeconds;
        int i = 0;
        while (i < args.Count)
        {
            string arg = args[i];
            if (arg == "--")
            {
                i++;
                break;
            }

            if (arg == "--timeout-seconds")
            {
                if (i + 1 >= args.Count)
                {
                    throw new ArgumentException("--timeout-seconds needs a value.");
                }

                string value = args[i + 1];
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out timeout)
                    || timeout < 1 || timeout > MaxTimeoutSeconds)
                {
                    throw new ArgumentException(
                        $"--timeout-seconds must be a whole number from 1 to {MaxTimeoutSeconds}, not '{value}'.");
                }

                i += 2;
                continue;
            }

            if (arg.StartsWith('-') && arg.Length > 1)
            {
                throw new ArgumentException($"Unknown option '{arg}'.");
            }

            break;
        }

        if (i >= args.Count)
        {
            throw new ArgumentException("No program to run was given.");
        }

        return new RunnerArguments(timeout, args[i], args.Skip(i + 1).ToArray());
    }
}
