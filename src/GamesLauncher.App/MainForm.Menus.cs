using System.Globalization;
using GamesLauncher.App.Dialogs;
using GamesLauncher.Core.Detection;
using GamesLauncher.Core.Filtering;
using GamesLauncher.Core.Launching;
using GamesLauncher.Core.Model;
using GamesLauncher.Core.Scanning;

namespace GamesLauncher.App;

internal sealed partial class MainForm
{
    private MenuStrip BuildMenu()
    {
        // Commands that open a modal dialog are queued with BeginInvoke: the click (or a UI Automation
        // Invoke) returns at once and the menu closes, and the dialog then runs from the main message
        // loop. Run inside a UIA Invoke call, the dialog's loop left the app unable to answer other
        // UIA requests (hidden-desktop run: FindFirst on the main window timed out).
        var chooseFolder = new ToolStripMenuItem(Strings.ChooseGamesFolderItem, null, (_, _) => BeginInvoke(ChooseGamesFolder))
        {
            Name = "chooseGamesFolderItem",
            AccessibleName = Strings.ChooseGamesFolderName,
        };
        var rescan = new ToolStripMenuItem(Strings.RescanItem, null, (_, _) => RequestRescan())
        {
            Name = "rescanItem",
            AccessibleName = Strings.RescanName,
            ShortcutKeys = Keys.F5,
        };
        var skippedFolders = new ToolStripMenuItem(Strings.SkippedFoldersItem, null, (_, _) => BeginInvoke(OpenSkippedFolders))
        {
            Name = "skippedFoldersItem",
            AccessibleName = Strings.SkippedFoldersName,
        };
        var addByHand = new ToolStripMenuItem(Strings.AddByHandItem, null, (_, _) => BeginInvoke(AddGameByHand))
        {
            Name = "addByHandItem",
            AccessibleName = Strings.AddByHandName,
        };
        var launcherSettings = new ToolStripMenuItem(Strings.LauncherSettingsItem, null, (_, _) => BeginInvoke(OpenSettings))
        {
            Name = "launcherSettingsItem",
            AccessibleName = Strings.LauncherSettingsName,
        };

        var removeMissing = new ToolStripMenuItem(Strings.RemoveMissingItem, null, (_, _) => BeginInvoke(RemoveMissingGames))
        {
            Name = "removeMissingItem",
            AccessibleName = Strings.RemoveMissingName,
        };

        _menuCommands = CreateGameCommands(idPrefix: "", withShortcutKeys: true);

        // Alt+F4 is the window's own key; the menu only shows it.
        var exit = new ToolStripMenuItem(Strings.ExitItem, null, (_, _) => BeginInvoke(Close))
        {
            Name = "exitItem",
            AccessibleName = Strings.ExitName,
            ShortcutKeyDisplayString = Strings.ExitShortcut,
        };

        var gameMenu = new ToolStripMenuItem(Strings.GameMenu)
        {
            Name = "gameMenu",
            AccessibleName = Strings.GameMenuName,
        };
        gameMenu.DropDownItems.AddRange(_menuCommands.All);
        gameMenu.DropDownItems.Add(new ToolStripSeparator { Name = "exitSeparator" });
        gameMenu.DropDownItems.Add(exit);
        gameMenu.DropDownOpening += (_, _) => UpdateGameCommands(_menuCommands);

        // The list's context menu mirrors the Game menu's game commands (Exit is not a command on a
        // game). Its items only show the shortcut keys: with real ShortcutKeys in both menus, one key
        // would have two owners. Shown by the list's ContextMenuStrip on a right click, and by
        // ShowGameContextMenu for the Applications key and Shift+F10.
        _contextCommands = CreateGameCommands(idPrefix: "context", withShortcutKeys: false);
        _gameContextMenu = new ContextMenuStrip
        {
            Name = "gameContextMenu",
            AccessibleName = Strings.GameContextMenuName,
        };
        _gameContextMenu.Items.AddRange(_contextCommands.All);
        _gameContextMenu.Opening += (_, _) => UpdateGameCommands(_contextCommands);
        _gameContextMenu.Closed += (_, e) =>
        {
            if (TestKeyLog.Enabled)
            {
                TestKeyLog.Write($"gameContextMenu closed: reason={e.CloseReason}; {TestKeyLog.KeyState()}");
            }
        };
        _gamesList.ContextMenuStrip = _gameContextMenu;

        var libraryMenu = new ToolStripMenuItem(Strings.LibraryMenu, null, chooseFolder, rescan, skippedFolders, addByHand, removeMissing)
        {
            Name = "libraryMenu",
            AccessibleName = Strings.LibraryMenuName,
        };
        var settingsMenu = new ToolStripMenuItem(Strings.SettingsMenu, null, launcherSettings)
        {
            Name = "settingsMenu",
            AccessibleName = Strings.SettingsMenuName,
        };

        var shortcuts = new ToolStripMenuItem(Strings.ShortcutsItem, null, (_, _) => BeginInvoke(ShowShortcuts))
        {
            Name = "shortcutsItem",
            AccessibleName = Strings.ShortcutsName,
        };

        // Ctrl+M (repeat last message) has no menu item, by the owner's choice; ProcessCmdKey handles it.
        var about = new ToolStripMenuItem(Strings.AboutItem, null, (_, _) => BeginInvoke(ShowAbout))
        {
            Name = "aboutItem",
            AccessibleName = Strings.AboutName,
        };
        var helpMenu = new ToolStripMenuItem(Strings.HelpMenu, null, shortcuts, about)
        {
            Name = "helpMenu",
            AccessibleName = Strings.HelpMenuName,
        };

        var menu = new MenuStrip
        {
            Name = "menuBar",
            AccessibleName = Strings.MenuBarName,
            TabStop = false,
        };
        menu.Items.AddRange([gameMenu, libraryMenu, settingsMenu, helpMenu]);
        return menu;
    }

