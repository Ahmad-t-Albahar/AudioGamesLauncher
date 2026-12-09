using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace GamesLauncher.App;

/// <summary>
/// Test-only diagnostics for keys posted by the UI tests. When the environment variable
/// <see cref="EnvironmentVariable"/> holds a file path, the app appends one line per keyboard
/// message it takes from its queue (with the UI thread's own Shift, Ctrl, Alt and Windows key
/// state, as WinForms reads them) and one line at each step of the key handling (ProcessCmdKey,
/// ProcessDialogKey, the list's KeyDown, Rescan, Play). Unset (the normal case) nothing is
/// installed and every call returns at once.
///
/// Key isolation (also test-only): when <see cref="IsolateKeysVariable"/> is "1", the same filter
/// clears Shift, Ctrl, Alt and the Windows keys in the UI thread's own key state
/// (GetKeyboardState, then SetKeyboardState, on this thread only) just before a posted key-down is
/// handled. WinForms adds the thread's held modifiers (GetKeyState) to every key, and the app on a
/// hidden desktop never gets key-ups, so a modifier the owner held when the thread last copied the
/// real keyboard state could otherwise stay "held" and turn F5 into Alt+F5. No input is sent and
/// no other thread or program is touched.
///
/// Test hook: while either variable is set, the main form answers the registered window message
/// <see cref="HoldModifierMessageName"/> (wParam = a modifier's virtual key) by marking that key as
/// held in this thread's key state, so a UI test can prove the isolation works.
///
/// Chords (also test-only, while either variable is set): the registered message
/// <see cref="ChordMessageName"/>, posted to any window of the app just before a key, names the
/// modifiers (wParam: <see cref="ChordShift"/>, <see cref="ChordCtrl"/>) the NEXT posted key-down is
/// pressed with, for example Ctrl+R or Shift+F10. The filter takes the message itself; at that key-down
/// it sets exactly those modifiers in the thread's key state (clearing every other one, as the
/// isolation does), and at the same key's key-up it clears them again. Posted keys never change
/// the thread's key state by themselves, so without this a test could not press a Ctrl shortcut.
/// </summary>
internal static class TestKeyLog
{
    public const string EnvironmentVariable = "GAMESLAUNCHER_TEST_KEYLOG";

    /// <summary>"1" turns on the key isolation described above (the UI tests' AppSession sets it).</summary>
    public const string IsolateKeysVariable = "GAMESLAUNCHER_TEST_ISOLATE_KEYS";

    /// <summary>Registered window message of the test hook; the UI tests register the same name.</summary>
    public const string HoldModifierMessageName = "GamesLauncher.Test.HoldModifier";

    /// <summary>Registered window message of the chord hook (see the class summary); the UI tests register the same name.</summary>
    public const string ChordMessageName = "GamesLauncher.Test.ChordNextKey";

    /// <summary>Chord flag: the next posted key-down is pressed with Shift.</summary>
    public const int ChordShift = 1;

    /// <summary>Chord flag: the next posted key-down is pressed with Ctrl.</summary>
    public const int ChordCtrl = 2;

    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmChar = 0x0102;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int WmSysChar = 0x0106;

    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;
    private const int VkLShift = 0xA0;
    private const int VkRShift = 0xA1;
    private const int VkLControl = 0xA2;
    private const int VkRControl = 0xA3;
    private const int VkLMenu = 0xA4;
    private const int VkRMenu = 0xA5;
    private const long ContextCodeAlt = 1L << 29;
    private const byte KeyDownBit = 0x80;

    private static readonly int[] s_shiftKeys = [VkShift, VkLShift, VkRShift];
    private static readonly int[] s_ctrlKeys = [VkControl, VkLControl, VkRControl];
    private static readonly int[] s_altKeys = [VkMenu, VkLMenu, VkRMenu];
    private static readonly int[] s_winKeys = [VkLWin, VkRWin];

    private static readonly string? s_path = ReadPath();
    private static readonly bool s_isolateKeys = Environment.GetEnvironmentVariable(IsolateKeysVariable) == "1";
    private static readonly Lock s_lock = new();
    private static int s_holdModifierMessage;
    private static int s_chordMessage;

