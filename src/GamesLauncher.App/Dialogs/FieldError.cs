namespace GamesLauncher.App.Dialogs;

/// <summary>
/// A dialog refusing what the user entered: focus goes to the field to correct (its text selected),
/// then one plain message is spoken. The dialog stays open and active.
///
/// The focus move and the message are queued with BeginInvoke, so they run after the OK click has
/// fully finished. Observed in a hidden-desktop run (EditDetailsTests.InvalidWebsite): with OK
/// invoked through UI Automation, Focus() called inside the click left Windows focus elsewhere in
/// the dialog, while the same Focus() from a queued call (after Add, after every menu command)
/// worked every time. The field is also focused at once, for a click from the keyboard or mouse.
/// </summary>
internal static class FieldError
{
    public static void Show(Form dialog, Control field, string message, Announcer announcer)
    {
        FocusField(field);
        dialog.BeginInvoke(() =>
        {
            if (dialog.IsDisposed || !dialog.Visible)
            {
                return;
            }

            string before = TestKeyLog.Enabled ? TestKeyLog.FocusDescription() : "";
            FocusField(field);
            if (TestKeyLog.Enabled)
            {
                TestKeyLog.Write(
                    $"{dialog.Name}: refused, focus to {field.Name}; focus before the queued move: {before}, " +
                    $"after: {TestKeyLog.FocusDescription()}; active form {Form.ActiveForm?.Name ?? "none"}");
            }

            // Last, so the message is what the screen reader is left with after the focus change.
            announcer.Error(message);
        });
    }

    private static void FocusField(Control field)
    {
        if (!field.Focused)
        {
            field.Focus();
        }

        if (field is TextBoxBase text)
        {
            text.SelectAll();
        }
    }
}
