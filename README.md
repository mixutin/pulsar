# Pulsar

A home for your older console games on Windows. Pulsar finds your own game files, works out which console they're for, gets the emulators they need, and starts them with one press. It works from the couch with a controller too.

![The library in Pulsar, with made-up games](docs/library.png)

One small exe, free, no account, nothing extra to install. Made by Mixutin.

## What it does

- **Library.** Pick the folders with your games. Pulsar recognises 31 consoles by file type, header and checksum, and puts the discs of one game together. Search, filter by console, favourites, recently played and play time.
- **Emulators.** Finds the ones you already have. Installs, updates and removes the rest from their makers' own release pages.
- **Playing.** One default emulator for each console, and another one for a single game if you like. If a console needs a BIOS or firmware file, Pulsar says which one and where it goes.
- **Saves.** Backed up after you play, as ordinary zip files, and easy to bring back.
- **Controller.** Everything works without a mouse. F11 makes it full screen with bigger covers.

## How it treats your files

- It only reads your game folders. It never moves, renames or deletes a game.
- There are no games, BIOS files, firmware or keys in Pulsar, and it doesn't help to find any. Use copies of games you own.
- Removing an emulator leaves its saves, BIOS files and changed settings where they are.
- Before old saves come back, the current ones are backed up.

## Emulators

| Emulator | For | Licence | How it gets here |
| --- | --- | --- | --- |
| [RetroArch](https://www.retroarch.com/) | NES, SNES, N64, Mega Drive, Saturn and many more | GPL-3.0 | libretro's server, no hash published. Cores are checked with the checksum listed there |
| [Dolphin](https://dolphin-emu.org/) | GameCube, Wii | GPL-2.0-or-later | dolphin-emu.org, no hash published |
| [PCSX2](https://pcsx2.net/) | PlayStation 2 | GPL-3.0 | GitHub, SHA-256 checked |
| [PPSSPP](https://www.ppsspp.org/) | PSP | GPL-2.0-or-later | GitHub, SHA-256 checked |
| [melonDS](https://melonds.kuribo64.net/) | Nintendo DS | GPL-3.0 | GitHub, SHA-256 checked |
| [mGBA](https://mgba.io/) | Game Boy, Color, Advance | MPL-2.0 | GitHub, no hash published |
| [Flycast](https://www.flyca.st/) | Dreamcast | GPL-2.0 | GitHub, SHA-256 checked |
| [RPCS3](https://rpcs3.net/) | PlayStation 3 | GPL-2.0 | GitHub, SHA-256 checked |
| [xemu](https://xemu.app/) | Xbox | GPL-2.0 | GitHub, SHA-256 checked |
| [DuckStation](https://github.com/stenzek/duckstation) | PlayStation | CC BY-NC-ND 4.0 | Link only, because of its licence. Pulsar uses it if you have it |

Pulsar contains none of these. Each one is downloaded over https when you ask for it. Some are packed as .7z, which Windows 11 can open by itself. On a Windows that can't, Pulsar sends you to the official page.

## Controller

| Button (Xbox / PlayStation) | Does |
| --- | --- |
| A / Cross | Play or choose |
| B / Circle | Back |
| X / Square | Page of the game |
| Y / Triangle | Favourite |
| LB RB / L1 R1 | Previous or next tab |
| LT RT / L2 R2 | Previous or next letter in the library |
| Start / Options | Menu |

PlayStation controllers need something like DS4Windows, which makes them look like Xbox ones.

## Names and covers

Full names come from [libretro-database](https://github.com/libretro/libretro-database) (CC BY-SA 4.0). Pulsar fetches whole lists, so nothing about your games is sent. You can turn that off.

Every game gets a cover drawn from its name. A picture with the same name next to the game is used instead, and so are covers your RetroArch already has. For real box art, put in your own free [IGDB](https://www.igdb.com/) key in Settings. Then the titles are sent to IGDB.

## Build

```powershell
.\build.ps1
```

This makes `build\Pulsar.exe`. It needs Visual Studio or its free Build Tools with the C# compiler. `.\build.ps1 -Test` also runs the tests: scanning, matching, launch commands, downloads, installs, saves and more. `.\test\ui.ps1` clicks through the finished app on a hidden desktop.

It's C# and WPF on the .NET Framework that comes with Windows, so it starts in about a second and has nothing to install.

Settings and the library are in `%LOCALAPPDATA%\Mixutin Pulsar`. To remove Pulsar, delete the exe and that folder. The emulators, their saves and the backups are in there too, so copy what you want to keep first.

## Not tested yet

- Windows 10
- A real controller (tested with a simulated one)
- Dreamcast, Xbox, PlayStation 1, 2 and 3 and Saturn games. Only the emulators' start and the BIOS messages were tested
- Covers from IGDB with a real key (tested with a stand-in server)

## Licence

[MIT](LICENSE). Console and emulator names belong to their owners, who have nothing to do with Pulsar.