    // UI thread only (the message filter runs there).
    private static int s_pendingChord;
    private static int s_chordKey;
    private static int s_chordHeld;

    /// <summary>True only when the tests asked for the log.</summary>
    public static bool Enabled => s_path is not null;

    /// <summary>True only when the tests asked for the key isolation.</summary>
    public static bool IsolateKeys => s_isolateKeys;

    /// <summary>Installs the message filter (on the UI thread, before Application.Run) when the log or the isolation is on.</summary>
    public static void Install()
    {
        if (!Enabled && !IsolateKeys)
        {
            return;
        }

        s_holdModifierMessage = (int)RegisterWindowMessageW(HoldModifierMessageName);
        s_chordMessage = (int)RegisterWindowMessageW(ChordMessageName);
        Write($"app started: process {Environment.ProcessId}, UI thread {GetCurrentThreadId()}; key isolation={(IsolateKeys ? "ON" : "off")}; {KeyState()}");
        Application.AddMessageFilter(new KeyMessageFilter());
    }

    /// <summary>
    /// Test hook, called from the main form's WndProc: true (with the result set) when the message is
    /// the hold-modifier message and a test variable is set. Marks the modifier in wParam (Shift, Ctrl
    /// or Alt only) as held in this thread's own key state; the result is 1 when GetKeyState then
    /// reports it held, 0 otherwise. Never true in normal use (no variable, nothing registered).
    /// </summary>
    public static bool TryHandleTestMessage(ref Message m)
    {
        if (s_holdModifierMessage == 0 || m.Msg != s_holdModifierMessage)
        {
            return false;
        }

        int vk = (int)(long)m.WParam;
        int[]? keys = vk switch
        {
            VkShift => s_shiftKeys,
            VkControl => s_ctrlKeys,
            VkMenu => s_altKeys,
            _ => null,
        };
        if (keys is not null)
        {
            byte[] state = new byte[256];
            if (GetKeyboardState(state))
            {
                // The generic key and the left one, as a real left Alt or Ctrl press leaves them.
                state[keys[0]] |= KeyDownBit;
                state[keys[1]] |= KeyDownBit;
                SetKeyboardState(state);
            }
        }

        bool held = keys is not null && (GetKeyState(vk) & 0x8000) != 0;
        m.Result = held ? 1 : 0;
        Write($"test hook: hold {(Keys)vk} -> held={held}; {KeyState()}");
        return true;
    }

    /// <summary>
    /// The key isolation: clears Shift, Ctrl, Alt and Windows keys in this thread's key state before
    /// a posted key-down is handled. A key-down of a modifier itself is left alone, and so is Alt
    /// when the message says Alt is down (WM_SYSKEYDOWN with the context code, as Alt+letter sends).
    /// </summary>
    private static void IsolateModifiers(ref Message m)
    {
        int vk = (int)(long)m.WParam & 0xFF;
        if (vk is VkShift or VkControl or VkMenu or VkLWin or VkRWin || vk is >= VkLShift and <= VkRMenu)
        {
            return;
        }

        bool altFromMessage = m.Msg == WmSysKeyDown && ((long)m.LParam & ContextCodeAlt) != 0;
        byte[] state = new byte[256];
        if (!GetKeyboardState(state))
        {
            Write($"key isolation: GetKeyboardState failed (error {Marshal.GetLastPInvokeError()})");
            return;
        }

        var cleared = new List<string>();
        void Clear(string name, int[] keys)
        {
            bool any = false;
            foreach (int key in keys)
            {
                if ((state[key] & KeyDownBit) != 0)
                {
                    state[key] &= unchecked((byte)~KeyDownBit);
                    any = true;
                }
            }

            if (any)
            {
                cleared.Add(name);
            }
        }

        Clear("Shift", s_shiftKeys);
        Clear("Ctrl", s_ctrlKeys);
        if (!altFromMessage)
        {
            Clear("Alt", s_altKeys);
        }

        Clear("Win", s_winKeys);
        if (cleared.Count == 0)
        {
            return;
        }

        bool set = SetKeyboardState(state);
        Write($"key isolation: cleared {string.Join(", ", cleared)} before {MessageName(m.Msg)} {(Keys)vk} " +
            $"(SetKeyboardState {(set ? "ok" : $"failed, error {Marshal.GetLastPInvokeError()}")}); {KeyState()}");
    }

