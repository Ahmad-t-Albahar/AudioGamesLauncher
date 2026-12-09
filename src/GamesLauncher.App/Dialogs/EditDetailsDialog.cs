using System.Globalization;
using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Editing;
using GamesLauncher.Core.Model;

namespace GamesLauncher.App.Dialogs;

/// <summary>
/// Edit details: a game's name, main program, other ways to start, readme, website, notes and older
/// versions. Every field has a label with an access key just before it in tab order, and its own
/// accessible name. All changes go to a copy (<see cref="GameDetailsEditor"/>); OK applies them to
/// the game, Cancel or Escape drops them. OK refuses an empty name or a website that is not a full
/// http or https address: it says so as one message and puts focus on that field. Nothing here
/// changes, moves or deletes any file: "Remove from list" only takes an older version off the list.
/// Enter is OK everywhere, also in Notes (Ctrl+Enter starts a new line there), and Tab always moves on.
/// </summary>
internal sealed class EditDetailsDialog : Form
{
    private const int FieldWidth = 340;

    private readonly TextBox _nameBox = new() { Name = "nameBox", AccessibleName = Strings.NameFieldName, Width = FieldWidth };

    private readonly ComboBox _mainProgramBox = new()
    {
        Name = "mainProgramBox",
        AccessibleName = Strings.MainProgramName,
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = FieldWidth,
    };

    private readonly Button _browseProgramButton = MakeButton("browseProgramButton", Strings.BrowseProgramButton, Strings.BrowseProgramName);

    private readonly ListBox _entriesList = new()
    {
        Name = "entriesList",
        AccessibleName = Strings.OtherWaysName,
        IntegralHeight = false,
        Size = new Size(FieldWidth, 70),
    };

    private readonly Button _addEntryButton = MakeButton("addEntryButton", Strings.AddEntryButton, Strings.AddEntryName);
    private readonly Button _renameEntryButton = MakeButton("renameEntryButton", Strings.RenameEntryButton, Strings.RenameEntryName);
    private readonly Button _removeEntryButton = MakeButton("removeEntryButton", Strings.RemoveEntryButton, Strings.RemoveEntryName);

    private readonly ComboBox _readmeBox = new()
    {
        Name = "readmeBox",
        AccessibleName = Strings.ReadmeName,
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = FieldWidth,
    };

    private readonly Button _browseReadmeButton = MakeButton("browseReadmeButton", Strings.BrowseReadmeButton, Strings.BrowseReadmeName);

    private readonly TextBox _websiteBox = new() { Name = "websiteBox", AccessibleName = Strings.WebsiteName, Width = FieldWidth };

    // Tab moves on and Enter presses OK (AcceptsTab and AcceptsReturn are off); Ctrl+Enter is a new line.
    private readonly TextBox _notesBox = new()
    {
        Name = "notesBox",
        AccessibleName = Strings.NotesName,
        Multiline = true,
        AcceptsReturn = false,
        AcceptsTab = false,
        ScrollBars = ScrollBars.Vertical,
        Size = new Size(FieldWidth, 80),
    };

    private readonly ListBox _olderVersionsList = new()
    {
        Name = "olderVersionsList",
        AccessibleName = Strings.OlderVersionsName,
        IntegralHeight = false,
        Size = new Size(FieldWidth, 60),
    };

    private readonly Button _useVersionButton = MakeButton("useVersionButton", Strings.UseVersionButton, Strings.UseVersionName);
    private readonly Button _removeVersionButton = MakeButton("removeVersionButton", Strings.RemoveVersionButton, Strings.RemoveVersionName);

    private readonly Button _okButton = MakeButton("okButton", Strings.OkButton, Strings.OkButton);
    private readonly Button _cancelButton = MakeButton("cancelButton", Strings.CancelButton, Strings.CancelButton);

    private readonly Game _game;
    private readonly string? _gamesRoot;
    private readonly Announcer _announcer;
    private readonly GameDetailsEditor _editor;

    /// <summary>True while the dialog fills its own combo boxes, so a selection it makes is not taken as the user's choice.</summary>
    private bool _filling;

