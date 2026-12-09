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
    /// <summary>
    /// Shift+F10 in the games list, taken from the message queue before WinForms or Windows see it.
    /// Both key messages (WM_SYSKEYDOWN and WM_SYSKEYUP, as a real keyboard sends them, or the plain
    /// key messages) are swallowed, and the menu is opened once, queued after the key-up, through
    /// <see cref="ShowGameContextMenu"/> (WM_CONTEXTMENU). A plain F10 is never touched, so it still
    /// opens the menu bar.
    /// </summary>
    /// <remarks>
    /// Why a message filter (hidden-desktop runs, app key logs):
    /// - Opened at the key-down from the list's KeyDown, the menu was handed F10's WM_SYSKEYUP
    ///   (WinForms routes keys to an open menu) and closed at once.
    /// - Opened at the key-up from the list's KeyUp, WinForms reported the menu visible, but UI
    ///   Automation never saw it, and it never closed. The same code from a WM_KEYUP worked. The
    ///   difference: a WM_SYSKEYDOWN of F10 goes through the form's ProcessCmdKey to
    ///   ToolStripManager, whose menu-key handling (F10 is a menu key) then sees it; a plain
    ///   WM_KEYDOWN does not. Taking the keys in a filter keeps all menu-key handling out of it.
    /// </remarks>
    private sealed class ShiftF10Filter(MainForm form) : IMessageFilter
    {
        private const int WmKeyDown = 0x0100;
        private const int WmKeyUp = 0x0101;
        private const int WmSysKeyDown = 0x0104;
        private const int WmSysKeyUp = 0x0105;

        /// <summary>True from a swallowed Shift+F10 key-down until F10's key-up.</summary>
        private bool _pending;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg is not (WmKeyDown or WmSysKeyDown or WmKeyUp or WmSysKeyUp))
            {
                return false;
            }

            bool isF10 = ((int)(long)m.WParam & 0xFFFF) == (int)Keys.F10;
            bool down = m.Msg is WmKeyDown or WmSysKeyDown;
            if (down)
            {
                Keys modifiers = Control.ModifierKeys;
                bool shiftF10 = isF10 && modifiers == Keys.Shift
                    && !form.IsDisposed && form._gamesList.IsHandleCreated && m.HWnd == form._gamesList.Handle
                    && !form._gameContextMenu.Visible
                    && !MenuMode.IsOn && !form.MenuBarDropDownOpen();
                if (!shiftF10)
                {
                    _pending = false; // Another key: a later F10 key-up is a plain one.
                    return false;
                }

                _pending = true;
                Log(ref m, "swallowed (Shift+F10); the menu opens at F10's key-up");
                return true;
            }

            if (!isF10 || !_pending)
            {
                return false;
            }

            _pending = false;
            bool onList = !form.IsDisposed && form._gamesList.IsHandleCreated
                && (m.HWnd == form._gamesList.Handle || form._gamesList.Focused);
            if (!onList)
            {
                // Focus moved between the key-down and the key-up: keep the key-up from the
                // menu bar, but do not open the list's menu somewhere else.
                Log(ref m, "swallowed; focus left the list, so no menu opens");
                return true;
            }

            Log(ref m, "swallowed; opening the game commands menu");
            form.BeginInvoke(form.ShowGameContextMenu);
            return true;
        }

        private static void Log(ref Message m, string what)
        {
            if (TestKeyLog.Enabled)
            {
                TestKeyLog.Write($"Shift+F10 filter: message 0x{m.Msg:X} F10 {what}; {TestKeyLog.KeyState()}");
            }
        }
    }
}
