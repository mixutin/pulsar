# Pulsar

A home for your console games on Windows, from the NES to the PlayStation 4. Pulsar finds your own game files, works out which console they're for, gets the emulators they need, and starts them with one press. It works from the couch with a controller too.

![The library in Pulsar, with made-up games](docs/library.png)

One small exe, free and open source, no account, nothing extra to install. Made by Mixutin.

## Install

1. Get `Pulsar.exe` from the [releases](https://github.com/mixutin/pulsar/releases) and put it in a folder of your own.
2. Start it. Windows may say it doesn't know the app, because the exe isn't signed. Choose More info, then Run anyway. The release shows a SHA-256, and `Get-FileHash Pulsar.exe` tells you if yours is the same.
3. Pick the folder with your games, and press Play on one.

It needs 64-bit Windows 10 or 11. To remove it, delete the exe and `%LOCALAPPDATA%\Mixutin Pulsar`. The emulators it installed, their saves and the backups are in that folder too, so copy what you want to keep first.

## No piracy

**Pulsar does NOT support piracy.** Only play games you own and copied yourself. Pulsar has no games, BIOS files or keys in it. It won't get them for you, link to them or help you find them. It says so the first time it starts, and you can read it again in Settings.

![The first thing Pulsar says](docs/no-piracy.png)

## What it does

- **Library.** Pick the folders with your games. Pulsar recognises 36 consoles by file type, header and checksum, puts the discs of one game together, and knows games that are whole folders. Updates and extra content don't show up as games of their own. Search, favourites, recently played and play time.
- **Details.** What a game is about, when it came out, who made it, genre, players and region. The library can be sorted and filtered by them.
- **Emulators.** Finds the ones you already have. Installs, updates and removes the rest from their makers' own release pages.
- **Playing.** Press Play and the rest happens by itself: Pulsar gets the emulator if it's missing, sets it up for full screen and a controller, and starts the game. If something has to come from you, it says what, lets you pick the file, and goes on. You can choose another emulator for a console or for a single game.
- **Saves.** Backed up after you play, as ordinary zip files, and easy to bring back.
- **Controller.** Everything works without a mouse. F11 makes it full screen with bigger covers.

## How it treats your files

- It only reads your game folders. It never moves, renames or deletes a game.
- Two emulators can't start their games in place. Azahar installs a `.cia` first, and Vita3K a `.vpk`, so those games get a copy in the emulator's folder. Pulsar itself only keeps the small icon it finds in some games.
- An encrypted copy is shown as one. Pulsar doesn't decrypt anything.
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
| [Cemu](https://cemu.info/) | Wii U | MPL-2.0 | GitHub, no hash published |
| [Azahar](https://azahar-emu.org/) | Nintendo 3DS | GPL-3.0 | GitHub, SHA-256 checked |
| [Xenia Canary](https://github.com/xenia-canary/xenia-canary) | Xbox 360, still early | BSD-3-Clause | GitHub, SHA-256 checked |
| [Vita3K](https://vita3k.org/) | PS Vita, still early | GPL-2.0 | GitHub, SHA-256 checked |
| [shadPS4](https://shadps4.net/) | PlayStation 4, experimental | GPL-2.0-or-later | GitHub, SHA-256 checked |
| [DuckStation](https://github.com/stenzek/duckstation) | PlayStation | CC BY-NC-ND 4.0 | Link only, because of its licence. Pulsar uses it if you have it |

Pulsar contains none of these. Each one is downloaded over https when you press Install, or Play on a game that needs it. Some are packed as .7z, which Windows 11 can open by itself. On a Windows that can't, Pulsar sends you to the official page.

## What some consoles need from you

| Console | What | Where it comes from |
| --- | --- | --- |
| PlayStation 3 | System software, `PS3UPDAT.PUP` | [Sony's own page](https://www.playstation.com/en-us/support/hardware/ps3/system-software/), free |
| PS Vita | System software, a `.PUP` file | [Sony's own page](https://www.playstation.com/en-us/support/hardware/psvita/system-software/), free. Small homebrew often runs without it |
| PlayStation, PlayStation 2, Saturn | BIOS | Your own console |
| Xbox | Boot ROM, BIOS and a hard disk file | Your own console |

Which files work for the newer ones:

| Console | Files and folders |
| --- | --- |
| Wii U | `.wua`, `.wuhb`, `.rpx`, and folders with `code`, `content` and `meta`. Discs as `.wud` or `.wux` and downloads with a `title.tmd` are encrypted |
| Nintendo 3DS | `.3ds`, `.cci`, `.cxi`, `.cia`, `.3dsx`, decrypted |
| Xbox 360 | `.iso`, `.xex`, unpacked discs with a `default.xex`, and downloaded games with no file ending |
| PlayStation 3 | `.iso`, disc folders with `PS3_GAME`, and installed games |
| PS Vita | `.vpk`, app folders, and what's installed in Vita3K |
| PlayStation 4 | Unpacked game folders with an `eboot.bin` |
| Wii | `.iso`, `.wbfs`, `.rvz`, `.wad`, unpacked discs, and homebrew folders |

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

## Details and covers

![The page of a made-up game](docs/game.png)

Pulsar looks a game up in this order: checksum, serial number, exact name, and only then by title. A cartridge file with an unknown checksum may be a hack or a translation, so its number isn't trusted. A match by title alone says so on the page, and you can confirm it or pick the right one. Anything you write yourself stays, whatever is looked up later. It's all kept on your PC, so it works without internet.

The details come from what the game file says about itself, from libretro-database, and from Wikipedia and Wikidata for what's still missing. Wii U, Nintendo 3DS, PlayStation 3, PS Vita and Xbox 360 games also bring their own icon.

Every game gets a cover drawn from its name. A picture with the same name next to the game is used instead, and so are covers your RetroArch already has. For real box art, put in your own free [IGDB](https://www.igdb.com/) key in Settings.

## Privacy

Pulsar has no account, no ads and no tracking, and it has no server of its own. It never sends file names, folders, your user name or play time. Everything it contacts:

| Where | When | What it sends |
| --- | --- | --- |
| raw.githubusercontent.com | About once a month for each console you have games for | Only which list it wants, like "SNES". Nothing about your games |
| en.wikipedia.org, www.wikidata.org | When the lists don't know a game, or have no description and you open its page | The title and the console |
| api.github.com, github.com, dolphin-emu.org, buildbot.libretro.com | When you install or update an emulator, or press Check for updates | Which emulator or core |
| id.twitch.tv, api.igdb.com, images.igdb.com | Only if you put in your own IGDB key | Your key, the title and the console |

Like any website, these see your IP address, and Pulsar's name and version. The first two can be turned off in Settings, under "Look up names and details" and "Ask Wikipedia about the rest". Links to Sony, Microsoft and the emulators' own pages open in your browser when you press them. Pulsar doesn't check for updates of itself.

Your IGDB key is stored encrypted for your Windows account.

## Build

```powershell
.\build.ps1
```

This makes `build\Pulsar.exe`. It needs Visual Studio or its free Build Tools with the C# compiler. `.\build.ps1 -Test` also runs the tests: scanning, matching, details, launch commands, downloads, installs, saves and more. They make up their own game files and need no internet. `.\test\ui.ps1` clicks through the finished app on a hidden desktop. The version is in `release.json`.

It's C# and WPF on the .NET Framework that comes with Windows, so it starts in about a second and has nothing to install.

## What was tested

Installed by pressing Play, and seen running homebrew or test programs with an open licence: Wii U, Nintendo 3DS, PS Vita, PlayStation 3, PlayStation 4 and Wii. Xbox 360 only got as far as Xenia starting, because there was no open test program for it.

Not tested yet:

- Full screen in front of a real game on a real monitor. It was only checked on a hidden desktop
- Bought games for the consoles above. How well one runs is up to its emulator
- Windows 10
- A real controller (tested with a simulated one). In Azahar, pick yours once: Emulation, Configure, Controls, Auto Map
- The PS Vita system software
- Dreamcast, Xbox, PlayStation 1 and 2 and Saturn games. Only the emulators' start and the BIOS messages were tested
- Covers and details from IGDB with a real key (tested with a stand-in server)

## Credits and licences

Pulsar's own code is [MIT](LICENSE). It has no code from others in it, only what comes with Windows.

| What | Used for | Licence |
| --- | --- | --- |
| [libretro-database](https://github.com/libretro/libretro-database) | Names and details. It gathers the work of No-Intro, Redump, GameTDB, PlayStation DataCenter and others | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) |
| [Wikipedia](https://en.wikipedia.org/) | Descriptions, shortened, with a link to the page | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) |
| [Wikidata](https://www.wikidata.org/) | Dates, makers, genres | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) |
| [IGDB](https://www.igdb.com/) | Covers, details and pictures, with your own key | [Their terms](https://www.twitch.tv/p/legal/developer-agreement/) |

None of that data is in the exe. Pulsar gets it on your PC and shows where each part came from. The emulators and their licences are in the table above. RetroArch's cores are separate projects, and Pulsar shows a core's licence before it fetches it.

The pictures here show made-up games.
Console and emulator names belong to their owners, who have nothing to do with Pulsar.
