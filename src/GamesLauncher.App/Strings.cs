namespace GamesLauncher.App;

/// <summary>Every piece of text the user sees or hears.</summary>
internal static class Strings
{
    public const string AppTitle = "Audio Games Launcher";

    /// <summary>Shown when the launcher is started while it is already running (for the same data folder).</summary>
    public const string AlreadyRunning = "The Audio Games Launcher is already running.";

    /// <summary>Shown when the launcher's data folder cannot be created; {0} is the folder.</summary>
    public const string DataFolderUnusable =
        "The launcher could not create its data folder, {0}, so it cannot start. " +
        "Check that the folder can be created, then start the launcher again.";

    public const string FilterLabel = "&Filter games";
    public const string FilterName = "Filter games";
    public const string GamesListName = "Games";

    /// <summary>The single row shown when the filter matches no game.</summary>
    public const string NoGamesMatch = "No games match";

    /// <summary>The single row shown when the library has no games and the filter is empty.</summary>
    public const string NoGamesInLibrary = "No games in the list yet";

    /// <summary>Status bar text after the filter changes; {0} is the number of games shown.</summary>
    public const string GamesShownFormat = "{0} games shown";

    public const string OneGameShown = "1 game shown";

    // Menus. The text after & is the access key.
    public const string MenuBarName = "Menu bar";
    public const string GameMenu = "&Game";
    public const string LibraryMenu = "&Library";
    public const string ChooseGamesFolderItem = "&Choose games folder...";
    public const string RescanItem = "&Rescan";
    public const string SkippedFoldersItem = "&Skipped folders...";
    public const string AddByHandItem = "&Add a game by hand...";
    public const string SettingsMenu = "&Settings";
    public const string LauncherSettingsItem = "&Launcher settings...";
    public const string HelpMenu = "&Help";

    // The menus' accessible names: the same text without the '&'.
    public const string GameMenuName = "Game";
    public const string LibraryMenuName = "Library";
    public const string ChooseGamesFolderName = "Choose games folder...";
    public const string RescanName = "Rescan";
    public const string SkippedFoldersName = "Skipped folders...";
    public const string AddByHandName = "Add a game by hand...";
    public const string SettingsMenuName = "Settings";
    public const string LauncherSettingsName = "Launcher settings...";
    public const string HelpMenuName = "Help";

    // The Game menu.
    public const string PlayItem = "&Play";
    public const string PlayName = "Play";

    /// <summary>Shown (and reported to UI Automation) as Play's shortcut; the list handles the key itself.</summary>
    public const string PlayShortcut = "Enter";

    public const string OtherWaysItem = "&Other ways to start";
    public const string OtherWaysName = "Other ways to start";

    /// <summary>Spoken when Other ways to start is chosen for a game that has none.</summary>
    public const string NoOtherWaysToStart = "This game has no other ways to start.";

    /// <summary>
    /// Spoken when Enter, F2 or a Game menu command is used on the "No games in the list yet" row.
    /// </summary>
    public const string NoGameSelectedEmptyList = "No game is selected, because the list has no games yet.";

    /// <summary>Spoken when Enter, F2 or a Game menu command is used on the "No games match" row.</summary>
    public const string NoGameSelectedNoMatch = "No game is selected, because no games match the filter.";

    public const string ExitItem = "E&xit";
    public const string ExitName = "Exit";

    /// <summary>Shown (and reported to UI Automation) as Exit's shortcut; it is the window's own Alt+F4.</summary>
    public const string ExitShortcut = "Alt+F4";

    public const string EditDetailsItem = "&Edit details...";
    public const string EditDetailsName = "Edit details...";

    /// <summary>Shown (and reported to UI Automation) as Edit details' shortcut; the list handles the key itself.</summary>
    public const string EditDetailsShortcut = "F2";

    // Playing.

    /// <summary>Status bar only, after a game was started; {0} is the game's name.</summary>
    public const string GameStarted = "Started {0}";

    /// <summary>{0} is the game's name.</summary>
    public const string GameMissing =
        "{0} could not be started because its program was not found. " +
        "The game may have been moved or deleted. Press F5 to rescan the games folder.";

    /// <summary>{0} is the game's name. Windows refused access to its program.</summary>
    public const string GameAccessDenied =
        "{0} could not be started because Windows did not allow access to its program.";

    /// <summary>{0} is the game's name. The file is not a program this Windows can run.</summary>
    public const string GameNotRunnable =
        "{0} could not be started because its program file is not a program Windows can run.";