    private static bool IsModifier(int vk) =>
        vk is VkShift or VkControl or VkMenu or VkLWin or VkRWin || vk is >= VkLShift and <= VkRMenu;

    private static string ChordName(int chord) => chord switch
    {
        ChordShift => "Shift",
        ChordCtrl => "Ctrl",
        ChordShift | ChordCtrl => "Ctrl+Shift",
        _ => "no modifier",
    };

    /// <summary>
    /// Chord hook: sets exactly the pending chord's modifiers in this thread's key state for this
    /// key-down (every other modifier is cleared, Alt too unless the message carries the Alt context
    /// code), and remembers the key so its key-up clears them again.
    /// </summary>
    private static void ApplyChord(ref Message m)
    {
        int vk = (int)(long)m.WParam & 0xFF;
        int chord = s_pendingChord;
        s_pendingChord = 0;
        byte[] state = new byte[256];
        if (!GetKeyboardState(state))
        {
            Write($"chord hook: GetKeyboardState failed (error {Marshal.GetLastPInvokeError()})");
            return;
        }

        bool altFromMessage = m.Msg == WmSysKeyDown && ((long)m.LParam & ContextCodeAlt) != 0;
        SetKeys(state, s_shiftKeys, (chord & ChordShift) != 0);
        SetKeys(state, s_ctrlKeys, (chord & ChordCtrl) != 0);
        if (!altFromMessage)
        {
            SetKeys(state, s_altKeys, false);
        }

        SetKeys(state, s_winKeys, false);
        bool set = SetKeyboardState(state);
        s_chordKey = vk;
        s_chordHeld = chord;
        Write($"chord hook: {ChordName(chord)} held for {MessageName(m.Msg)} {(Keys)vk} " +
            $"(SetKeyboardState {(set ? "ok" : $"failed, error {Marshal.GetLastPInvokeError()}")}); {KeyState()}");
    }

    /// <summary>Chord hook: at the chord key's key-up, clears the modifiers the chord set.</summary>
    private static void ReleaseChord()
    {
        byte[] state = new byte[256];
        if (GetKeyboardState(state))
        {
            SetKeys(state, s_shiftKeys, false);
            SetKeys(state, s_ctrlKeys, false);
            SetKeyboardState(state);
        }

        Write($"chord hook: released {ChordName(s_chordHeld)} at the key-up of {(Keys)s_chordKey}; {KeyState()}");
        s_chordHeld = 0;
        s_chordKey = 0;
    }

    /// <summary>Marks the generic and left keys of a modifier as down (as a real left press leaves them), or clears all of them.</summary>
    private static void SetKeys(byte[] state, int[] keys, bool down)
    {
        foreach (int key in keys)
        {
            state[key] &= unchecked((byte)~KeyDownBit);
        }

        if (down)
        {
            state[keys[0]] |= KeyDownBit;
            state[keys[1]] |= KeyDownBit;
        }
    }

