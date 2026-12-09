namespace GamesLauncher.Core.Launching;

/// <summary>Why Windows did not start a program, in the few kinds the launcher has plain words for.</summary>
public enum LaunchFailureReason
{
    /// <summary>The program (or a folder on its path) was not found.</summary>
    NotFound,

    /// <summary>Windows did not allow access to the program.</summary>
    AccessDenied,

    /// <summary>The file is not a program this Windows can run.</summary>
    NotRunnable,

    /// <summary>Starting it was cancelled, for example at the administrator prompt.</summary>
    Cancelled,

    /// <summary>Any other reason, or none given.</summary>
    Unknown,
}

/// <summary>
/// Sorts the Windows error code of a failed start (<see cref="LaunchResult.ErrorCode"/>) into a
/// <see cref="LaunchFailureReason"/>, so the app can speak plain words instead of Windows' own text.
/// </summary>
public static class LaunchFailure
{
    public const int ErrorFileNotFound = 2;
    public const int ErrorPathNotFound = 3;
    public const int ErrorAccessDenied = 5;
    public const int ErrorBadFormat = 11;
    public const int ErrorBadExeFormat = 193;
    public const int ErrorExeMachineTypeMismatch = 216;
    public const int ErrorCancelled = 1223;

    public static LaunchFailureReason Classify(int? errorCode) => errorCode switch
    {
        ErrorFileNotFound or ErrorPathNotFound => LaunchFailureReason.NotFound,
        ErrorAccessDenied => LaunchFailureReason.AccessDenied,
        ErrorBadExeFormat or ErrorExeMachineTypeMismatch or ErrorBadFormat => LaunchFailureReason.NotRunnable,
        ErrorCancelled => LaunchFailureReason.Cancelled,
        _ => LaunchFailureReason.Unknown,
    };
}
