namespace GamesLauncher.App.Dialogs;

/// <summary>
/// Help > Keyboard shortcuts: every key of the launcher in a read-only multi-line text box, which a
/// screen reader user reads line by line with the arrow keys, then a Close button. Focus starts at
/// the top of the text; Enter and Escape close the dialog.
/// </summary>
internal sealed class ShortcutsDialog : Form
{
    private readonly Label _label = new()
    {
        Name = "shortcutsLabel",
        Text = Strings.ShortcutsLabel,
        AutoSize = true,
        TabIndex = 0,
    };

    private readonly TextBox _text = new()
    {
        Name = "shortcutsText",
        AccessibleName = Strings.ShortcutsBoxName,
        Multiline = true,
        ReadOnly = true,
        AcceptsReturn = false,
        AcceptsTab = false,
        WordWrap = true,
        ScrollBars = ScrollBars.Vertical,
        Size = new Size(520, 360),
        TabIndex = 1,
        Text = Strings.ShortcutsText,
    };

    private readonly Button _closeButton = new()
    {
        Name = "closeButton",
        Text = Strings.CloseButton,
        AccessibleName = Strings.CloseName,
        DialogResult = DialogResult.Cancel,
        AutoSize = true,
        Anchor = AnchorStyles.Right,
        TabIndex = 2,
    };

    public ShortcutsDialog()
    {
        Name = "shortcutsDialog"; // UIA AutomationId: lets tests find this dialog by identity.
        Text = Strings.ShortcutsTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(8);

        var layout = new TableLayoutPanel
        {
            Name = "layout",
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            Dock = DockStyle.Fill,
            TabIndex = 0,
        };
        layout.Controls.Add(_label, 0, 0);
        layout.Controls.Add(_text, 0, 1);
        layout.Controls.Add(_closeButton, 0, 2);
        Controls.Add(layout);

        // A read-only box with AcceptsReturn off passes Enter on to the form, so both keys close.
        AcceptButton = _closeButton;
        CancelButton = _closeButton;
        ActiveControl = _text;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // A text box that gets focus when its form opens selects all of its text; the user should
        // start reading at the first line instead, with nothing selected.
        _text.Select(0, 0);
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"{Name} shown; {TestKeyLog.KeyState()}");
        }
    }

    /// <summary>Only adds the test-only key log lines (see <see cref="TestKeyLog"/>); handling is unchanged.</summary>
    protected override bool ProcessDialogKey(Keys keyData)
    {
        bool handled = base.ProcessDialogKey(keyData);
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"{Name}.ProcessDialogKey keyData={keyData} -> handled={handled}");
        }

        return handled;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"{Name} closed: {DialogResult}");
        }

        base.OnFormClosed(e);
    }
}
