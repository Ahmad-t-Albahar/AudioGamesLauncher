using System.Globalization;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.App.Dialogs;

/// <summary>
/// Library > Skipped folders: the folders of the games folder that the last scan did not list as
/// games, one row each ("{folder} — {reason}"). The list is the first control, with a row selected
/// and focused; with nothing to show it has one row, "No folders were skipped." or, when every skipped
/// folder has been added as a game, "All skipped folders have been added." "Add anyway..."
/// (also Enter) asks for a program inside the selected folder and closes the dialog with that choice,
/// which the main window adds as a game. Close and Escape close it. Nothing here touches any file.
/// </summary>
internal sealed class SkippedFoldersDialog : Form
{
    private readonly Label _listLabel = new()
    {
        Name = "skippedListLabel",
        Text = Strings.SkippedListLabel,
        AutoSize = true,
        TabIndex = 0,
    };

    private readonly ListBox _skippedList = new()
    {
        Name = "skippedList",
        AccessibleName = Strings.SkippedListName,
        IntegralHeight = false,
        Size = new Size(460, 180),
        TabIndex = 1,
    };

    private readonly Button _addAnywayButton = new()
    {
        Name = "addAnywayButton",
        Text = Strings.AddAnywayButton,
        AccessibleName = Strings.AddAnywayName,
        AutoSize = true,
        TabIndex = 0,
    };

    private readonly Button _closeButton = new()
    {
        Name = "closeButton",
        Text = Strings.CloseButton,
        AccessibleName = Strings.CloseName,
        DialogResult = DialogResult.Cancel,
        AutoSize = true,
        TabIndex = 1,
    };

    private readonly string? _gamesRoot;
    private readonly Announcer _announcer;
    private readonly bool _allAdded;

    /// <param name="skipped">The skipped folders to list (those not already in the games list).</param>
    /// <param name="allAdded">True when the scan skipped folders but every one is now in the games list.</param>
    /// <param name="gamesRoot">The games folder the skipped folders are in.</param>
    public SkippedFoldersDialog(IReadOnlyList<SkippedFolder> skipped, bool allAdded, string? gamesRoot, Announcer announcer)
    {
        Name = "skippedFoldersDialog"; // UIA AutomationId: lets tests find this dialog by identity.
        Text = Strings.SkippedFoldersTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(8);
        _gamesRoot = gamesRoot;
        _announcer = announcer;
        _allAdded = allAdded;

        _skippedList.BeginUpdate();
        if (skipped.Count == 0)
        {
            _skippedList.Items.Add(new Row(allAdded ? Strings.AllSkippedAdded : Strings.NoFoldersSkipped, null));
        }
        else
        {
            foreach (SkippedFolder folder in skipped)
            {
                _skippedList.Items.Add(new Row(RowText(folder), folder));
            }
        }

        _skippedList.EndUpdate();

        // NVDA reads nothing for a focused list without a selected item.
        _skippedList.SelectedIndex = 0;

        var buttons = new FlowLayoutPanel
        {
            Name = "buttons",
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            TabIndex = 2,
        };
        buttons.Controls.Add(_addAnywayButton);
        buttons.Controls.Add(_closeButton);

        var layout = new TableLayoutPanel
        {
            Name = "layout",
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            Dock = DockStyle.Fill,
            TabIndex = 0,
        };
        layout.Controls.Add(_listLabel, 0, 0);
        layout.Controls.Add(_skippedList, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);

        // Queued, so a UI Automation Invoke returns at once and the Open dialog then runs from the
        // message loop (a modal loop inside Invoke made UIA calls time out).
        _addAnywayButton.Click += (_, _) => BeginInvoke(AddAnyway);

        // The list does not take Enter or Escape for itself, so these reach the buttons.
        AcceptButton = _addAnywayButton;
        CancelButton = _closeButton;
        ActiveControl = _skippedList;
    }

    /// <summary>After "Add anyway": the skipped folder (full path) and the program chosen in it (full path); otherwise null.</summary>
    public (string Folder, string Program)? Chosen { get; private set; }

    private static string RowText(SkippedFolder folder) =>
        string.Format(CultureInfo.CurrentCulture, Strings.SkippedRow, folder.FolderName, ReasonText(folder.Reason));

    /// <summary>
    /// The reason in the user's words. The scanner's reasons are fixed texts of its own, never shown
    /// as they are; one the launcher has no words for gets a plain general reason.
    /// </summary>
    private static string ReasonText(string reason) => reason switch
    {
        FolderScanner.ReasonNoProgram => Strings.SkippedNoProgram,
        FolderScanner.ReasonUnreadable => Strings.SkippedUnreadable,
        _ => Strings.SkippedOtherReason,
    };

    /// <summary>
    /// Add anyway: asks for a program inside the selected folder. A choice outside it, or not a
    /// program, is refused with one plain message and the dialog stays open. A good choice closes the
    /// dialog with it. On the "No folders were skipped." row it only says why nothing happens.
    /// </summary>
    private void AddAnyway()
    {
        if (_skippedList.SelectedItem is not Row { Folder: { } skipped })
        {
            FieldError.Show(this, _skippedList, _allAdded ? Strings.NoFolderSelectedAllAdded : Strings.NoFolderSelected, _announcer);
            return;
        }

        string? folder = GameFolders.Resolve(skipped.FolderName, _gamesRoot);
        if (folder is null || !Directory.Exists(folder))
        {
            FieldError.Show(this, _addAnywayButton, Format(Strings.SkippedFolderNotFound, skipped.FolderName), _announcer);
            return;
        }

        string? program = GameFilePicker.ChooseProgram(this, folder, Format(Strings.ChooseSkippedProgramTitle, skipped.FolderName));
        if (program is null)
        {
            // Both steps, as after any dialog: ActiveControl alone may leave Windows focus elsewhere.
            ActiveControl = _addAnywayButton;
            _addAnywayButton.Focus();
            return;
        }

        // Compared by FolderPaths: the games folder may be stored in short (8.3) names, while the
        // Open dialog gives long ones. Known edge case: Canonical resolves links, so a program that is
        // a file symbolic link inside the folder but pointing outside it resolves to its target and is
        // refused as "not in the folder". Accepted: rare for games, and the user can choose the target.
        if (!FolderPaths.IsSameOrInside(program, folder))
        {
            FieldError.Show(this, _addAnywayButton, Format(Strings.NotInSkippedFolder, skipped.FolderName), _announcer);
            return;
        }

        if (!GameFilePicker.IsProgram(program))
        {
            FieldError.Show(this, _addAnywayButton, Strings.NotAProgram, _announcer);
            return;
        }

        Chosen = (folder, program);
        DialogResult = DialogResult.OK;
    }

    private static string Format(string format, string value) => string.Format(CultureInfo.CurrentCulture, format, value);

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

    /// <summary>A list row: its text (what UI Automation names the item) and its folder (null for the placeholder row).</summary>
    private sealed class Row(string text, SkippedFolder? folder)
    {
        public SkippedFolder? Folder { get; } = folder;

        public override string ToString() => text;
    }
}
