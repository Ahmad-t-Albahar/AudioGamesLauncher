using GamesLauncher.Core.Launching;

namespace GamesLauncher.Core.Tests.Launching;

[TestClass]
public class LaunchFailureTests
{
    [TestMethod]
    [DataRow(2, LaunchFailureReason.NotFound)]
    [DataRow(3, LaunchFailureReason.NotFound)]
    [DataRow(5, LaunchFailureReason.AccessDenied)]
    [DataRow(11, LaunchFailureReason.NotRunnable)]
    [DataRow(193, LaunchFailureReason.NotRunnable)]
    [DataRow(216, LaunchFailureReason.NotRunnable)]
    [DataRow(1223, LaunchFailureReason.Cancelled)]
    [DataRow(87, LaunchFailureReason.Unknown)]
    public void Classify_KnownWindowsCodes(int code, LaunchFailureReason expected)
    {
        Assert.AreEqual(expected, LaunchFailure.Classify(code));
    }

    [TestMethod]
    public void Classify_NoCode_IsUnknown()
    {
        Assert.AreEqual(LaunchFailureReason.Unknown, LaunchFailure.Classify(null));
    }
}