    /// <summary>{0} is the game's name. The start was cancelled, for example at the administrator prompt.</summary>
    public const string GameStartCancelled = "{0} was not started because starting it was cancelled.";

    /// <summary>{0} is the game's name; used when there is no reason to give.</summary>
    public const string GameNotStartedNoReason = "{0} could not be started.";

    /// <summary>{0} is the game's name.</summary>
    public const string NoProgram = "No program is known for {0}. Press F5 to rescan the games folder.";

    // Confirming a game's program.

    /// <summary>The dialog's title; {0} is the game's name.</summary>
    public const string ConfirmProgramTitle = "Choose the program that starts {0}";

    public const string ProgramsLabel = "&Programs in this game";
    public const string ProgramsListName = "Programs in this game";

    // First run and choosing the games folder.
    public const string FirstRunTitle = "Welcome to the Audio Games Launcher";

    public const string FirstRunIntro =
        "The launcher lists the games in your games folder and starts them for you. " +
        "It never moves, changes or deletes anything in your game folders. " +
        "After you press OK, choose the folder that holds your games, and the launcher will look through it.";

    public const string ChooseFolderDescription = "Choose the folder that holds your games";

    public const string NoFolderChosen =
        "No games folder was chosen. You can choose one later from the Library menu.";

    public const string NoGamesFolder = "Choose a games folder first, from the Library menu.";

    // Scanning.
    public const string Scanning = "Scanning the games folder";

    public const string AlreadyScanning = "Already scanning";

    /// <summary>
    /// Spoken when a scan finishes: {0} games in the list, {1} that need their program confirmed,
    /// {2} whose folder is missing, {3} folders that were skipped.
    /// </summary>
    public const string ScanSummary = "Found {0} games, {1} need confirming, {2} missing, {3} folders skipped.";

    /// <summary>{0} is the games folder's path.</summary>
    public const string GamesFolderUnreadable =
        "The games folder {0} could not be read, so the list was not changed.";

    public const string LibraryNotSaved =
        "The games list could not be saved, so these changes last only until the launcher closes.";

    // Settings.
    public const string SettingsTitle = "Settings";
    public const string ScanOnOpenOption = "&Scan for new games when the launcher opens";
    public const string ScanOnOpenName = "Scan for new games when the launcher opens";
    public const string MinimizeAfterLaunchOption = "&Minimise the launcher after starting a game";
    public const string MinimizeAfterLaunchName = "Minimise the launcher after starting a game";
    public const string OkButton = "OK";
    public const string CancelButton = "Cancel";
    public const string SettingsSaved = "Settings saved";

    public const string SettingsNotSaved =
        "The settings could not be saved, so they last only until the launcher closes.";

    // Edit details. Labels carry the access key after '&'; each field's accessible name is the label's
    // text without it.

    /// <summary>The dialog's title; {0} is the game's name.</summary>
    public const string EditDetailsTitle = "Edit details of {0}";

    public const string NameLabel = "&Name";
    public const string NameFieldName = "Name";
    public const string MainProgramLabel = "&Main program";
    public const string MainProgramName = "Main program";

    // For a game that is not confirmed yet: the preselected program is only the launcher's guess,
    // and the name says so before NVDA reads the value.
    public const string MainProgramGuessLabel = "&Main program, best guess, not confirmed";
    public const string MainProgramGuessName = "Main program, best guess, not confirmed";
    public const string BrowseProgramButton = "&Browse for program...";
    public const string BrowseProgramName = "Browse for program...";
    public const string ExtraEntriesLabel = "&Other ways to start";
    public const string AddEntryButton = "&Add...";
    public const string AddEntryName = "Add...";
    public const string RenameEntryButton = "R&ename...";
    public const string RenameEntryName = "Rename...";
    public const string RemoveEntryButton = "Remo&ve";
    public const string RemoveEntryName = "Remove";
    public const string ReadmeLabel = "&Readme";
    public const string ReadmeName = "Readme";
    public const string BrowseReadmeButton = "Browse for rea&dme...";
    public const string BrowseReadmeName = "Browse for readme...";
    public const string WebsiteLabel = "&Website";
    public const string WebsiteName = "Website";
    public const string NotesLabel = "No&tes";
    public const string NotesName = "Notes";
    public const string OlderVersionsLabel = "O&lder versions";
    public const string OlderVersionsName = "Older versions";
    public const string UseVersionButton = "&Use this version";
    public const string UseVersionName = "Use this version";
    public const string RemoveVersionButton = "Remove &from list";
    public const string RemoveVersionName = "Remove from list";