    public EditDetailsDialog(Game game, string? gamesRoot, Announcer announcer)
    {
        Name = "editDetailsDialog"; // UIA AutomationId: lets tests find this dialog by identity.
        Text = string.Format(CultureInfo.CurrentCulture, Strings.EditDetailsTitle, game.DisplayName);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(8);
        _game = game;
        _gamesRoot = gamesRoot;
        _announcer = announcer;
        _editor = new GameDetailsEditor(game);

        // Still to be confirmed ("please confirm program": several programs found, or none chosen):
        // the preselected program is the launcher's best guess, and the field's name says so. A
        // scanned game with one program is never Confirmed but is no guess, so it is plain "Main
        // program". Fixed for this opening; a game confirmed meanwhile reopens as "Main program".
        _mainProgramBox.AccessibleName = game.NeedsProgramConfirmation ? Strings.MainProgramGuessName : Strings.MainProgramName;

        _nameBox.Text = game.DisplayName;
        _websiteBox.Text = game.Website ?? "";
        _notesBox.Text = game.Notes?.ReplaceLineEndings("\r\n") ?? "";
        FillMainPrograms();
        FillReadmes();
        FillEntries(0);
        FillOlderVersions(0);

        Controls.Add(BuildLayout());

        // Commands that open another dialog are queued, so a UI Automation Invoke returns at once and
        // the dialog then runs from the message loop (a modal loop inside Invoke made UIA calls time out).
        _browseProgramButton.Click += (_, _) => BeginInvoke(BrowseForProgram);
        _browseReadmeButton.Click += (_, _) => BeginInvoke(BrowseForReadme);
        _addEntryButton.Click += (_, _) => BeginInvoke(AddEntry);
        _renameEntryButton.Click += (_, _) => BeginInvoke(RenameEntry);
        _removeEntryButton.Click += (_, _) => RemoveEntry();
        _useVersionButton.Click += (_, _) => UseVersion();
        _removeVersionButton.Click += (_, _) => RemoveVersion();
        _mainProgramBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling && _mainProgramBox.SelectedItem is string program)
            {
                _editor.ChooseMainProgram(program);
            }
        };
        _readmeBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling && _readmeBox.SelectedItem is string readme)
            {
                _editor.ChooseReadme(readme);
            }
        };
        _okButton.Click += (_, _) => TryAccept();
        _cancelButton.DialogResult = DialogResult.Cancel;

        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        ActiveControl = _nameBox;
    }

    private static Button MakeButton(string name, string text, string accessibleName) =>
        new() { Name = name, Text = text, AccessibleName = accessibleName, AutoSize = true };

    /// <summary>
    /// One row per field: its label (column 0), the field (column 1) and the field's buttons (column 2).
    /// Each label comes just before its field in tab order, so the label's access key moves to the
    /// field and UI Automation reports that key for the field.
    /// </summary>
    private TableLayoutPanel BuildLayout()
    {
        var layout = new TableLayoutPanel { Name = "layout", ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, TabIndex = 0 };
        int tab = 0;
        int row = 0;

        void AddRow(string labelName, string labelText, Control field, params Button[] buttons)
        {
            var label = new Label { Name = labelName, Text = labelText, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, TabIndex = tab++ };
            field.TabIndex = tab++;
            layout.Controls.Add(label, 0, row);
            layout.Controls.Add(field, 1, row);
            if (buttons.Length == 1)
            {
                buttons[0].TabIndex = tab++;
                buttons[0].Anchor = AnchorStyles.Left | AnchorStyles.Top;
                layout.Controls.Add(buttons[0], 2, row);
            }
            else if (buttons.Length > 1)
            {
                var panel = new FlowLayoutPanel
                {
                    Name = field.Name + "Buttons",
                    FlowDirection = FlowDirection.TopDown,
                    AutoSize = true,
                    Margin = Padding.Empty,
                    TabIndex = tab++,
                };
                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i].TabIndex = i;
                    panel.Controls.Add(buttons[i]);
                }

                layout.Controls.Add(panel, 2, row);
            }

            row++;
        }

        AddRow("nameLabel", Strings.NameLabel, _nameBox);
        AddRow(
            "mainProgramLabel",
            _game.NeedsProgramConfirmation ? Strings.MainProgramGuessLabel : Strings.MainProgramLabel,
            _mainProgramBox,
            _browseProgramButton);
        AddRow("entriesLabel", Strings.ExtraEntriesLabel, _entriesList, _addEntryButton, _renameEntryButton, _removeEntryButton);
        AddRow("readmeLabel", Strings.ReadmeLabel, _readmeBox, _browseReadmeButton);
        AddRow("websiteLabel", Strings.WebsiteLabel, _websiteBox);
        AddRow("notesLabel", Strings.NotesLabel, _notesBox);
        AddRow("olderVersionsLabel", Strings.OlderVersionsLabel, _olderVersionsList, _useVersionButton, _removeVersionButton);

        var okCancel = new FlowLayoutPanel
        {
            Name = "buttons",
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            TabIndex = tab,
        };
        _okButton.TabIndex = 0;
        _cancelButton.TabIndex = 1;
        okCancel.Controls.Add(_okButton);
        okCancel.Controls.Add(_cancelButton);
        layout.Controls.Add(okCancel, 0, row);
        layout.SetColumnSpan(okCancel, 3);
        return layout;
    }

    /// <summary>The folder the edited game now uses, as a full path, or null when it cannot be found.</summary>
    private string? GameFolder => GameFolders.Resolve(_editor.Draft.FolderPath, _gamesRoot);

    private void FillMainPrograms() =>
        FillCombo(_mainProgramBox, _editor.MainProgramChoices, _editor.MainProgram);

    private void FillReadmes() =>
        FillCombo(_readmeBox, _editor.DocumentChoices, _editor.Draft.ReadmeRelativePath);

    /// <summary>Refills a combo box with these paths and selects the current one (nothing when there is none).</summary>
    private void FillCombo(ComboBox box, IReadOnlyList<string> items, string? selected)
    {
        _filling = true;
        try
        {
            box.BeginUpdate();
            box.Items.Clear();
            foreach (string item in items)
            {
                box.Items.Add(item);
            }

            box.EndUpdate();
            box.SelectedIndex = selected is null
                ? -1
                : items.ToList().FindIndex(i => string.Equals(i, selected, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _filling = false;
        }
    }

    /// <summary>
    /// Refills the other ways to start, selecting the row at <paramref name="select"/> (kept in range).
    /// An empty list shows one "None" row, selected, since NVDA reads nothing for a focused list
    /// without a selected item. Rename and Remove stay available (commands are never disabled) and
    /// explain themselves on that row.
    /// </summary>
    private void FillEntries(int select)
    {
        IReadOnlyList<LaunchEntry> entries = _editor.ExtraEntries;
        FillList(_entriesList, entries.Select(e => (object)new Row(e.Name, e)).ToList(), select);
    }

    /// <summary>Refills the older versions, like <see cref="FillEntries"/>.</summary>
    private void FillOlderVersions(int select)
    {
        List<OlderVersion> older = _editor.Draft.OlderVersions;
        FillList(_olderVersionsList, older.Select(o => (object)new Row(OlderVersionText(o), o)).ToList(), select);
    }

    private static string OlderVersionText(OlderVersion older) =>
        string.IsNullOrEmpty(older.Version)
            ? older.FolderPath
            : string.Format(CultureInfo.CurrentCulture, Strings.OlderVersionRow, older.FolderPath, older.Version);

    private static void FillList(ListBox list, List<object> rows, int select)
    {
        list.BeginUpdate();
        try
        {
            list.Items.Clear();
            if (rows.Count == 0)
            {
                list.Items.Add(new Row(Strings.NoneRow, null));
            }
            else
            {
                list.Items.AddRange(rows.ToArray());
            }

            list.SelectedIndex = Math.Clamp(select, 0, list.Items.Count - 1);
        }
        finally
        {
            list.EndUpdate();
        }
    }

    private void BrowseForProgram()
    {
        string? chosen = GameFilePicker.Choose(
            this, GameFolder, Strings.ProgramFileFilter, Strings.ChooseProgramTitle, programOnly: true, out string? problem);
        if (chosen is null)
        {
            BackToBrowse(_browseProgramButton, problem);
            return;
        }

        _editor.ChooseMainProgram(chosen);
        FillMainPrograms();
        _mainProgramBox.Focus();
    }

    private void BrowseForReadme()
    {
        string? chosen = GameFilePicker.Choose(
            this, GameFolder, Strings.DocumentFileFilter, Strings.ChooseReadmeTitle, programOnly: false, out string? problem);
        if (chosen is null)
        {
            BackToBrowse(_browseReadmeButton, problem);
            return;
        }

        _editor.ChooseReadme(chosen);
        FillReadmes();
        _readmeBox.Focus();
    }

    /// <summary>After a cancelled or refused Browse: focus goes back to the button; a refusal is said last.</summary>
    private void BackToBrowse(Button browseButton, string? problem)
    {
        if (problem is null)
        {
            browseButton.Focus();
        }
        else
        {
            FieldError.Show(this, browseButton, problem, _announcer);
        }
    }

    /// <summary>Add: asks for the new way to start in a second dialog, then selects it in the list.</summary>
    private void AddEntry()
    {
        if (!_editor.HasMainProgram)
        {
            FieldError.Show(this, _mainProgramBox, Strings.ChooseMainProgramFirst, _announcer);
            return;
        }

        LaunchEntry? added;
        using (var dialog = LaunchEntryDialog.ForAdding(_editor.Draft.DisplayName, _editor.MainProgramChoices, GameFolder, _announcer))
        {
            dialog.ShowDialog(this);
            added = dialog.Result;
        }

        if (added is null)
        {
            _addEntryButton.Focus();
            return;
        }

        _editor.AddEntry(added);
        FillEntries(_editor.ExtraEntries.Count - 1);
        _entriesList.Focus();
    }

    private void RenameEntry()
    {
        int index = _entriesList.SelectedIndex;
        if (_entriesList.SelectedItem is not Row { Value: LaunchEntry entry })
        {
            FieldError.Show(this, _renameEntryButton, Strings.NoOtherWaysInDialog, _announcer);
            return;
        }

        LaunchEntry? renamed;
        using (var dialog = LaunchEntryDialog.ForRenaming(entry, _announcer))
        {
            dialog.ShowDialog(this);
            renamed = dialog.Result;
        }

        if (renamed is not null)
        {
            _editor.RenameEntry(index, renamed.Name);
            FillEntries(index);
        }

        _entriesList.Focus();
    }

    private void RemoveEntry()
    {
        int index = _entriesList.SelectedIndex;
        if (_entriesList.SelectedItem is not Row { Value: LaunchEntry entry })
        {
            FieldError.Show(this, _removeEntryButton, Strings.NoOtherWaysInDialog, _announcer);
            return;
        }

        _editor.RemoveEntry(index);
        FillEntries(index); // Remove stays available, so focus stays where it is.
        _announcer.Info(string.Format(CultureInfo.CurrentCulture, Strings.EntryRemoved, entry.Name));
    }

    /// <summary>
    /// Use this version: reads the older folder's programs and documents (reading only), switches the
    /// copy to it, and keeps the current folder as an older version. Says which folder is now used.
    /// </summary>
    private void UseVersion()
    {
        if (_olderVersionsList.SelectedItem is not Row { Value: OlderVersion older })
        {
            FieldError.Show(this, _useVersionButton, Strings.NoOlderVersions, _announcer);
            return;
        }

        string unreadable = string.Format(CultureInfo.CurrentCulture, Strings.VersionFolderUnreadable, older.FolderPath);
        if (GameFolders.Resolve(older.FolderPath, _gamesRoot) is not { } folder)
        {
            // A relative folder with no games folder cannot be found.
            FieldError.Show(this, _useVersionButton, unreadable, _announcer);
            return;
        }

        IReadOnlyList<string> programs;
        IReadOnlyList<string> documents;
        try
        {
            programs = ExeDetector.Detect(folder).Ranked.Select(c => c.RelativePath).ToList();
            documents = DocumentDetector.Detect(folder, CultureInfo.CurrentUICulture);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException)
        {
            FieldError.Show(this, _useVersionButton, unreadable, _announcer);
            return;
        }

        _editor.UseOlderVersion(older, programs, documents);
        FillMainPrograms();
        FillReadmes();
        FillOlderVersions(_olderVersionsList.SelectedIndex);
        _announcer.Info(string.Format(CultureInfo.CurrentCulture, Strings.UsingVersion, older.FolderPath));
    }

    /// <summary>Remove from list: takes the older version off the list for good. Its files are not touched.</summary>
    private void RemoveVersion()
    {
        int index = _olderVersionsList.SelectedIndex;
        if (_olderVersionsList.SelectedItem is not Row { Value: OlderVersion older })
        {
            FieldError.Show(this, _removeVersionButton, Strings.NoOlderVersions, _announcer);
            return;
        }

        _editor.RemoveOlderVersion(older);
        FillOlderVersions(index); // Remove from list stays available, so focus stays where it is.
        _announcer.Info(string.Format(CultureInfo.CurrentCulture, Strings.VersionRemoved, older.FolderPath));
    }

    /// <summary>OK: checks the name and website, applies the copy to the game, and closes.</summary>
    private void TryAccept()
    {
        string name = _nameBox.Text.Trim();
        if (name.Length == 0)
        {
            Refuse(Strings.NameRequired, _nameBox);
            return;
        }

        if (!DetailsRules.TryNormalizeWebsite(_websiteBox.Text, out string? website))
        {
            Refuse(Strings.WebsiteInvalid, _websiteBox);
            return;
        }

        _editor.Draft.DisplayName = name;
        _editor.Draft.Website = website;
        _editor.Draft.Notes = string.IsNullOrWhiteSpace(_notesBox.Text) ? null : _notesBox.Text;
        _editor.ApplyTo(_game, _gamesRoot, Directory.Exists);
        DialogResult = DialogResult.OK;
    }

    /// <summary>Keeps the dialog open: focus on the field to correct (its text selected), and one spoken message.</summary>
    private void Refuse(string message, TextBox field) => FieldError.Show(this, field, message, _announcer);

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

    /// <summary>A list row: its text (what UI Automation names the item) and what it stands for (null for "None").</summary>
    private sealed class Row(string text, object? value)
    {
        public object? Value { get; } = value;

        public override string ToString() => text;
    }
}
