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
    /// <summary>After a dialog: focus back on the list, whose selected game has not changed.</summary>
    /// <remarks>
    /// Setting ActiveControl alone is not enough: after a menu opened through UI Automation closes,
    /// ActiveControl is still the list while Windows has focus on the form itself, and setting the
    /// same ActiveControl again does not move it. So the list is focused explicitly as well.
    /// </remarks>
    private void FocusSelectedGame()
    {
        // A menu used through UI Automation can leave WinForms' menu mode on, sending later keys to
        // the menu bar instead of the list (see MenuMode). Checked now, and once more after the
        // messages already queued (such as the main window's reactivation after a dialog), which
        // could turn it back on.
        LeaveMenuModeUnlessMenuOpen();
        BeginInvoke(LeaveMenuModeUnlessMenuOpen);
        ActiveControl = _gamesList;
        if (!_gamesList.Focused)
        {
            _gamesList.Focus();
        }
    }

    /// <summary>True while one of the menu bar's menus is open.</summary>
    private bool MenuBarDropDownOpen() =>
        !IsDisposed && MainMenuStrip is { } bar
        && bar.Items.OfType<ToolStripMenuItem>().Any(item => item.DropDown.Visible);

    /// <summary>Ends a left-over menu mode, but never while one of the menus is open (the user is in it).</summary>
    private void LeaveMenuModeUnlessMenuOpen()
    {
        if (IsDisposed || MainMenuStrip is null)
        {
            return;
        }

        bool menuOpen = MenuBarDropDownOpen() || _gameContextMenu.Visible;
        if (!menuOpen)
        {
            MenuMode.Leave();
        }
    }

    /// <summary>The game on the selected row, or null on a placeholder row.</summary>
    private Game? SelectedGame => (_gamesList.SelectedItem as GameRow)?.Game;

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"gamesList.KeyDown KeyCode={e.KeyCode} Modifiers={e.Modifiers} -> plays={e.KeyCode == Keys.Enter && !e.Alt}");
        }

        // Shift and Ctrl are not checked: WinForms reads them from the thread's key state, not from
        // the key message, so a modifier seen as held would make Enter silently do nothing.
        // Shift+Enter and Ctrl+Enter play too. Alt+Enter is left alone.
        if (e.KeyCode == Keys.Enter && !e.Alt)
        {
            e.Handled = true;
            e.SuppressKeyPress = true; // No beep.

            // Queued like the menu command, since it may open the confirm dialog.
            BeginInvoke(PlaySelected);
        }
        else if (e.KeyCode == Keys.F2 && !e.Alt)
        {
            // Modifiers are ignored for the same reason as with Enter. Queued like the menu command.
            e.Handled = true;
            BeginInvoke(EditSelected);
        }
        else if (e.KeyCode == Keys.Delete && !e.Alt)
        {
            // Queued like the menu command, since it opens the confirmation.
            e.Handled = true;
            BeginInvoke(RemoveSelected);
        }
        else if (e.KeyCode == Keys.Apps && !e.Alt)
        {
            // Handled here, so the key never reaches the default window procedure.
            e.Handled = true;
            e.SuppressKeyPress = true;
            ShowGameContextMenu();
        }
    }

    /// <summary>
    /// Windows makes a context menu at the Applications key's key-up; its key-down already opened the
    /// menu (<see cref="OnListKeyDown"/>), so the key-up is kept from the default window procedure.
    /// (Observed: while the menu is open WinForms hands that key-up to the menu, so this is a safeguard.)
    /// Shift+F10 is handled before any of this, by <see cref="ShiftF10Filter"/>.
    /// </summary>
    private void OnListKeyUp(object? sender, KeyEventArgs e)
    {
        if (TestKeyLog.Enabled)
        {
            TestKeyLog.Write($"gamesList.KeyUp KeyCode={e.KeyCode} Modifiers={e.Modifiers}");
        }

        if (e.KeyCode == Keys.Apps)
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// The selected game. On the placeholder row ("No games in the list yet" or "No games match")
    /// there is none: focus goes back to the list and one plain message says why, the same for Enter,
    /// F2 and the Game menu items. Returns null then.
    /// </summary>
    private Game? RequireGame()
    {
        if (SelectedGame is { } game)
        {
            return game;
        }

        FocusSelectedGame();
        _announcer.Info(_showingNoMatch ? Strings.NoGameSelectedNoMatch : Strings.NoGameSelectedEmptyList);
        return null;
    }

    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape && e.Modifiers == Keys.None && _filterBox.TextLength > 0)
        {
            _filterBox.Clear();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void OnFilterChanged()
    {
        bool wasNoMatch = _showingNoMatch;
        int shown = RefillList();
        if (_showingNoMatch && !wasNoMatch)
        {
            // Spoken only on entering the no-match state, so it does not talk over typed characters.
            _announcer.Info(Strings.NoGamesMatch);
        }
        else
        {
            _announcer.Status(CountMessage(shown));
        }
    }

    /// <summary>
    /// Refills the list from the filter, keeping the selected game (or, after a placeholder row,
    /// the last game selected) if it is still shown, otherwise selecting the first row. The list
    /// is never empty: a placeholder row stands in when there are no games to show. When the rows
    /// would be exactly the same, the list is left alone, so a rescan that changes nothing does not
    /// make the screen reader read the list again. Returns the number of games shown.
    /// </summary>
    /// <param name="select">A game to select instead of the current one, if it is shown.</param>
    private int RefillList(Guid? select = null)
    {
        Guid? selectedId = select ?? (_gamesList.SelectedItem as GameRow)?.Game?.Id ?? _lastSelectedGameId;
        IReadOnlyList<Game> games = GameListFilter.Apply(_library.Games, _filterBox.Text);
        // With no games at all, the filter is not the reason the list is empty: say the list is empty.
        _showingNoMatch = games.Count == 0 && _library.Games.Count > 0 && !string.IsNullOrWhiteSpace(_filterBox.Text);

        List<GameRow> rows = games.Count == 0
            ? [GameRow.Placeholder(_showingNoMatch ? Strings.NoGamesMatch : Strings.NoGamesInLibrary)]
            : games.Select(GameRow.For).ToList();
        if (HasRows(rows))
        {
            int wanted = select is null ? -1 : rows.FindIndex(r => r.Game?.Id == select);
            if (wanted >= 0 && wanted != _gamesList.SelectedIndex)
            {
                _gamesList.SelectedIndex = wanted; // Also remembered as the last selected game.
            }

            return games.Count;
        }

        _gamesList.BeginUpdate();
        try
        {
            _gamesList.Items.Clear();
            int selectIndex = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                _gamesList.Items.Add(rows[i]);
                if (rows[i].Game is { } game && game.Id == selectedId)
                {
                    selectIndex = i;
                }
            }

            // NVDA reads nothing for a focused list without a selected item.
            _gamesList.SelectedIndex = selectIndex;
            if (_gamesList.SelectedItem is GameRow { Game: { } selected })
            {
                _lastSelectedGameId = selected.Id;
            }
        }
        finally
        {
            _gamesList.EndUpdate();
        }

        return games.Count;
    }

    /// <summary>True when the list already shows exactly these rows (same games, same texts) with a selection.</summary>
    private bool HasRows(List<GameRow> rows)
    {
        if (_gamesList.Items.Count != rows.Count || _gamesList.SelectedIndex < 0)
        {
            return false;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (_gamesList.Items[i] is not GameRow current
                || !ReferenceEquals(current.Game, rows[i].Game)
                || current.ToString() != rows[i].ToString())
            {
                return false;
            }
        }

        return true;
    }

    private string CountMessage(int shown) => shown switch
    {
        0 when _showingNoMatch => Strings.NoGamesMatch,
        0 => Strings.NoGamesInLibrary,
        1 => Strings.OneGameShown,
        _ => string.Format(CultureInfo.CurrentCulture, Strings.GamesShownFormat, shown),
    };

    /// <summary>
    /// One list row. Its text is what the ListBox draws, what UI Automation names the item,
    /// and what type-ahead matches. Game is null for a placeholder row, on which game commands do nothing.
    /// </summary>
    private sealed class GameRow
    {
        private readonly string _text;

        private GameRow(Game? game, string text)
        {
            Game = game;
            _text = text;
        }

        public Game? Game { get; }

        public static GameRow For(Game game) => new(game, GameListFilter.RowText(game));

        public static GameRow Placeholder(string text) => new(null, text);

        public override string ToString() => _text;
    }
}
