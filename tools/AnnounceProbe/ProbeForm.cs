using System.Windows.Forms.Automation;

namespace AnnounceProbe;

/// <summary>
/// Spike: raises UI Automation notifications from the form while focus stays on a button,
/// so an automated test and the owner's NVDA check can confirm they are announced.
/// </summary>
internal sealed class ProbeForm : Form
{
    private readonly ListBox _items = new()
    {
        AccessibleName = "Probe items",
        Location = new Point(12, 12),
        Size = new Size(260, 80),
        TabIndex = 0,
    };

    private readonly Button _sayButton = new()
    {
        Text = "&Say something",
        AccessibleName = "Say something",
        Location = new Point(12, 100),
        AutoSize = true,
        TabIndex = 1,
    };

    private readonly Button _politeButton = new()
    {
        Text = "&Polite message",
        AccessibleName = "Polite message",
        Location = new Point(140, 100),
        AutoSize = true,
        TabIndex = 2,
    };

    private int _sayCount;
    private int _politeCount;

    public ProbeForm()
    {
        Text = "Announce Probe";
        ClientSize = new Size(284, 140);
        StartPosition = FormStartPosition.CenterScreen;

        _items.Items.AddRange(["One", "Two", "Three"]);
        // A ListBox with no selection gives NVDA nothing to read when it gets focus.
        _items.SelectedIndex = 0;
        _sayButton.Click += (_, _) => Notify(
            AutomationNotificationProcessing.ImportantMostRecent, $"Probe message {++_sayCount}");
        _politeButton.Click += (_, _) => Notify(
            AutomationNotificationProcessing.All, $"Polite message {++_politeCount}");

        Controls.AddRange([_items, _sayButton, _politeButton]);
    }

    private void Notify(AutomationNotificationProcessing processing, string message) =>
        AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.Other, processing, message);

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new ProbeForm());
    }
}