    /// <summary>Appends one line (time, "app", text). Callers build costly text only when <see cref="Enabled"/>.</summary>
    public static void Write(string text)
    {
        if (s_path is null)
        {
            return;
        }

        string line = $"{DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)} app  {text}{Environment.NewLine}";
        lock (s_lock)
        {
            try
            {
                using var stream = new FileStream(s_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                byte[] bytes = Encoding.UTF8.GetBytes(line);
                stream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Diagnostics must never change what the app does.
            }
        }
    }

    /// <summary>
    /// The UI thread's own state of the modifier keys (GetKeyState, which Control.ModifierKeys
    /// reads), plus Control.ModifierKeys and whether WinForms' ToolStrip menu mode is on.
    /// </summary>
    public static string KeyState()
    {
        static string Key(string name, int vk) =>
            $"{name}={((GetKeyState(vk) & 0x8000) != 0 ? "DOWN" : "up")}";

        return $"ModifierKeys={Control.ModifierKeys}; thread key state: {Key("Shift", 0x10)} {Key("Ctrl", 0x11)} " +
            $"{Key("Alt", 0x12)} {Key("LWin", 0x5B)} {Key("RWin", 0x5C)}; menu mode={MenuMode()}";
    }

    /// <summary>Where Win32 keyboard focus is on this thread, as "form/control" names.</summary>
    public static string FocusDescription() => Describe(GetFocus());

    /// <summary>A window handle as "form/control" names when it is one of the app's controls.</summary>
    public static string Describe(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return "nothing";
        }

        Control? control = Control.FromChildHandle(hwnd);
        if (control is null)
        {
            return $"window 0x{hwnd:X}";
        }

        Form? form = control.FindForm();
        string name = string.IsNullOrEmpty(control.Name) ? control.GetType().Name : control.Name;
        return form is null || ReferenceEquals(form, control) ? name : $"{form.Name}/{name}";
    }

    /// <summary>WinForms' internal ToolStrip menu mode (keys then go to the menu), read by reflection; "?" if unknown.</summary>
    private static string MenuMode()
    {
        try
        {
            object? value = typeof(ToolStripManager)
                .GetNestedType("ModalMenuFilter", BindingFlags.NonPublic | BindingFlags.Public)?
                .GetProperty("InMenuMode", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?
                .GetValue(null);
            return value is bool inMenu ? (inMenu ? "ON" : "off") : "?";
        }
        catch (Exception ex) when (ex is TargetInvocationException or MemberAccessException or InvalidOperationException)
        {
            return "?";
        }
    }

    private static string? ReadPath()
    {
        string? path = Environment.GetEnvironmentVariable(EnvironmentVariable);
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    private static string MessageName(int msg) => msg switch
    {
        WmKeyDown => "WM_KEYDOWN",
        WmKeyUp => "WM_KEYUP",
        WmChar => "WM_CHAR",
        WmSysKeyDown => "WM_SYSKEYDOWN",
        WmSysKeyUp => "WM_SYSKEYUP",
        WmSysChar => "WM_SYSCHAR",
        _ => $"0x{msg:X}",
    };

    /// <summary>
    /// Sees every keyboard message the UI thread takes from its queue (also inside dialogs), before
    /// WinForms handles it; never filters any. Logs it, then applies the key isolation when on.
    /// </summary>
    private sealed class KeyMessageFilter : IMessageFilter
    {
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg is WmKeyDown or WmKeyUp or WmChar or WmSysKeyDown or WmSysKeyUp or WmSysChar)
            {
                Write(
                    $"took {MessageName(m.Msg)} wParam=0x{(long)m.WParam:X2} ({(m.Msg is WmChar or WmSysChar ? "char" : ((Keys)(int)(long)m.WParam).ToString())}) " +
                    $"lParam=0x{(long)m.LParam:X8} to {Describe(m.HWnd)}; focus on {Describe(GetFocus())}; " +
                    $"active form {Form.ActiveForm?.Name ?? "none"}; {KeyState()}");
            }

            if (s_chordMessage != 0 && m.Msg == s_chordMessage)
            {
                s_pendingChord = (int)(long)m.WParam & (ChordShift | ChordCtrl);
                Write($"chord hook: the next key-down is pressed with {ChordName(s_pendingChord)}");
                return true; // The test's own message: nothing else should see it.
            }

            if (m.Msg is WmKeyDown or WmSysKeyDown && s_pendingChord != 0 && !IsModifier((int)(long)m.WParam & 0xFF))
            {
                ApplyChord(ref m);
            }
            else if (IsolateKeys && m.Msg is WmKeyDown or WmSysKeyDown)
            {
                IsolateModifiers(ref m);
            }
            else if (m.Msg is WmKeyUp or WmSysKeyUp && s_chordHeld != 0 && ((int)(long)m.WParam & 0xFF) == s_chordKey)
            {
                ReleaseChord();
            }

            return false;
        }
    }

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetKeyboardState(byte[] keyState);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetKeyboardState(byte[] keyState);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string name);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
