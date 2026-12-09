using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using static HiddenDesktopRunner.NativeMethods;

namespace HiddenDesktopRunner;

/// <summary>
/// Runs one program on a new, never-shown desktop so that test windows cannot
/// appear on, or take focus from, the owner's screen. The desktop is created with
/// CreateDesktopW and is never switched to. The program and every process it
/// starts inherit that desktop and live in a kill-on-close job object, so they
/// are all ended on timeout, when the program exits, or if the runner dies.
/// </summary>
internal static unsafe class Program
{
    private const int UsageExitCode = 2;
    private const int TimeoutExitCode = 124;
    private const int RunnerFailureExitCode = 125;
    private const int ProgramNotFoundExitCode = 127;
    private const uint LeftoverExitCode = 1;
    private const uint KillWaitMilliseconds = 10_000;
    private const int OutputDrainMilliseconds = 10_000;

    private const uint DesktopAccess =
        DESKTOP_READOBJECTS | DESKTOP_CREATEWINDOW | DESKTOP_CREATEMENU | DESKTOP_HOOKCONTROL
        | DESKTOP_ENUMERATE | DESKTOP_WRITEOBJECTS | READ_CONTROL;

    private static int Main(string[] args)
    {
        RunnerArguments options;
        string commandLine;
        try
        {
            options = RunnerArguments.Parse(args);
            commandLine = CommandLineQuoting.Build(options.Program, options.Arguments);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine("HiddenDesktopRunner: " + e.Message);
            Console.Error.WriteLine(RunnerArguments.Usage);
            return UsageExitCode;
        }

        // Hard-error boxes (missing DLL, no disk) and Windows Error Reporting crash dialogs
        // are shown on the input desktop, the owner's real screen, not on the hidden one.
        // The child inherits this error mode because CREATE_DEFAULT_ERROR_MODE is not used.
        SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX);

        string desktopName = "GamesLauncherTests-" + Guid.NewGuid().ToString("N");
        nint desktop = CreateDesktopW(desktopName, 0, 0, 0, DesktopAccess, 0);
        if (desktop == 0)
        {
            Console.Error.WriteLine("HiddenDesktopRunner: could not create the hidden desktop: " + LastError());
            return RunnerFailureExitCode;
        }

        Console.WriteLine($"HiddenDesktopRunner: desktop {desktopName}");
        int exitCode;
        try
        {
            string desktopPath = GetWindowStationName() + "\\" + desktopName;
            exitCode = RunOnDesktop(desktopPath, commandLine, options.TimeoutSeconds);
        }
        catch (RunnerException e)
        {
            Console.Error.WriteLine("HiddenDesktopRunner: " + e.Message);
            exitCode = e.ExitCode;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("HiddenDesktopRunner: unexpected failure: " + e);
            exitCode = RunnerFailureExitCode;
        }
        finally
        {
            if (!CloseDesktop(desktop))
            {
                Console.Error.WriteLine("HiddenDesktopRunner: could not close the hidden desktop: " + LastError());
            }
        }

