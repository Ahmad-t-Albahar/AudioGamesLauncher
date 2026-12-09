using System.Runtime.CompilerServices;
using static HiddenDesktopRunner.NativeMethods;

namespace HiddenDesktopRunner.Tests;

/// <summary>Struct sizes must match the 64-bit Windows SDK, or the native calls read garbage.</summary>
[TestClass]
public class NativeLayoutTests
{
    [TestMethod]
    public void StructSizes_MatchWindowsX64()
    {
        Assert.AreEqual(8, nint.Size, "These sizes are for 64-bit processes.");
        Assert.AreEqual(24, Unsafe.SizeOf<SECURITY_ATTRIBUTES>());
        Assert.AreEqual(104, Unsafe.SizeOf<STARTUPINFOW>());
        Assert.AreEqual(112, Unsafe.SizeOf<STARTUPINFOEXW>());
        Assert.AreEqual(24, Unsafe.SizeOf<PROCESS_INFORMATION>());
        Assert.AreEqual(64, Unsafe.SizeOf<JOBOBJECT_BASIC_LIMIT_INFORMATION>());
        Assert.AreEqual(144, Unsafe.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>());
        Assert.AreEqual(48, Unsafe.SizeOf<JOBOBJECT_BASIC_ACCOUNTING_INFORMATION>());
    }
}
