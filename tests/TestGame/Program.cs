// Records one line per start in the file named by GAMESLAUNCHER_TEST_GAME_OUTPUT, then exits:
// this exe's full path, the working folder it was started in, and its arguments, separated by tabs.
// Without the variable it does nothing, so starting it by accident is harmless.
const string OutputVariable = "GAMESLAUNCHER_TEST_GAME_OUTPUT";

string? output = Environment.GetEnvironmentVariable(OutputVariable);
if (string.IsNullOrEmpty(output))
{
    return 0;
}

string line = string.Join('\t', Environment.ProcessPath ?? "", Environment.CurrentDirectory, string.Join(' ', args));
for (int attempt = 0; ; attempt++)
{
    try
    {
        File.AppendAllText(output, line + Environment.NewLine);
        return 0;
    }
    catch (IOException) when (attempt < 20)
    {
        // Another start (or the test reading the file) has it open; try again shortly.
        Thread.Sleep(50);
    }
}