    /// <summary>
    /// The game commands, in the Game menu's order, for the Game menu or the context menu. Every one
    /// stays available, since arrow keys skip unavailable items (owner's NVDA check 04); on a
    /// placeholder row, or when there is nothing to open, the command says so in one plain message.
    /// </summary>
    /// <param name="idPrefix">Prefix of the items' Names (UIA AutomationIds), so the two menus differ.</param>
    /// <param name="withShortcutKeys">
    /// True for the Game menu only: its items own the Ctrl shortcuts. Every item shows its key either way.
    /// </param>
    private GameCommandItems CreateGameCommands(string idPrefix, bool withShortcutKeys)
    {
        string Id(string name) =>
            idPrefix.Length == 0 ? name : idPrefix + char.ToUpperInvariant(name[0]) + name[1..];

        ToolStripMenuItem Item(string text, string accessibleName, string id, Action action, string? shortcut = null, Keys keys = Keys.None)
        {
            var item = new ToolStripMenuItem(text, null, (_, _) => BeginInvoke(action))
            {
                Name = Id(id),
                AccessibleName = accessibleName,
            };
            if (withShortcutKeys && keys != Keys.None)
            {
                item.ShortcutKeys = keys;
            }

            if (shortcut is not null)
            {
                // Also with ShortcutKeys, so both menus show (and UIA reports) exactly the same text.
                item.ShortcutKeyDisplayString = shortcut;
            }

            return item;
        }

        // A submenu built for the selected game each time its menu opens. It stays available when
        // the game has nothing to list (arrow keys skip unavailable items, so the user could never
        // reach it to find out why): it is then a plain item that says so.
        ToolStripMenuItem Submenu(string text, string accessibleName, string id, Action whenEmpty)
        {
            ToolStripMenuItem item = null!;
            item = new ToolStripMenuItem(text, null, (_, _) =>
            {
                if (!item.HasDropDownItems)
                {
                    BeginInvoke(whenEmpty);
                }
            })
            {
                Name = Id(id),
                AccessibleName = accessibleName,
            };
            return item;
        }

        return new GameCommandItems
        {
            // Play is Enter in the list, F2 is Edit details and Delete is Remove from list. None of them
            // can be a menu ShortcutKeys value that leaves the filter box alone (Enter cannot be one at
            // all, and Delete must still delete characters there), so the menu only shows them (UIA
            // reports ShortcutKeyDisplayString as the item's AcceleratorKey) and the list's KeyDown
            // handles the keys.
            Play = Item(Strings.PlayItem, Strings.PlayName, "playItem", PlaySelected, Strings.PlayShortcut),
            OtherWays = Submenu(Strings.OtherWaysItem, Strings.OtherWaysName, "otherWaysItem", AnnounceNoOtherWays),
            OpenReadme = Item(
                Strings.OpenReadmeItem, Strings.OpenReadmeName, "openReadmeItem", OpenReadme, Strings.OpenReadmeShortcut, Keys.Control | Keys.R),
            OtherDocuments = Submenu(Strings.OtherDocumentsItem, Strings.OtherDocumentsName, "otherDocumentsItem", AnnounceNoOtherDocuments),
            OpenWebsite = Item(
                Strings.OpenWebsiteItem, Strings.OpenWebsiteName, "openWebsiteItem", OpenWebsite, Strings.OpenWebsiteShortcut, Keys.Control | Keys.W),
            OpenFolder = Item(
                Strings.OpenFolderItem, Strings.OpenFolderName, "openFolderItem", OpenGameFolder, Strings.OpenFolderShortcut, Keys.Control | Keys.O),
            EditDetails = Item(Strings.EditDetailsItem, Strings.EditDetailsName, "editDetailsItem", EditSelected, Strings.EditDetailsShortcut),
            Remove = Item(Strings.RemoveGameItem, Strings.RemoveGameName, "removeGameItem", RemoveSelected, Strings.RemoveGameShortcut),
        };
    }