    /// <summary>The single row of an empty list in Edit details.</summary>
    public const string NoneRow = "None";

    /// <summary>An older version's row: {0} is its folder, {1} its version.</summary>
    public const string OlderVersionRow = "{0}, version {1}";

    public const string ProgramFileFilter = "Programs (*.exe)|*.exe";
    public const string DocumentFileFilter = "All files (*.*)|*.*";
    public const string ChooseProgramTitle = "Choose the program in the game's folder";
    public const string ChooseReadmeTitle = "Choose the readme in the game's folder";

    public const string NameRequired = "Type a name for the game.";

    public const string WebsiteInvalid =
        "The website must be a full address that starts with http:// or https://, for example https://example.org. " +
        "Correct it, or leave it empty.";

    public const string ChooseMainProgramFirst = "Choose the main program before adding other ways to start.";

    public const string NotInGameFolder =
        "Choose a file inside the game's own folder. The launcher only uses files from the game's folder.";

    public const string NotAProgram = "Choose a program file, one whose name ends in .exe.";

    public const string GameFolderNotFound =
        "The game's folder was not found, so there is nothing to choose from. Rescan the games folder with F5 later.";

    /// <summary>{0} is the older version's folder.</summary>
    public const string VersionFolderUnreadable =
        "The folder {0} could not be read, so the game was not switched to it.";

    /// <summary>{0} is the folder the game now uses.</summary>
    public const string UsingVersion = "The game now uses the folder {0}. Press OK to keep this.";

    /// <summary>{0} is the folder taken off the list.</summary>
    public const string VersionRemoved = "{0} was taken off the list. Its folder and files were not touched.";

    /// <summary>Edit details: Rename or Remove used on the "None" row of Other ways to start.</summary>
    public const string NoOtherWaysInDialog = "There are no other ways to start.";

    /// <summary>Edit details: Use this version or Remove from list used on the "None" row of Older versions.</summary>
    public const string NoOlderVersions = "There are no older versions.";

    /// <summary>{0} is the removed way to start.</summary>
    public const string EntryRemoved = "{0} was removed.";

    /// <summary>Spoken when Edit details, Skipped folders or Add a game by hand is used during a scan.</summary>
    public const string WaitForScan =
        "The games folder is being scanned. Try again when the scan has finished.";

    /// <summary>Status bar only, after Edit details was saved.</summary>
    public const string DetailsSaved = "Details saved";

    // Adding or renaming a way to start (a second, smaller dialog).

    /// <summary>{0} is the game's name.</summary>
    public const string AddEntryTitle = "Add a way to start {0}";

    /// <summary>{0} is the way to start's current name.</summary>
    public const string RenameEntryTitle = "Rename {0}";

    public const string EntryNameLabel = "&Name";
    public const string EntryNameName = "Name";
    public const string EntryProgramLabel = "&Program";
    public const string EntryProgramName = "Program";
    public const string BrowseButton = "&Browse...";
    public const string BrowseName = "Browse...";
    public const string ArgumentsLabel = "&Arguments (optional)";
    public const string ArgumentsName = "Arguments (optional)";
    public const string WorkingFolderLabel = "&Working folder (optional)";
    public const string WorkingFolderName = "Working folder (optional)";

    public const string EntryNameRequired = "Type a name for this way to start.";
    public const string EntryProgramRequired = "Choose the program for this way to start.";

    // Skipped folders (Library > Skipped folders).
    public const string SkippedFoldersTitle = "Skipped folders";
    public const string SkippedListLabel = "&Folders that were skipped";
    public const string SkippedListName = "Folders that were skipped";

    /// <summary>A skipped folder's row: {0} is the folder, {1} why it was skipped.</summary>
    public const string SkippedRow = "{0} — {1}";

    /// <summary>Why a folder was skipped: the scanner found no game program in it.</summary>
    public const string SkippedNoProgram = "no game program found";

    /// <summary>Why a folder was skipped: the scanner could not read it.</summary>
    public const string SkippedUnreadable = "could not be read";

    /// <summary>Why a folder was skipped, for any reason the launcher has no words for.</summary>
    public const string SkippedOtherReason = "not taken as a game";

    /// <summary>The single row of the list when no folder was skipped.</summary>
    public const string NoFoldersSkipped = "No folders were skipped.";

    /// <summary>The single row of the list when every skipped folder has been added as a game.</summary>
    public const string AllSkippedAdded = "All skipped folders have been added.";

