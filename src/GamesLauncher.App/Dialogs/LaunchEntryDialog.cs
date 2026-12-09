using System.Globalization;
using GamesLauncher.Core.Model;

namespace GamesLauncher.App.Dialogs;

/// <summary>
/// Adds another way to start a game (a name, a program in the game's folder, optional arguments and
/// an optional working folder), or, in rename mode, only renames one. Each field has a label with an
/// access key just before it. Enter is OK and Escape is Cancel. OK checks that the name and the
/// program are given; if not, it says what is missing as one message and puts focus on that field.
/// </summary>
internal sealed class LaunchEntryDialog : Form
{
    private readonly Label _nameLabel = new() { Name = "entryNameLabel", Text = Strings.EntryNameLabel, AutoSize = true, Anchor = AnchorStyles.Left };

    private readonly TextBox _nameBox = new()
    {
        Name = "entryNameBox",
        AccessibleName = Strings.EntryNameName,
        Width = 320,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
    };

    private readonly Label _programLabel = new() { Name = "entryProgramLabel", Text = Strings.EntryProgramLabel, AutoSize = true, Anchor = AnchorStyles.Left };

    private readonly ComboBox _programBox = new()
    {
        Name = "entryProgramBox",
        AccessibleName = Strings.EntryProgramName,
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 320,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
    };

    private readonly Button _browseButton = new()
    {
        Name = "entryBrowseButton",
        Text = Strings.BrowseButton,
        AccessibleName = Strings.BrowseName,
        AutoSize = true,
    };

    private readonly Label _argumentsLabel = new() { Name = "argumentsLabel", Text = Strings.ArgumentsLabel, AutoSize = true, Anchor = AnchorStyles.Left };

    private readonly TextBox _argumentsBox = new()
    {
        Name = "argumentsBox",
        AccessibleName = Strings.ArgumentsName,
        Width = 320,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
    };

    private readonly Label _workingFolderLabel = new() { Name = "workingFolderLabel", Text = Strings.WorkingFolderLabel, AutoSize = true, Anchor = AnchorStyles.Left };

    private readonly TextBox _workingFolderBox = new()
    {
        Name = "workingFolderBox",
        AccessibleName = Strings.WorkingFolderName,
        Width = 320,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
    };

    private readonly Button _okButton = new() { Name = "okButton", Text = Strings.OkButton, AccessibleName = Strings.OkButton, AutoSize = true, TabIndex = 0 };

    private readonly Button _cancelButton = new()
    {
        Name = "cancelButton",
        Text = Strings.CancelButton,
        AccessibleName = Strings.CancelButton,
        DialogResult = DialogResult.Cancel,
        AutoSize = true,
        TabIndex = 1,
    };

    private readonly LaunchEntry? _existing;
    private readonly bool _renameOnly;
    private readonly string? _gameFolder;
    private readonly Announcer _announcer;

    /// <summary>Add mode: every field, the program chosen from <paramref name="programs"/> or by Browse.</summary>
    public static LaunchEntryDialog ForAdding(string gameName, IReadOnlyList<string> programs, string? gameFolder, Announcer announcer) =>
        new(string.Format(CultureInfo.CurrentCulture, Strings.AddEntryTitle, gameName), null, programs, gameFolder, announcer);

    /// <summary>Rename mode: only the name field, filled with the current name.</summary>
    public static LaunchEntryDialog ForRenaming(LaunchEntry entry, Announcer announcer) =>
        new(string.Format(CultureInfo.CurrentCulture, Strings.RenameEntryTitle, entry.Name), entry, [], null, announcer);

    private LaunchEntryDialog(string title, LaunchEntry? existing, IReadOnlyList<string> programs, string? gameFolder, Announcer announcer)
    {
        Name = "launchEntryDialog"; // UIA AutomationId: lets tests find this dialog by identity.
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(8);
        _existing = existing;
        _renameOnly = existing is not null;
        _gameFolder = gameFolder;
        _announcer = announcer;

        foreach (string program in programs)
        {
            _programBox.Items.Add(program);
        }

        _nameBox.Text = existing?.Name ?? "";

        var buttons = new FlowLayoutPanel { Name = "buttons", FlowDirection = FlowDirection.LeftToRight, AutoSize = true, Anchor = AnchorStyles.Right };
        buttons.Controls.Add(_okButton);
        buttons.Controls.Add(_cancelButton);

        var layout = new TableLayoutPanel { Name = "layout", ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill, TabIndex = 0 };
        int tab = 0;
        int row = 0;
        void AddRow(Label label, Control field, Control? extra)
        {
            label.TabIndex = tab++;
            field.TabIndex = tab++;
            layout.Controls.Add(label, 0, row);
            layout.Controls.Add(field, 1, row);
            if (extra is null)
            {
                layout.SetColumnSpan(field, 2);
            }
            else
            {
                extra.TabIndex = tab++;
                layout.Controls.Add(extra, 2, row);
            }

            row++;
        }

        // Rename mode shows only the name: the program and its options stay as they are, and their
        // unused controls are released at once.
        AddRow(_nameLabel, _nameBox, null);
        Control[] entryFields = [_programLabel, _programBox, _browseButton, _argumentsLabel, _argumentsBox, _workingFolderLabel, _workingFolderBox];
        if (_renameOnly)
        {
            foreach (Control unused in entryFields)
            {
                unused.Dispose();
            }
        }
        else
        {
            AddRow(_programLabel, _programBox, _browseButton);
            AddRow(_argumentsLabel, _argumentsBox, null);
            AddRow(_workingFolderLabel, _workingFolderBox, null);
        }

        buttons.TabIndex = tab;
        layout.Controls.Add(buttons, 0, row);
        layout.SetColumnSpan(buttons, 3);
        Controls.Add(layout);

        // Queued, so a UI Automation Invoke on Browse returns before the Open dialog runs.
        _browseButton.Click += (_, _) => BeginInvoke(BrowseForProgram);
        _okButton.Click += (_, _) => TryAccept();
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        ActiveControl = _nameBox;
    }

    /// <summary>The new or renamed way to start, after OK; otherwise null.</summary>
    public LaunchEntry? Result { get; private set; }

    private void BrowseForProgram()
    {
        string? chosen = GameFilePicker.Choose(
            this, _gameFolder, Strings.ProgramFileFilter, Strings.ChooseProgramTitle, programOnly: true, out string? problem);
        if (chosen is not null)
        {
            int index = _programBox.Items.Cast<string>().ToList()
                .FindIndex(p => string.Equals(p, chosen, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                index = _programBox.Items.Add(chosen);
            }

            _programBox.SelectedIndex = index;
            _programBox.Focus();
        }
        else if (problem is not null)
        {
            Refuse(problem, _browseButton); // Focus moves first; the error is said last.
        }
        else
        {
            _browseButton.Focus();
        }
    }

    /// <summary>OK: checks the fields; closes only when they are complete.</summary>
    private void TryAccept()
    {
        string name = _nameBox.Text.Trim();
        if (name.Length == 0)
        {
            Refuse(Strings.EntryNameRequired, _nameBox);
            return;
        }

        if (_existing is not null)
        {
            Result = _existing with { Name = name };
        }
        else if (_programBox.SelectedItem is not string program)
        {
            Refuse(Strings.EntryProgramRequired, _programBox);
            return;
        }
        else
        {
            Result = new LaunchEntry(name, program, Optional(_argumentsBox.Text), Optional(_workingFolderBox.Text));
        }

        DialogResult = DialogResult.OK;
    }

    private void Refuse(string message, Control field) => FieldError.Show(this, field, message, _announcer);

    private static string? Optional(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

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
}
