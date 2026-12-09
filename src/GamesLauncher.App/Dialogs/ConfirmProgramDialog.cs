using System.Globalization;
using GamesLauncher.Core.Model;

namespace GamesLauncher.App.Dialogs;

/// <summary>
/// Asks which of a game's programs starts it. The list of the game's candidate programs (best
/// guess first) is the first control, with the best guess selected and focused, so NVDA reads the
/// dialog's title and then the selected program. Enter is OK and Escape is Cancel.
/// </summary>
internal sealed class ConfirmProgramDialog : Form
{
    private readonly Label _programsLabel = new()
    {
        Name = "programsLabel",
        Text = Strings.ProgramsLabel,
        AutoSize = true,
        TabIndex = 0,
    };

    private readonly ListBox _programsList = new()
    {
        Name = "programsList",
        AccessibleName = Strings.ProgramsListName,
        IntegralHeight = false,
        Size = new Size(420, 160),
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

    public ConfirmProgramDialog(Game game)
    {
        Name = "confirmProgramDialog"; // UIA AutomationId: lets tests find this dialog by identity.
        Text = string.Format(CultureInfo.CurrentCulture, Strings.ConfirmProgramTitle, game.DisplayName);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(8);

        // CandidateExes is stored ranked, so index 0 is the best guess.
        foreach (string candidate in game.CandidateExes)
        {
            _programsList.Items.Add(candidate);
        }

        // NVDA reads nothing for a focused list without a selected item.
        if (_programsList.Items.Count > 0)
        {
            _programsList.SelectedIndex = 0;
        }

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
        layout.Controls.Add(_programsLabel, 0, 0);
        layout.Controls.Add(_programsList, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);

        // The list does not take Enter or Escape for itself, so these reach the dialog's buttons.
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        ActiveControl = _programsList;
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

    /// <summary>The chosen program's path relative to the game folder, after OK; otherwise null.</summary>
    public string? ChosenRelativePath =>
        DialogResult == DialogResult.OK ? _programsList.SelectedItem as string : null;
}