        Console.WriteLine($"HiddenDesktopRunner: exit {exitCode}");
        return exitCode;
    }

    private static int RunOnDesktop(string desktopPath, string commandLine, int timeoutSeconds)
    {
        // Closing this handle (in finally, or by the OS if the runner itself is killed)
        // ends every process still in the job.
        nint job = CreateKillOnCloseJob();
        SafeFileHandle? stdoutRead = null, stdoutWrite = null, stderrRead = null, stderrWrite = null, stdinNul = null;
        PROCESS_INFORMATION process = default;
        try
        {
            CreateChildPipe(out stdoutRead, out stdoutWrite);
            CreateChildPipe(out stderrRead, out stderrWrite);
            stdinNul = OpenInheritableNul();

            process = StartSuspended(desktopPath, commandLine, stdinNul, stdoutWrite, stderrWrite);
            if (!AssignProcessToJobObject(job, process.hProcess))
            {
                string error = LastError();
                TerminateProcess(process.hProcess, RunnerFailureExitCode);
                throw new RunnerException("could not put the program in a job object: " + error);
            }

            // Only the child may hold the write ends, so the readers see end-of-file when it is gone.
            stdoutWrite.Dispose();
            stderrWrite.Dispose();
            stdinNul.Dispose();

            Thread stdoutPump = StartForwarding(stdoutRead, Console.OpenStandardOutput(), "stdout");
            Thread stderrPump = StartForwarding(stderrRead, Console.OpenStandardError(), "stderr");

            if (ResumeThread(process.hThread) == uint.MaxValue)
            {
                string error = LastError();
                TerminateJobObject(job, RunnerFailureExitCode);
                throw new RunnerException("could not resume the program: " + error);
            }

            int exitCode = WaitForProgram(job, process.hProcess, timeoutSeconds);

            stdoutPump.Join(OutputDrainMilliseconds);
            stderrPump.Join(OutputDrainMilliseconds);
            return exitCode;
        }
        finally
        {
            CloseHandle(job);
            if (process.hThread != 0)
            {
                CloseHandle(process.hThread);
            }

            if (process.hProcess != 0)
            {
                CloseHandle(process.hProcess);
            }

            stdoutWrite?.Dispose();
            stderrWrite?.Dispose();
            stdinNul?.Dispose();
            stdoutRead?.Dispose();
            stderrRead?.Dispose();
        }
    }

    private static int WaitForProgram(nint job, nint process, int timeoutSeconds)
    {
        uint wait = WaitForSingleObject(process, (uint)timeoutSeconds * 1000);
        if (wait == WAIT_OBJECT_0)
        {
            if (!GetExitCodeProcess(process, out uint code))
            {
                throw new RunnerException("could not read the program's exit code: " + LastError());
            }

            EndLeftoverProcesses(job);
            return unchecked((int)code);
        }

        if (wait == WAIT_TIMEOUT)
        {
            Console.Error.WriteLine(
                $"HiddenDesktopRunner: timed out after {timeoutSeconds} seconds; ending the program and all its child processes");
            if (!TerminateJobObject(job, TimeoutExitCode))
            {
                throw new RunnerException("could not end the timed-out processes: " + LastError(), TimeoutExitCode);
            }

            WaitForSingleObject(process, KillWaitMilliseconds);
            return TimeoutExitCode;
        }

        throw new RunnerException("waiting for the program failed: " + LastError());
    }

    /// <summary>Ends processes the program started but left running, such as an app under test.</summary>
    private static void EndLeftoverProcesses(nint job)
    {
        JOBOBJECT_BASIC_ACCOUNTING_INFORMATION accounting = default;
        bool counted = QueryInformationJobObject(
            job, JobObjectBasicAccountingInformation, &accounting, (uint)sizeof(JOBOBJECT_BASIC_ACCOUNTING_INFORMATION), 0);
        if (counted && accounting.ActiveProcesses == 0)
        {
            return;
        }

        if (counted)
        {
            Console.Error.WriteLine(
                $"HiddenDesktopRunner: ending {accounting.ActiveProcesses} process(es) left running on the hidden desktop");
        }

        // If counting failed, end the job anyway: nothing may outlive the run.
        TerminateJobObject(job, LeftoverExitCode);
    }

    private static nint CreateKillOnCloseJob()
    {
        nint job = CreateJobObjectW(0, 0);
        if (job == 0)
        {
            throw new RunnerException("could not create a job object: " + LastError());
        }

        var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        // DIE_ON_UNHANDLED_EXCEPTION: a crashing process in the job ends at once
        // instead of raising a "has stopped working" dialog on the owner's screen.
        limits.BasicLimitInformation.LimitFlags =
            JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION;
        if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, &limits, (uint)sizeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)))
        {
            string error = LastError();
            CloseHandle(job);
            throw new RunnerException("could not configure the job object: " + error);
        }

        return job;
    }

    private static void CreateChildPipe(out SafeFileHandle parentRead, out SafeFileHandle childWrite)
    {
        var inheritable = new SECURITY_ATTRIBUTES { nLength = sizeof(SECURITY_ATTRIBUTES), bInheritHandle = 1 };
        if (!CreatePipe(out parentRead, out childWrite, ref inheritable, 0))
        {
            throw new RunnerException("could not create an output pipe: " + LastError());
        }

        if (!SetHandleInformation(parentRead, HANDLE_FLAG_INHERIT, 0))
        {
            throw new RunnerException("could not make the pipe's read end private: " + LastError());
        }
    }

    /// <summary>The child reads standard input from NUL, so it can never wait for keyboard input.</summary>
    private static SafeFileHandle OpenInheritableNul()
    {
        var inheritable = new SECURITY_ATTRIBUTES { nLength = sizeof(SECURITY_ATTRIBUTES), bInheritHandle = 1 };
        SafeFileHandle nul = CreateFileW("NUL", GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, ref inheritable, OPEN_EXISTING, 0, 0);
        if (nul.IsInvalid)
        {
            throw new RunnerException("could not open NUL for standard input: " + LastError());
        }

        return nul;
    }

    /// <summary>
    /// Starts the program suspended on the hidden desktop. Handle inheritance is
    /// limited to exactly the three standard handles with PROC_THREAD_ATTRIBUTE_HANDLE_LIST.
    /// </summary>
    private static PROCESS_INFORMATION StartSuspended(
        string desktopPath, string commandLine, SafeFileHandle stdin, SafeFileHandle stdout, SafeFileHandle stderr)
    {
        nuint size = 0;
        InitializeProcThreadAttributeList(0, 1, 0, ref size);
        if (size == 0)
        {
            throw new RunnerException("could not size the process attribute list: " + LastError());
        }

        nint attributeList = Marshal.AllocHGlobal((nint)size);
        bool initialized = false;
        try
        {
            if (!InitializeProcThreadAttributeList(attributeList, 1, 0, ref size))
            {
                throw new RunnerException("could not create the process attribute list: " + LastError());
            }

            initialized = true;
            nint* inherited = stackalloc nint[3];
            inherited[0] = stdin.DangerousGetHandle();
            inherited[1] = stdout.DangerousGetHandle();
            inherited[2] = stderr.DangerousGetHandle();
            if (!UpdateProcThreadAttribute(attributeList, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST, inherited, (nuint)(3 * sizeof(nint)), 0, 0))
            {
                throw new RunnerException("could not set the inherited handle list: " + LastError());
            }

            // CreateProcessW may write to the command line buffer, so it must be a private copy.
            char[] commandBuffer = (commandLine + '\0').ToCharArray();
            fixed (char* desktop = desktopPath)
            fixed (char* command = commandBuffer)
            {
                var startup = new STARTUPINFOEXW();
                startup.StartupInfo.cb = sizeof(STARTUPINFOEXW);
                startup.StartupInfo.lpDesktop = (nint)desktop;
                startup.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
                startup.StartupInfo.hStdInput = inherited[0];
                startup.StartupInfo.hStdOutput = inherited[1];
                startup.StartupInfo.hStdError = inherited[2];
                startup.lpAttributeList = attributeList;

                // lpApplicationName is null, so Windows takes the program from the
                // command line and searches PATH for it (adding .exe when needed).
                if (!CreateProcessW(
                        null, command, 0, 0, true,
                        CREATE_SUSPENDED | CREATE_UNICODE_ENVIRONMENT | EXTENDED_STARTUPINFO_PRESENT,
                        0, null, ref startup, out PROCESS_INFORMATION process))
                {
                    int error = Marshal.GetLastPInvokeError();
                    bool notFound = error is ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND;
                    throw new RunnerException(
                        $"could not start {commandLine}: {new Win32Exception(error).Message}",
                        notFound ? ProgramNotFoundExitCode : RunnerFailureExitCode);
                }

                return process;
            }
        }
        finally
        {
            if (initialized)
            {
                DeleteProcThreadAttributeList(attributeList);
            }

            Marshal.FreeHGlobal(attributeList);
        }
    }

    /// <summary>Copies the child's output bytes unchanged to the runner's own stream as they arrive.</summary>
    private static Thread StartForwarding(SafeFileHandle source, Stream destination, string name)
    {
        var thread = new Thread(() =>
        {
            try
            {
                using var input = new FileStream(source, FileAccess.Read, bufferSize: 0);
                var buffer = new byte[4096];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    destination.Write(buffer, 0, read);
                    destination.Flush();
                }
            }
            catch (IOException)
            {
                // A broken pipe means the child side is closed: the output is complete.
            }
        })
        {
            IsBackground = true,
            Name = "Forward " + name,
        };
        thread.Start();
        return thread;
    }

    private static string GetWindowStationName()
    {
        const int capacity = 256;
        char* name = stackalloc char[capacity];
        if (!GetUserObjectInformationW(GetProcessWindowStation(), UOI_NAME, name, capacity * sizeof(char), out _))
        {
            throw new RunnerException("could not read the window station name: " + LastError());
        }

        return new string(name);
    }

    private static string LastError() => new Win32Exception(Marshal.GetLastPInvokeError()).Message;

    private sealed class RunnerException(string message, int exitCode = RunnerFailureExitCode) : Exception(message)
    {
        public int ExitCode { get; } = exitCode;
    }
}
