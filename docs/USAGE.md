# Using AltGuard

A short guide for players. The [README](../README.md) has the full technical reference.

AltGuard stops you from clicking past a good roll. While you spam a crafting orb on an item in your stash,
it watches whether the stash search highlights the item and swallows your left-clicks on it when the item
matches. It never presses keys, clicks, or reads the game's memory. It only looks at a small part of the screen.

## Requirements

- Windows 10 or 11.
- The [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0), unless you use the self-contained build.
- Path of Exile in **windowed** or **borderless windowed** mode.

## Install

1. Download `dist/AltGuard.exe` from the repository: open the file on GitHub and use the download button.
   Put it in its own folder, for example `C:\Tools\AltGuard\`.
2. Run it. It creates `altguard.json` (your settings and calibration) and `altguard.log` in that folder.
3. Keep that folder when you update. Replace only `AltGuard.exe`.

## One-time setup (about 30 seconds)

Open your stash in the game and put the item you want to craft in its slot.

1. Pick up the orb (right-click it), hover the item, and press **F8**.
2. Type part of the item's name into the stash search so the item lights up. Keep hovering and press **F8**.
3. Type `zzz` into the search so the item is not lit. Keep hovering and press **F8**.
4. Paste your real regex into the search and press **F8**. The overlay says *Setup complete*.

The overlay next to your cursor guides you through each step. **F7** cancels the setup.
You only need to do this again if your resolution changes or the stash moves. AltGuard tells you when.

## Crafting

1. Press **Shift+R** in the game and click a preset. Its regex is copied. Paste it into the stash search with Ctrl+V.
2. Hover the item with the orb held and press **F6** to arm.
3. Shift+click as usual. A small badge under the item shows the state:

| Badge | Meaning | Your clicks |
| --- | --- | --- |
| **OPEN** (green) | Ready for the next click | pass |
| **WAIT** (amber) | Waiting for the new roll | blocked |
| **MATCH** (gold, with bar) | Hit! A sound plays | blocked for about 1.2 s, then they pass |
| **IDLE** (grey) | You are not hovering the item | blocked; hover the item to resume |
| **BLOCKED** (red) | Nothing changed after a click, or the capture stalled | blocked; press **F7** or right-click the item |

4. After a MATCH, clicks pass again so you can move on. Once the item no longer matches, for example
   after you change the search or swap the item, AltGuard re-arms by itself.
5. Press **F6** again to disarm.

**Same roll twice:** if an orb gives exactly the same mods and values, nothing changes on screen and the badge
shows BLOCKED. Press **F7** or right-click the item to continue.

## Keys

| Key | Action |
| --- | --- |
| F6 | Arm / disarm |
| F7 or right-click on the item | Unlock (only while MATCH or BLOCKED shows) |
| F8 | Start setup / next setup step |
| F9 | Show / hide the badge |
| Shift+R | Preset list (one click copies the regex) |

All keys and the unlock mouse button can be changed on the **Settings** tab. While AltGuard runs,
the game does not receive Shift+R. Change it if you use that key in the game.

## Settings worth knowing

On the **Settings** tab:

- **Match pause** sets how long clicks stay blocked after a hit. 0 means until you press F7.
- **Match sound** can be on or off, at any volume. Pick a custom `.wav` or `.mp3` file, for example
  your loot-filter sounds from `Documents\My Games\Path of Exile`.
- **Only guard while Path of Exile is active** lets clicks in other windows always pass.
- **Tray:** close to tray, start minimized, and arm on launch.

## Presets

On the **Presets** tab, add a name and a regex for each craft you repeat. One click on a row copies the
regex, and double-click edits it. Regexes longer than 50 characters show in red, because the stash
search box cuts them off.

## Troubleshooting

- **IDLE all the time while hovering:** the stash probably moved or the resolution changed. Run setup again (F8).
- **BLOCKED after rolls that clearly changed:** use **Advanced calibration → Record next 5 clicks** and send the `debug` folder.
- **The badge covers something:** change **Overlay position** on the Settings tab, or hide it with F9.
- **Nothing happens when I click:** check that the badge isn't BLOCKED or IDLE. Press F6 to disarm and click normally.