    /// <summary>Spoken when the Skipped folders dialog was due to open (after its scan) while another window was open.</summary>
    public const string SkippedNotOpenedOtherWindow = "Skipped folders was not opened because another window is open.";

    public const string AddAnywayButton = "&Add anyway...";
    public const string AddAnywayName = "Add anyway...";
    public const string CloseButton = "&Close";
    public const string CloseName = "Close";

    public const string NoFolderSelected = "No folder is selected, because no folders were skipped.";

    public const string NoFolderSelectedAllAdded = "No folder is selected, because all skipped folders have been added.";

    /// <summary>The Open dialog's title for Add anyway; {0} is the skipped folder.</summary>
    public const string ChooseSkippedProgramTitle = "Choose the program in {0}";

    /// <summary>{0} is the skipped folder.</summary>
    public const string NotInSkippedFolder = "Choose a program inside the folder {0}.";

    /// <summary>{0} is the skipped folder.</summary>
    public const string SkippedFolderNotFound =
        "The folder {0} was not found, so there is nothing to choose from. Rescan the games folder with F5.";

    // Adding a game by hand (Library > Add a game by hand, or Add anyway).

    /// <summary>The Open dialog's title for Add a game by hand.</summary>
    public const string ChooseGameProgramTitle = "Choose the game's program";

    /// <summary>{0} is the name of the game already in the list.</summary>
    public const string GameAlreadyInList = "{0} is already in the list, so it was not added again.";

    /// <summary>Status bar only, after a game was added by hand (Edit details opens next); {0} is its name.</summary>
    public const string GameAdded = "{0} was added";

    // The rest of the Game menu (and the same commands in the list's context menu).
    public const string OpenReadmeItem = "Open &readme";
    public const string OpenReadmeName = "Open readme";
    public const string OpenReadmeShortcut = "Ctrl+R";
    public const string OtherDocumentsItem = "Other &documents";
    public const string OtherDocumentsName = "Other documents";
    public const string OpenWebsiteItem = "Open &website";
    public const string OpenWebsiteName = "Open website";
    public const string OpenWebsiteShortcut = "Ctrl+W";
    public const string OpenFolderItem = "Open game &folder";
    public const string OpenFolderName = "Open game folder";
    public const string OpenFolderShortcut = "Ctrl+O";
    public const string RemoveGameItem = "Re&move from list...";
    public const string RemoveGameName = "Remove from list...";

    /// <summary>Shown (and reported to UI Automation) as Remove from list's shortcut; the list handles the key itself.</summary>
    public const string RemoveGameShortcut = "Delete";

    /// <summary>The accessible name of the list's context menu (Applications key or Shift+F10).</summary>
    public const string GameContextMenuName = "Game commands";

    /// <summary>{0} is the game's name.</summary>
    public const string NoReadme = "{0} has no readme. You can choose one in Edit details, with F2.";

    /// <summary>{0} is the game's name.</summary>
    public const string ReadmeNotFound =
        "The readme of {0} was not found. It may have been moved or deleted. Press F5 to rescan the games folder.";

    /// <summary>{0} is the game's name.</summary>
    public const string ReadmeNotOpened = "The readme of {0} could not be opened.";

    /// <summary>Status bar only; {0} is the game's name.</summary>
    public const string ReadmeOpened = "Opened the readme of {0}";

    /// <summary>Spoken when Other documents is chosen for a game that has none.</summary>
    public const string NoOtherDocuments = "This game has no other documents.";

    /// <summary>{0} is the document's path in the game folder.</summary>
    public const string DocumentNotFound =
        "The document {0} was not found. It may have been moved or deleted. Press F5 to rescan the games folder.";

    /// <summary>{0} is the document's path in the game folder.</summary>
    public const string DocumentNotOpened = "The document {0} could not be opened.";

    /// <summary>Status bar only; {0} is the document's path in the game folder.</summary>
    public const string DocumentOpened = "Opened {0}";

    /// <summary>Status bar, then the question below; {0} is the game's name.</summary>
    public const string NoWebsite = "{0} has no website.";

    /// <summary>The message box offering Edit details when a game has no website; {0} is the game's name.</summary>
    public const string NoWebsiteQuestion = "{0} has no website. Do you want to add one in Edit details?";

    public const string NoWebsiteTitle = "No website";

    /// <summary>{0} is the game's name.</summary>
    public const string WebsiteNotOpened = "The website of {0} could not be opened.";

    /// <summary>Status bar only; {0} is the game's name.</summary>
    public const string WebsiteOpened = "Opened the website of {0}";

