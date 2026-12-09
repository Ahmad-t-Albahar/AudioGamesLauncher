using System.Windows.Forms.Automation;

namespace GamesLauncher.App;

/// <summary>
/// Tells the user about results: always in the status bar (readable later with NVDA+End),
/// and for Info and Error also as a UI Automation notification, which the screen reader
/// speaks without moving focus. Send one combined message per event: NVDA speaks only the
/// latest of several quick notifications.
/// </summary>
internal sealed class Announcer
{
    private readonly Form _owner;
    private readonly ToolStripStatusLabel _status;
    private readonly bool _useNotifications;

    public Announcer(Form owner, ToolStripStatusLabel status, bool useNotifications)
    {
        _owner = owner;
        _status = status;
        _useNotifications = useNotifications;
    }

    /// <summary>
    /// The last message of any kind (status bar only, spoken, or error), or null before the first.
    /// NVDA cannot find the status bar (owner's check 02), so Repeat last message speaks this.
    /// </summary>
    public string? LastMessage { get; private set; }

    /// <summary>Status bar only: for results the user can read when they want to.</summary>
    public void Status(string message)
    {
        _status.Text = message;
        LastMessage = message;
    }

    /// <summary>
    /// Ctrl+M (repeat last message): speaks the last message again (or says there is none yet) without
    /// changing it or the status bar.
    /// </summary>
    public void Repeat()
    {
        string message = LastMessage ?? Strings.NoMessageYet;
        if (_useNotifications)
        {
            Notify(message);
        }
    }

    /// <summary>Status bar, and spoken when notifications are on.</summary>
    public void Info(string message)
    {
        Status(message);
        if (_useNotifications)
        {
            Notify(message);
        }
    }

    /// <summary>Status bar, and spoken; with notifications off, a message box the user must close.</summary>
    public void Error(string message)
    {
        Status(message);
        if (_useNotifications)
        {
            Notify(message);
        }
        else
        {
            MessageBox.Show(_owner, message, Strings.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Notify(string message)
    {
        // Before the window exists there is no UIA element to raise the notification from.
        if (_owner.IsHandleCreated)
        {
            _owner.AccessibilityObject.RaiseAutomationNotification(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, message);
        }
    }
}