    /// <summary>
    /// Handles Ctrl+M (repeat last message), which has no menu item (owner's choice after check 07),
    /// anywhere in the main window, including the filter box; adds the test-only key log line
    /// (see <see cref="TestKeyLog"/>).
    /// </summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool handled = keyData == (Keys.Control | Keys.M);
        if (handled)
        {
            BeginInvoke(RepeatLastMessage);
        }
        else
        {
            handled = base.ProcessCmdKey(ref msg, keyData);
        }

        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"mainForm.ProcessCmdKey keyData={keyData} from {TestKeyLog.Describe(msg.HWnd)} -> handled={handled}");
        }

        return handled;
    }

    /// <summary>
    /// Answers a second launcher's request to come to the front (see <see cref="SingleInstance"/>),
    /// stretches the client area over the left and bottom frame edges (see <see cref="FrameEdge"/>),
    /// and adds the test-only hook (see <see cref="TestKeyLog.TryHandleTestMessage"/>; inert in normal use).
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        // A second launcher for the same data folder asks this one to come to the front (see SingleInstance).
        if (SingleInstance.ShowMessage != 0 && (uint)m.Msg == SingleInstance.ShowMessage)
        {
            m.Result = SingleInstance.Acknowledged;
            BeginInvoke(() => SingleInstance.ComeToFront(this));
            return;
        }

        if (!(_frameEdge is not null && _frameEdge.TryProcess(ref m, BaseWndProc)) && !TestKeyLog.TryHandleTestMessage(ref m))
        {
            base.WndProc(ref m);
        }
    }

    private void BaseWndProc(ref Message m) => base.WndProc(ref m);

    private const int WmContextMenu = 0x007B;

    /// <summary>
    /// Applications key or Shift+F10 in the list: opens the game commands menu the way Windows does
    /// for those keys, by sending the list WM_CONTEXTMENU with the position -1. WinForms then shows
    /// the list's ContextMenuStrip as opened from the keyboard, with its first item selected, so
    /// NVDA reads the menu and that item. If that did not open it, it is shown directly with its
    /// first item selected.
    /// </summary>
    private void ShowGameContextMenu()
    {
        if (_gameContextMenu.Visible)
        {
            return;
        }

        SendMessageW(_gamesList.Handle, WmContextMenu, _gamesList.Handle, -1);
        bool shown = _gameContextMenu.Visible;
        if (!shown)
        {
            Rectangle row = _gamesList.SelectedIndex >= 0 ? _gamesList.GetItemRectangle(_gamesList.SelectedIndex) : Rectangle.Empty;
            var at = new Point(
                Math.Clamp(row.Left, 0, Math.Max(0, _gamesList.ClientSize.Width - 1)),
                Math.Clamp(row.Bottom, 0, Math.Max(0, _gamesList.ClientSize.Height - 1)));
            _gameContextMenu.Show(_gamesList, at);
        }

        // Opened from the keyboard, a menu starts on its first item, which the screen reader reads.
        if (_gameContextMenu.Visible && _gameContextMenu.Items.Count > 0
            && !_gameContextMenu.Items.Cast<ToolStripItem>().Any(i => i.Selected))
        {
            _gameContextMenu.Items[0].Select();
        }

        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write(
                $"ShowGameContextMenu: {(shown ? "opened by WM_CONTEXTMENU" : "shown directly")}; {DescribeContextMenu()}; {TestKeyLog.KeyState()}");
            var check = new System.Windows.Forms.Timer { Interval = 300 };
            check.Tick += (_, _) =>
            {
                check.Stop();
                check.Dispose();
                TestKeyLog.Write($"ShowGameContextMenu, 300 ms later: menu still {DescribeContextMenu()}; {TestKeyLog.KeyState()}");
            };
            check.Start();
        }
    }

    /// <summary>Test log only: the context menu's state as WinForms and as Windows see it.</summary>
    private string DescribeContextMenu()
    {
        bool hasHandle = _gameContextMenu.IsHandleCreated;
        return $"Visible={_gameContextMenu.Visible}, handle={(hasHandle ? $"0x{_gameContextMenu.Handle:X}" : "none")}, " +
            $"Win32 visible={(hasHandle && IsWindowVisible(_gameContextMenu.Handle))}, Bounds={_gameContextMenu.Bounds}";
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessageW(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Game menu or context menu opening: every item stays available, because arrow keys skip
    /// disabled items and a screen reader user would not hear them (owner's NVDA check 04). On the
    /// placeholder row the commands say that no game is selected. Other ways to start gets one item
    /// per extra way to start the selected game, and Other documents one per document other than
    /// the readme; with none, the item has no submenu, and choosing it says so.
    /// </summary>
    private void UpdateGameCommands(GameCommandItems items)
    {
        Game? game = SelectedGame;
        ClearSubmenu(items.OtherWays);
        ClearSubmenu(items.OtherDocuments);
        if (game is null)
        {
            return;
        }

        int index = 0;
        foreach (LaunchEntry entry in OtherWaysToStart(game))
        {
            LaunchEntry chosen = entry;
            items.OtherWays.DropDownItems.Add(new ToolStripMenuItem(
                Escape(entry.Name), null, (_, _) => BeginInvoke(() => StartFromMenu(game, chosen)))
            {
                Name = items.OtherWays.Name + "Way" + index++.ToString(CultureInfo.InvariantCulture),
                AccessibleName = entry.Name,
            });
        }

        index = 0;
        foreach (string document in OtherDocuments(game))
        {
            string chosen = document;
            items.OtherDocuments.DropDownItems.Add(new ToolStripMenuItem(
                Escape(document), null, (_, _) => BeginInvoke(() => OpenDocumentFromMenu(game, chosen)))
            {
                Name = items.OtherDocuments.Name + "Document" + index++.ToString(CultureInfo.InvariantCulture),
                AccessibleName = document,
            });
        }

        static string Escape(string text) => text.Replace("&", "&&", StringComparison.Ordinal);
    }

    private static void ClearSubmenu(ToolStripMenuItem submenu)
    {
        ToolStripItem[] old = new ToolStripItem[submenu.DropDownItems.Count];
        submenu.DropDownItems.CopyTo(old, 0);
        submenu.DropDownItems.Clear();
        foreach (ToolStripItem item in old)
        {
            item.Dispose();
        }
    }

    /// <summary>The game commands of one menu (the Game menu or the context menu), in their order.</summary>
    private sealed class GameCommandItems
    {
        public required ToolStripMenuItem Play { get; init; }

        public required ToolStripMenuItem OtherWays { get; init; }

        public required ToolStripMenuItem OpenReadme { get; init; }

        public required ToolStripMenuItem OtherDocuments { get; init; }

        public required ToolStripMenuItem OpenWebsite { get; init; }

        public required ToolStripMenuItem OpenFolder { get; init; }

        public required ToolStripMenuItem EditDetails { get; init; }

        public required ToolStripMenuItem Remove { get; init; }

        public ToolStripItem[] All => [Play, OtherWays, OpenReadme, OtherDocuments, OpenWebsite, OpenFolder, EditDetails, Remove];
    }
}
