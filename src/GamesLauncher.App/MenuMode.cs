using System.Reflection;

namespace GamesLauncher.App;

/// <summary>
/// WinForms' ToolStrip "menu mode" (the internal ToolStripManager.ModalMenuFilter). While it is on,
/// every key the app takes is sent to the menu bar instead of the focused control.
///
/// Observed in a hidden-desktop run (EditDetailsTests.Cancel_DiscardsChanges, key logs): after a
/// menu was opened through UI Automation (ExpandCollapse) and an item invoked (Invoke) that opened a
/// dialog, menu mode was suspended while the dialog ran and came back on when it closed. Focus was
/// on the games list, but a posted F2 went to the menu bar, so the list never saw it. The menu
/// closed normally; only the filter's state was left behind.
///
/// WinForms has no public way to end menu mode, so <see cref="Leave"/> calls the filter's own
/// ExitMenuMode by reflection (present in WinForms 10.0, checked with an in-process probe that
/// opened no window). The members are looked up on first use, inside a try/catch, and nothing here
/// runs in a static initializer: if a future WinForms renames, removes or changes them, IsOn is
/// false and Leave does nothing, as before this fix; it never throws.
/// </summary>
internal static class MenuMode
{
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private static readonly Lazy<(PropertyInfo? InMenuMode, MethodInfo? ExitMenuMode)> s_members = new(FindMembers);

    /// <summary>True while WinForms' menu mode is on (false when it cannot be read).</summary>
    public static bool IsOn => Read() == true;

    /// <summary>
    /// Ends menu mode if it is on. Call only when no menu is open (after a command has run), so a
    /// menu the user is in is never closed under them.
    /// </summary>
    public static void Leave()
    {
        bool? before = Read();
        if (before != true)
        {
            return;
        }

        try
        {
            s_members.Value.ExitMenuMode?.Invoke(null, null);
        }
        catch (Exception ex) when (IsReflectionFailure(ex))
        {
            // Leave it as it was; keys may then go to the menu bar, as before this fix.
        }

        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"menu mode was left on after a command: ExitMenuMode {(s_members.Value.ExitMenuMode is null ? "not found" : "called")}; now {(IsOn ? "ON" : "off")}");
        }
    }

    private static bool? Read()
    {
        try
        {
            return s_members.Value.InMenuMode?.GetValue(null) as bool?;
        }
        catch (Exception ex) when (IsReflectionFailure(ex))
        {
            return null;
        }
    }

    private static (PropertyInfo?, MethodInfo?) FindMembers()
    {
        try
        {
            Type? filter = typeof(ToolStripManager).GetNestedType("ModalMenuFilter", BindingFlags.NonPublic | BindingFlags.Public);
            PropertyInfo? inMenuMode = filter?.GetProperty("InMenuMode", StaticMembers);
            MethodInfo? exitMenuMode = filter?.GetMethod("ExitMenuMode", StaticMembers, Type.EmptyTypes);

            // Only a readable bool property is of use; anything else means WinForms changed.
            return inMenuMode is { CanRead: true } && inMenuMode.PropertyType == typeof(bool) && inMenuMode.GetIndexParameters().Length == 0
                ? (inMenuMode, exitMenuMode)
                : (null, null);
        }
        catch (Exception ex) when (IsReflectionFailure(ex))
        {
            return (null, null);
        }
    }

    /// <summary>Any failure to find or call the internal members; they then count as missing.</summary>
    private static bool IsReflectionFailure(Exception ex) =>
        ex is TargetInvocationException or MemberAccessException or InvalidOperationException or AmbiguousMatchException
            or TypeLoadException or ArgumentException or NotSupportedException or System.Security.SecurityException
            or TargetParameterCountException or TargetException;
}
