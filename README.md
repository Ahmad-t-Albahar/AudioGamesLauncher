# Audio Games Launcher

A small, screen-reader-friendly launcher for portable audio games on Windows. It works with NVDA and the keyboard alone.

## Why I made this

A lot of audio games are portable. You extract each one into its own folder, and every time you want to play, you go to that folder and find the right exe file. With many games, that means jumping from one folder to another all the time.

I wanted one central place for all the portable games on my laptop, and an easy way to start them. That is why I created this launcher.

Some people might say you could just create shortcuts. This app is different. You set one central folder that holds all your games. When you add a new game to that folder and open the app, it scans the folder automatically and adds the game to your list. Then you just press Enter on it, or click it, and it launches. No shortcuts to make, and nothing to keep up to date by hand.

I decided to release it because I know others might run into the same problem I faced. This is version 1, built around my own games folder first, so please tell me if something does not work for you.

## What you need

- Windows 10 or 11, 64-bit.
- A folder that holds your portable games, one game per subfolder.

You do not need to install .NET or anything else. The download has everything built in.

## Getting the launcher

1. Go to the Releases page of this repository: https://github.com/Ahmad-t-Albahar/AudioGamesLauncher/releases
2. Under the latest release, download AudioGamesLauncher-win-x64.zip.
3. Unzip it to a folder you like. No installation is needed.

## Starting the launcher

Open the folder and press Enter on AudioGamesLauncher.exe. Windows may warn you that the program is not recognised, because it is new and not signed. If it does, choose "More info", then "Run anyway".

The first time, a welcome message opens. Press Enter, then choose your games folder. The launcher scans it and tells you what it found, for example "Found 18 games, 3 need confirming, 0 missing, 70 folders skipped." Focus ends in the games list.

If you start the launcher while it is already running, the window that is already open comes to the front.

## Using the window

The window has a filter box, the games list, and a status bar. Press Tab to move between the filter box and the list. Alt+F goes to the filter box.

In the games list:

1. Enter plays the selected game. It is started from its own folder, so it finds its sounds. The launcher stays quiet when it starts a game, so it does not talk over it.
2. Type a letter to jump to the next game that starts with it.
3. F2 opens Edit details: the name, the main program, other ways to start, the readme, the website, notes and older versions.
4. Delete removes the game from the list. It asks first, and its folder and files are not touched. A rescan adds it back.
5. The Applications key or Shift+F10 opens the game commands menu.

For the selected game, anywhere in the window:

- Ctrl+R opens the readme.
- Ctrl+W opens the website you entered in Edit details.
- Ctrl+O opens the game's folder in File Explorer.

Anywhere in the window:

- F5 rescans the games folder.
- Ctrl+M repeats the last message the launcher spoke.
- Alt+F4 closes the launcher.

The menus are Game (Alt+G), Library (Alt+L), Settings (Alt+S) and Help (Alt+H). Help has a Keyboard shortcuts window that lists every key, one per line.

If a command does not apply, for example Ctrl+R on a game with no readme, it is not greyed out. It tells you why, in plain words.

In NVDA, the status bar shows the latest message. To read it, press NVDA+End with the Desktop keyboard layout, or NVDA+Shift+End with the Laptop layout. Press the keys twice to hear it spelled out, or three times to copy it to the clipboard.

## Games that need confirming

When a game folder has several exes, the launcher ranks them and picks the best guess, but it marks the game "please confirm program". Press Enter on it. A short window lists the programs with the best guess selected. Press Enter to start the one you want. The launcher remembers your choice, so it asks only once. Escape cancels without starting anything.

## Folders that were skipped

Some folders don't contain a game you can launch. In my case, my Games folder had mods, HTML games and similar content. These folders are skipped, not hidden. Library, then Skipped folders (Alt+L, then S) lists each one with its reason. If a skipped folder really does hold a game, choose "Add anyway" and pick its program.

You can also add a game by hand with Library, then Add a game by hand (Alt+L, then A).

## Where the launcher keeps its data

In a folder called GamesLauncher inside your AppData folder. That is where the list, your changes and your settings are saved. To use another folder, set the environment variable GAMESLAUNCHER_DATA_DIR before you start it.

If a saved file is damaged and cannot be read, the launcher says so, keeps a copy of it next to the original, and starts with an empty list.

## Safety

- The launcher never moves, copies, renames, changes or deletes anything inside your game folders. The only things it writes are in its own data folder.
- A game is started only when you ask for it.
- It uses standard Windows controls only, and every control has a name that NVDA reads.
- After any window closes, focus goes back to the same game in the list.
- Only one copy runs at a time for a data folder, so two copies cannot overwrite each other's changes.

## Known limits

- One games folder at a time.
- No update checking or downloading yet. Games with a website entered in Edit details can open it with Ctrl+W.
- Zips and installers are not unpacked or installed. Only folders that already hold a game are listed.
- Games made for mainstream engines or the web, such as HTML games, are skipped unless you add them by hand.
- There is no installer. Unzip it and run it.

## Building and testing

You only need this if you want to change the launcher or build it yourself. Install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0 first.

- Run from the code: dotnet run --project src/GamesLauncher.App
- Build: dotnet build
- Tests that do not open windows: dotnet test tests/GamesLauncher.Core.Tests
- Everything, including the window tests: powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check.ps1

The window tests never appear on your screen and never take your keyboard. They run on a separate hidden Windows desktop, through tools/HiddenDesktopRunner, and they drive the launcher only through UI Automation and messages to its own windows.

## License

MIT. See the LICENSE file.