    /// <summary>{0} is the game's name.</summary>
    public const string GameFolderMissing =
        "The folder of {0} was not found. It may have been moved or deleted. Press F5 to rescan the games folder.";

    /// <summary>{0} is the game's name.</summary>
    public const string GameFolderNotOpened = "The folder of {0} could not be opened.";

    /// <summary>Status bar only; {0} is the game's name.</summary>
    public const string GameFolderOpened = "Opened the folder of {0}";

    public const string RemoveGameTitle = "Remove from list";

    /// <summary>The confirmation of Remove from list; {0} is the game's name.</summary>
    public const string RemoveGameQuestion =
        "Remove {0} from the list? Its folder and files are not touched. A rescan adds it back.";

    /// <summary>Status bar only, after a game was removed; {0} is its name.</summary>
    public const string GameRemoved = "{0} was removed from the list";

    // Library > Remove missing games.
    public const string RemoveMissingItem = "Remove &missing games...";
    public const string RemoveMissingName = "Remove missing games...";
    public const string RemoveMissingTitle = "Remove missing games";

    public const string NoMissingGames = "No games are missing, so nothing was removed.";

    /// <summary>{0} is how many games are missing, {1} their names separated by commas.</summary>
    public const string RemoveMissingQuestion =
        "Remove {0} missing games from the list? Their folders were not found at the last scan. They are: {1}.";

    /// <summary>For exactly one missing game; {0} is its name.</summary>
    public const string RemoveOneMissingQuestion =
        "Remove 1 missing game from the list? Its folder was not found at the last scan. It is: {0}.";

    /// <summary>Status bar only; {0} is how many games were removed.</summary>
    public const string MissingRemoved = "{0} missing games were removed from the list";

    public const string OneMissingRemoved = "1 missing game was removed from the list";

    // The Help menu.
    public const string ShortcutsItem = "&Keyboard shortcuts...";
    public const string ShortcutsName = "Keyboard shortcuts...";
    public const string AboutItem = "&About Audio Games Launcher...";
    public const string AboutName = "About Audio Games Launcher...";

    /// <summary>Spoken by Repeat last message before anything has been said.</summary>
    public const string NoMessageYet = "There is no message to repeat yet.";

    public const string AboutTitle = "About Audio Games Launcher";

    /// <summary>{0} is the launcher's version.</summary>
    public const string AboutText =
        "Audio Games Launcher, version {0}.\r\n\r\n" +
        "It lists the games in your games folder and starts them from the keyboard. " +
        "It never moves, changes or deletes anything in your game folders.\r\n\r\n" +
        "For the keyboard shortcuts, open the Help menu and choose Keyboard shortcuts.";

    // The Keyboard shortcuts dialog.
    public const string ShortcutsTitle = "Keyboard shortcuts";
    public const string ShortcutsLabel = "&Keyboard shortcuts";
    public const string ShortcutsBoxName = "Keyboard shortcuts";

    /// <summary>The text of the Keyboard shortcuts dialog: every key of the launcher, one per line.</summary>
    public const string ShortcutsText =
        "In the games list:\r\n" +
        "Enter: play the selected game.\r\n" +
        "Applications key, or Shift+F10: open the game commands menu.\r\n" +
        "F2: edit details of the selected game.\r\n" +
        "Delete: remove the selected game from the list. Its files are not touched.\r\n" +
        "A letter: move to the next game whose name starts with it.\r\n" +
        "\r\n" +
        "For the selected game, anywhere in the main window:\r\n" +
        "Ctrl+R: open readme.\r\n" +
        "Ctrl+W: open website.\r\n" +
        "Ctrl+O: open game folder.\r\n" +
        "\r\n" +
        "Anywhere in the main window:\r\n" +
        "Alt+F: move to the filter box.\r\n" +
        "Escape, in the filter box: clear the filter.\r\n" +
        "Tab: move between the filter box and the games list.\r\n" +
        "F5: rescan the games folder.\r\n" +
        "Ctrl+M: repeat the last message.\r\n" +
        "Alt+F4: exit the launcher.\r\n" +
        "\r\n" +
        "Menus:\r\n" +
        "Alt+G: Game menu.\r\n" +
        "Alt+L: Library menu.\r\n" +
        "Alt+S: Settings menu.\r\n" +
        "Alt+H: Help menu.\r\n" +
        "\r\n" +
        "In dialogs:\r\n" +
        "Enter: OK. Escape: Cancel or Close.";
}
