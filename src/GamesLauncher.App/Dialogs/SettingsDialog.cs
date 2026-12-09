using GamesLauncher.Core.Model;

namespace GamesLauncher.App.Dialogs;

/// <summary>
/// The launcher's settings: two check boxes, then OK and Cancel. Enter is OK and Escape is Cancel.
/// Edits a copy; <see cref="Result"/> holds the chosen settings after OK.
/// </summary>
internal sealed class SettingsDialog : Form
{
    private readonly CheckBox _scanOnOpenBox = new()
    {
        Name = "scanOnOpenBox",
        Text = Strings.ScanOnOpenOption,
        AccessibleName = Strings.ScanOnOpenName,
        AutoSize = true,
        TabIndex = 0,
    };

    private readonly CheckBox _minimizeAfterLaunchBox = new()
    {
        Name = "minimizeAfterLaunchBox",
        Text = Strings.MinimizeAfterLaunchOption,
        AccessibleName = Strings.MinimizeAfterLaunchName,
        AutoSize = true,
        TabIndex = 1,
    };

    private readonly Button _okButton = new()
    {
        Name = "okButton",
        Text = Strings.OkButton,
        AccessibleName = Strings.OkButton,
        DialogResult = DialogResult.OK,
        AutoSize = true,
        TabIndex = 0,
    };

    private readonly Button _cancelButton = new()
    {
        Name = "cancelButton",
        Text = Strings.CancelButton,
        AccessibleName = Strings.CancelButton,
        DialogResult = DialogResult.Cancel,
        AutoSize = true,
        TabIndex = 1,
    };

    public SettingsDialog(Settings current)
    {
        Name = "settingsDialog"; // UIA AutomationId: lets tests find this dialog by identity.
        Text = Strings.SettingsTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(8);

        _scanOnOpenBox.Checked = current.ScanOnOpen;
        _minimizeAfterLaunchBox.Checked = current.MinimizeAfterLaunch;

        var buttons = new FlowLayoutPanel
        {
            Name = "buttons",
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            TabIndex = 2,
        };
        buttons.Controls.Add(_okButton);
        buttons.Controls.Add(_cancelButton);

        var layout = new TableLayoutPanel
        {
            Name = "layout",
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            Dock = DockStyle.Fill,
            TabIndex = 0,
        };
        layout.Controls.Add(_scanOnOpenBox, 0, 0);
        layout.Controls.Add(_minimizeAfterLaunchBox, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);

        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        ActiveControl = _scanOnOpenBox;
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

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"{Name} shown; {TestKeyLog.KeyState()}");
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"{Name} closed: {DialogResult}");
        }

        base.OnFormClosed(e);
    }

    /// <summary>The settings as the dialog shows them (meaningful after OK).</summary>
    public Settings Result => new()
    {
        ScanOnOpen = _scanOnOpenBox.Checked,
        MinimizeAfterLaunch = _minimizeAfterLaunchBox.Checked,
    };
}
