# AltGuard

AltGuard is a small Windows tool for Path of Exile 1 crafting. While you spam a crafting currency
(shift + left-click) on an item in your stash, it watches the item's stash slot and part of its tooltip.
When the item matches (the stash regex search highlights it) or when the information is stale or
unknown, it **swallows your physical left clicks** so you cannot craft past the result you wanted.

It does not automate anything. See [The "never sends input" guarantee](#the-never-sends-input-guarantee).

**Download:** [dist/AltGuard.exe](dist/AltGuard.exe) (needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)).

**New here?** Read the short player guide: [docs/USAGE.md](docs/USAGE.md). To put the project on GitHub, see [docs/GITHUB.md](docs/GITHUB.md).

## How it works

1. You type a regex into the stash search box (use a preset from the Presets tab, or poe.re output).
   Stash items matching the search are highlighted ("LIT"); others are dimmed ("DIM").
2. AltGuard captures two small screen regions (BitBlt, no game access): the item's slot and part of its
   tooltip. The slot is classified as LIT, DIM or UNKNOWN by comparing it to two samples you calibrated.
3. A low-level mouse hook (`WH_MOUSE_LL`) passes your click only when the gate is OPEN. After a passed
   click the gate waits for the server update: a brief LIT flash (or, as a backup, a stable tooltip
   change) means "the update arrived", **not** a match. A **match is LIT held for at least the match
   hold time**. On a match the gate LOCKS and swallows clicks for the match pause (`MatchLockMs`, default 1200 ms, just long enough to notice), then clicks pass again until the slot reads non-match, when the guard re-arms by itself.

BitBlt was chosen over Desktop Duplication: for two tiny regions it has lower setup cost, needs no
device-lost handling, and costs roughly 1-3 ms per region.

## Build and publish

Requirements: .NET 8 SDK or newer (SDK 9 works; target is net8.0), Windows 10/11.

```
dotnet build AltGuard.sln -c Release
dotnet test AltGuard.sln -c Release
dotnet publish src/AltGuard -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

This produces `publish\AltGuard.exe` (needs the .NET 8 Desktop Runtime installed). A self-contained
variant that needs no runtime:

```
dotnet publish src/AltGuard -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish-sc
```

Configuration is stored in `altguard.json` and the decision log in `altguard.log`, both next to the exe.

## First-time setup

Run the game in **windowed or borderless windowed** mode and open your stash. Start AltGuard, then press
**F8** in the game (or click **Start setup**). Instructions appear on a small overlay next to your cursor;
press F8 again after each step. F7 cancels the setup and restores your previous settings.

1. **Find the slot.** Right-click your crafting orb to pick it up, hover the item in your stash, press F8.
   AltGuard looks for the item's slot around the cursor. If it says it could not find it, make sure the
   orb is on your cursor and the item is hovered, then press F8 again.
2. **Item lit.** Type a word from the item's name into the stash search so the item lights up. Keep
   hovering with the orb and press F8. The overlay shows "Sampling... hold still" for about a second and a half.
3. **Item not lit.** Type `zzz` into the search so the item no longer matches. Keep hovering and press F8.
   AltGuard checks that the two samples are clearly different. If not (for example "LIT and DIM look the
   same"), it explains why and takes you back to step 2.
4. **Finish.** Paste your regex into the stash search (use **Copy** on the Presets tab) and press F8.
   The overlay says "Setup complete - press F6 to arm". If your item already matches it adds
   "(your item already matches!)". AltGuard never arms by itself.

The hotkey names above are the defaults; the overlay always shows the keys you configured.
Until setup is complete, pressing the Arm hotkey only shows "Not set up yet - press F8".
One setup works for any item in that stash slot position.

The **tooltip band is set automatically** in step 1: PoE draws the tooltip of a hovered stash item directly above
the item, with its mod lines just above the slot, so AltGuard watches a 300x120 px band centred on the slot and
ending 4 px above it (clamped to the screen). If the item is at the top of the screen it uses the band to the
right of the slot instead (or to the left when there is no room on the right). Step 4 checks that the band can be
read. Profiles from older versions without a tooltip region get the band filled in on start. You can still
override it under **Advanced calibration**. The tooltip change is a first-class "the server update arrived"
signal next to the brief LIT flash: the game draws the held currency sprite at the cursor, which sits on the item
(inside the slot), not in the band, so small mouse movements do not affect it. Moving the mouse off the item hides
the tooltip and counts as a change; that is safe, because the slot must still read DIM for the confirm frames plus
the settle floor before the gate opens, and a hidden tooltip with no real update is still reported.

Optional later tuning: if you see false matches or timeouts, use **Measure flash** (Advanced calibration) to
measure how long the update flash lasts and apply the suggested match hold time.

## Advanced calibration

The **Advanced calibration** tab keeps every manual control (the wizard produces the same data):

1. Choose or add a profile.
2. **Select slot region**: after the countdown (default 3 s, hover the item during it) the screen
   freezes; drag a rectangle around the whole slot **including its thin frame**, with a few px margin
   outside it. Enter or releasing the mouse confirms.
3. **Select tooltip region** (optional): same, but drag over the mod lines of the item tooltip (hover it
   during the countdown so the tooltip is visible). This enables the backup update signal.
4. **Sample LIT**: set the stash search to a regex that matches the item, keep hovering the item and press
   the button. After the countdown the tool records every frame for `SampleDurationMs` (default 1.5 s) and
   keeps the mean plus the per-pixel min and max, so the slow brightness pulse of the border is captured.
   Keep hovering and holding the orb until the countdown and sampling finish (the button shows "Sampling...").
5. **Sample DIM**: set the search to something that does not match (for example `zzzz`) and sample again,
   **in the same hover state as the LIT sample**. **Take both samples in the crafting condition**: with the
   currency picked up on the cursor (right-click the orb; holding Shift is fine) AND hovering the item. The
   game draws a border on valid target items while currency is held, so it is present in both samples and
   only the pixels that differ (match colour vs currency colour) end up in the mask.
6. Check the readout: it should say mask mode `border` with a sensible pixel count and a separation of 8 or more.
   Tick **Show mask** to see the pixels used (magenta). Any other mode, or a low separation, triggers a
   warning: reselect the whole slot including its frame, and resample with the same hover state.
   The readout also shows the **envelope overlap**: the percentage of mask pixels where the LIT and DIM
   ranges (including `EnvelopeMargin`, default 4) overlap. Above 10 % it turns red with "pulse overlaps
   match/non-match - resample or lower EnvelopeMargin".
   The **Stability (3 s)** line shows, over the last 3 seconds of frames, the minimum confidence, the maximum
   best distance and the number of UNKNOWN frames. Before crafting, hover the item with the orb held for a few
   seconds and check that unknown is 0. If not, raise `SlotTolerance` a bit or resample with a longer
   `SampleDurationMs`.

How detection works: a search match draws a thin orange border just inside the slot frame; a non-match has
none. AltGuard compares your LIT and DIM samples, keeps only the pixels that differ strongly (`MaskDelta`)
and lie on long straight rows or columns (`LineFraction` of the width or height), i.e. the border.
Only those pixels are compared at run time, so the item art and the hover background are ignored. If no
border is found it falls back to all differing pixels (`diff`), then to the whole region (`full`, usually UNKNOWN).

7. **Measure flash**: toggle it on (it arms automatically with a longer hold) and click the item roughly 5
   times with a non-matching search. Each flash duration is listed. Press **Apply suggestion** to set the
   match hold time (max flash + margin + two poll intervals, rounded up to 10 ms).

## Crafting flow

1. Copy a preset (Presets tab, **Copy**) and press Ctrl+V into the stash search box. Presets longer than
   250 characters are shown in red because the search box truncates them.
2. Hover the item, then press the Arm hotkey (default F6). The status turns green "ARMED - OPEN".
3. Shift+click your currency. Each passed click turns the status to WAITING and then SETTLING while the
   flash plays, then back to OPEN.
4. When the item matches, the status turns orange-red "MATCH" (with a sound), further clicks are swallowed and a countdown bar shows the remaining match pause.
5. After the match pause (`MatchLockMs`, default 1200 ms) the state becomes "MATCH RELEASED": clicks pass again. Once the slot reads DIM for `ConfirmFrames` consecutive frames (you changed the search or crafted the item away) the guard re-arms by itself ("re-armed: slot dim"), and a slot that is still lit when re-arming locks again. While the slot stays lit, clicks keep passing, so stop clicking. Set `MatchLockMs` to 0 to keep the old permanent lock until you unlock (F7 or the unlock mouse button). Pressing Unlock during the lock releases it at once. After a fault, Unlock re-arms directly, and if the item is lit when it re-arms the gate goes to MATCH RELEASED (you already acknowledged it) instead of locking again. The Arm hotkey disarms in every armed state, including MATCH RELEASED.
6. If clicks always end in "No change seen after click", use **Record next 5 clicks** (see below).

## Click recorder (diagnostics)

If clicks always end in "No change seen after click", open **Advanced calibration**, press **Record next 5 clicks**,
arm, make 5 non-matching clicks and send the debug folder. For 1 s after each of the next 5 passed clicks AltGuard
saves every captured slot frame, every tooltip frame and a larger area around the slot (slot plus 60 px on each
side) as PNGs to `debug\click_<n>_<time>` next to the exe (`slot_`, `tooltip_`, `area_` + frame number + ms since
click), plus `frames.csv` (frame, msSinceClick, slotClass, confidence, dLit, dDim, changeScore, state). The status
line shows "Recording click 2/5..." and "Saved to debug\" when done; **Open debug folder** opens it. The copies happen
after the gate has processed each frame and the PNGs are written on a background thread, so recording never
delays the gate. The area is captured only while recording.

## Hotkeys (configurable in Settings)

The Settings tab has a quick panel on the left (match pause slider, unlock mouse button, game-active guard, sound options) and the property grid on the right; the grid's basic view shows hotkeys, overlay, match hold and timeout, and "Show advanced settings" shows everything else. Changes take effect on **Save**.

| Key | Action |
| --- | --- |
| F6 | Arm / disarm |
| F7 (or the unlock mouse button, default Right-click) | Unlock (from a match lock: releases it now; from a fault: re-arms and, if the item is lit, goes to MATCH RELEASED); cancels the guided setup while it runs. The mouse button only counts while MATCH or BLOCKED shows and the cursor is over the guarded slot |
| F8 | Start the guided setup / advance to the next step |
| F9 | Toggle the overlay |
| Shift+R (`HotkeyPresets`) | Open / close the preset list next to the cursor (see [Tray, window and preset list](#tray-window-and-preset-list)) |

**Shift+R is taken by AltGuard while it runs.** The key combination is registered system-wide (`RegisterHotKey`), so the game (and every other program) does not receive it as long as AltGuard is running. If you need Shift+R in the game, change `HotkeyPresets` in Settings to something else (for example `Ctrl+Shift+P`).

## State colours

| State | Colour |
| --- | --- |
| DISARMED | gray, clicks pass |
| ARMED - OPEN | green, next click passes |
| WAITING / SETTLING | yellow, clicks swallowed |
| LOCKED - MATCH | orange-red, clicks swallowed for `MatchLockMs` (countdown bar), or until Unlock when it is 0 |
| MATCH RELEASED | gold, clicks pass; re-arms when the slot reads DIM for `ConfirmFrames` frames |
| PAUSED - window closed | grey, no overlay badge; clicks away from the item pass (see [Auto-pause](#auto-pause-stash-closed)) |
| IDLE (arming with an unreadable slot, or an unreadable fault) | grey, clicks near the item swallowed (clicks elsewhere pass); hover the item with your orb to resume, no timeout and no error |
| BLOCKED (timeout / stale capture) | red, clicks swallowed until the gate recovers or you Unlock |

The overlay badge looks like a stash cell: near-black panel (#0c0b09), 1 px dark-bronze border (#5c4a2a, gold for MATCH), opacity 0.92, an uppercase serif word ("Fontin SmallCaps" if installed, else "Palatino Linotype", else "Georgia") and a small state diamond. It is as wide as the guarded slot (clamped to 64-140 px) and about 20 px tall at 96 DPI, and with `BelowSlot` it is centred under the slot (in the empty gap below the currency slot). Words: OPEN (green), WAIT (amber: arming, waiting, settling), MATCH (gold with a countdown bar while locked, a calm gold ring after the release), IDLE (muted grey: arming with an unreadable slot, or an unreadable fault) and BLOCKED (red: timeout or stale capture). While PAUSED the badge is hidden (the stash is closed, so it would float over the game world). It is click-through, never takes focus and never overlaps the capture regions.

## Auto-pause (stash closed)

**Clicks away from the item always pass.** In every armed state a left click outside the *danger zone* (the slot rectangle, which spans the whole hovered item, grown by half its smaller side, at least 8 px, on every side) passes without touching the gate: menus, trade, other stash items and the world keep working. Only clicks near the item are gated. Without a known slot every click counts as near the item (fail closed).

While the stash is closed the gate would still sit in IDLE and gate clicks near the item's old spot. Auto-pause fixes that with a **window anchor**: a small box you drag over a part of the stash (or inventory) window frame that never changes, for example its top border. Set it in **Advanced calibration -> Window anchor -> Set window anchor...** (it uses the same countdown and region picker as the slot, then records the box for `SampleDurationMs` as a per-pixel min/max envelope, like the slot samples). **Clear** removes it. The anchor belongs to the calibration profile, like the slot.

Settings: `PauseWhenWindowClosed` (Behavior, default on), `PauseDelayMs` (Timing, default 500) and `PauseHoverSettleMs` (Timing, default 100). With no anchor set, or the setting off, nothing changes.

- **Reading the anchor.** A frame counts as Present when at least 90 % of the anchor pixels are inside the recorded envelope widened by `EnvelopeMargin`, Absent at 50 % or less, and Ambiguous in between. Ambiguous counts as Present: only a clear Absent can pause.
- **Extra capture only when needed.** The anchor costs one more BitBlt (each one waits for vsync). It is captured only when the previous frame's slot read Unknown, or while paused. While you hover the item and craft, nothing extra is captured, so crafting speed is unchanged.
- **Entering PAUSED.** From ARMING (including IDLE), OPEN, LOCKED, RELEASED or BLOCKED, when for at least `PauseDelayMs` every frame has the slot Unknown and the anchor Absent. Any other frame restarts the count. WAITING, SETTLING and a click in flight never pause; a fault they cause can pause later. The log says "window closed".
- **Clicks while PAUSED.** Clicks outside the *danger zone* pass. The zone is the slot rectangle grown by half its smaller side (at least 8 px) on every side. Inside the zone a click passes only if a frame captured after the cursor last moved there plus `PauseHoverSettleMs` still showed the slot Unknown with the anchor Absent. The game needs a few frames to draw the hover highlight, so a click right on the item's spot is held for about 0.1 s after the cursor arrives. If the cursor jumped in without a recorded move, the click time counts as the arrival (the click is held). A held click and its button-up are both swallowed and counted. The hook's mouse-move handling is a rect check and one timestamp write, only while paused. The unlock mouse button is not swallowed while paused, and the Unlock hotkey does nothing.
- **Leaving PAUSED.** To ARMING (never straight to OPEN, and never as an "unlocked fault"): as soon as any frame reads the slot (not Unknown), or the anchor is Present/Ambiguous for `ConfirmFrames` frames in a row. The normal arming rules then read the slot, so a lit item still locks. Disarm works as in every state.

## Unlock mouse button, game-active guard and match sound

**Unlock mouse button** (`UnlockMouseButton`: None, Right, Middle, XButton1, XButton2; default Right). Works like the unlock hotkey (F7). The button is swallowed, and an unlock requested, **only** when all of these hold: the gate is MATCH (Locked) or BLOCKED (Fault), the cursor is over the guarded slot rectangle, the click lands on the Path of Exile window, and the game is the active window. The matching button-up is always swallowed as well (even if the state changed in between), so the game never sees an unpaired button. In every other case (disarmed, open, waiting, IDLE, released, cursor elsewhere, other windows) the button passes normally, so right-clicking currency in your inventory keeps working. The hook does not touch the UI directly: it posts a private message to AltGuard's own main window, which then runs the same code as F7. The unlock hint (for example "F7 / Right-click") is shown wherever the unlock key is mentioned.

**Guard only while Path of Exile is active** (`GuardOnlyWhenGameActive`, default on). The mouse hook lets left clicks pass without any gate check while Path of Exile is not the foreground window (the gate itself keeps running and the overlay stays). "Game active" is decided only from the foreground window's class name (`POEWindowClass`, or the `PoeWindowClass` setting) or, as a fallback, a title starting with "Path of Exile", plus the owner process id of the window to recognise AltGuard's own windows (main window, overlay, dialogs), which always count as "not the game". The game process is never opened. A foreground-change notification (`SetWinEventHook`, out of context, delivered to AltGuard's own UI thread) updates a volatile flag; it is also checked at start, when arming and once per second. If the foreground window cannot be determined, the game counts as active (blocking is the safe side).

**Match sound.** `MatchSoundEnabled` (default on), `MatchSoundFile` (empty = built-in) and `MatchSoundVolume` (0-100, default 60). The sound plays once each time the gate enters Locked (not on Released, not repeatedly), on the UI thread, never on the engine or hook thread. The built-in sound is a short two-tone chime synthesized as a 16-bit PCM WAV in memory (amplitude scaled by the volume) and played with `SoundPlayer`. A custom file (.wav and .mp3; .ogg when Windows' MCI can play it) is played through winmm `mciSendString` at the chosen volume; the **Browse...** dialog starts in the current sound's folder (or the Windows default) and accepts any .wav or .mp3, such as a loot filter alert sound. A missing or unplayable file falls back to the built-in chime and is logged once. **Test sound** plays the current choice.

## Tray, window and preset list

**Tray icon.** AltGuard always shows a notification-area icon while it runs: a small diamond drawn at runtime, grey = disarmed, green = open, amber = waiting/settling, gold = match (locked or released), red = blocked, hollow muted = idle. The tooltip reads "AltGuard - <state>". The icon is redrawn only when the state changes. Double-click it to bring the window back; the right-click menu has **Show**, **Arm / Disarm** (the text follows the state), **Presets...** (opens the preset list at the cursor) and **Exit**.

**Window settings** (Settings tab, quick panel "Window and tray", and the property grid):

| Setting | Default | Meaning |
| --- | --- | --- |
| `CloseToTray` | on | The X button (and Alt+F4) hides the window to the tray instead of exiting; use **Exit** in the tray menu to quit. Windows shutdown / logoff and the tray Exit always close AltGuard cleanly. The first time the window is hidden a balloon says "AltGuard is still running in the tray" (`TrayHintShown` remembers it) |
| `StartMinimized` | off | Start hidden in the tray |
| `ArmOnLaunch` | off | Arm at startup when the active profile is set up and fits the current screen (see the setup check below) |
| `WindowBounds` / `WindowMaximized` | remembered | Window position and size are saved on hide/exit and restored at the next start, only if the saved rectangle still overlaps a connected screen |

**Preset list popup.** `HotkeyPresets` (default **Shift+R**) toggles a compact list of all presets next to the cursor: the name, and a truncated regex in muted text below it. **One left click on a row copies that preset's regex to the clipboard**, closes the list and shows "Copied: <name>" on the overlay; paste it into the stash search yourself. The clipboard is written only by that click (a few retries if another program holds it); with no presets the list says "No presets - add them in the Presets tab".

- It does not take focus from the game: the window is created `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`, shown without activation, and answers `WM_MOUSEACTIVATE` with `MA_NOACTIVATE`. Game and foreground state are untouched.
- It closes after a click, when the hotkey is pressed again, when the cursor has stayed more than 40 px away from it for about 0.4 s, or when the window closes. Long lists use several columns (no scrolling, so no mouse wheel is needed).
- It is placed right/below of the cursor, clamped to that screen's working area, and never within 8 px of the guarded slot or the tooltip band; if that spot is not free it tries the other cursor quadrants, then the four sides of the slot, then the screen corners (top-left first). It is excluded from screen capture when Windows allows it.
- Because AltGuard owns the hotkey, the game does not receive it (see the note under Hotkeys).

In the main window's Presets tab, a single click on a row copies its regex as well; double-click (or the **Edit** button) edits it.

## Setup check

Each profile records the virtual-screen resolution and the system DPI it was set up on (`ScreenWidth`, `ScreenHeight`, `Dpi`, stored when setup finishes, when a slot region is selected and when a sample is taken). Profiles from older versions have no record; they are assumed valid and get stamped on their first successful arm.

- **On startup and when arming**: if the active profile's record differs from the current screen, AltGuard looks for another calibrated profile recorded for this screen and switches to the first one found ("Switched to profile <name> for <w>x<h>"). If none fits it does not arm and shows "Screen changed (<old> -> <new>) - re-run setup (F8)" in the status card and on the overlay (the F8 text follows `HotkeyCalibrate`).
- **While running**: a display settings change (`SystemEvents.DisplaySettingsChanged`) that makes the profile stop fitting disarms the guard (or switches the profile as above, still disarmed) and shows the same message.
- **Moved stash**: while armed, if the cursor stays inside the guarded slot and the slot keeps reading Unknown (IDLE) for 8 s, the status card and overlay show "The slot doesn't look like the calibrated one - stash moved? Re-run setup (F8)" once per idle episode. The gate itself is not affected.

## Settle rule, capture and overlay

**One capture per frame.** The slot and tooltip regions are captured with a single BitBlt of their bounding box and
copied into two reused buffers (each BitBlt waits for vsync, two of them doubled the frame time). If the bounding box is
more than 4x the two areas it falls back to two captures. The log shows `capture fps N` every 5 s while armed.

**Our windows are never captured.** The overlay, main window and preset dialog call
`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` (Windows 10 2004+; it only configures our own windows). The log
says whether it worked. If it did not, nothing changes: the overlay is also always placed outside both capture regions.

**Overlay.** The compact badge described under State colours (OPEN, WAIT, MATCH, IDLE, BLOCKED). The full fault reason is on the main window status line (also as its tooltip).
`OverlayPosition` (Settings): `BelowSlot` (default), `LeftOfSlot`, `RightOfSlot`, `ScreenTopLeft`. The badge is placed at
that anchor; if it would intersect the slot or the tooltip band (each inflated by 8 px) or leave the screen, the anchors
are tried in the order Below, Left, Right, ScreenTopLeft, and if none fits the badge is hidden. The setup instruction
panel follows the same rules (before the slot is known it sits next to the cursor, still avoiding known regions).

**Settle rule after a click.** The gate reopens only when all hold:
1. an update was seen (the tooltip changed versus the pre-click baseline, or the LIT flash);
2. the tooltip was unchanged frame to frame for `TooltipStableFrames` (default 2) consecutive frames;
3. the slot read DIM for `ConfirmFrames` consecutive frames, counted only after the latest tooltip change
   (a tooltip change resets the count);
4. at least the settle floor passed since the first tooltip change: `max(TooltipSettleMs, ObservedHighlightLagMs + 60)`;
   `TooltipSettleMs` defaults to 40 and `TooltipStableFrames` to 2 (tuned from real logs: the stash highlight changed in the same frame as the tooltip). Older configs still on the previous defaults (250 ms, or 80 ms / 3 frames) are migrated once; values you set yourself are kept.
   A tooltip "change" is any change of at least `ChangeThresholdPercent` (default 0.05 %, about 18 pixels of the 300x120 band, luma difference > `ChangePixelDelta` 24). Rerolls that keep the same mods only change a few digits (0.2-1 % of the band in real logs), which the old 2 % default missed and blocked as "No change seen". Before a click the band reads exactly 0 %, so the low threshold adds no false changes. A roll that is pixel-identical (same mods and values) still cannot be seen and still ends in "No change seen" (blocked; press Unlock).

A LIT flash followed by DIM must still satisfy 2-4; the "flash ended, open immediately" shortcut remains only for
profiles without a tooltip region. A match is still LIT held for `MatchHoldMs`.

**Learned highlight lag.** When a match is reached through the tooltip path the gate measures the time from the first
tooltip change to the first LIT frame and keeps the maximum in the profile (`ObservedHighlightLagMs`, saved in
altguard.json). It is never lowered automatically; **Reset learned lag** (Advanced calibration) sets it to 0.
The log shows `highlight lag Nms (floor now Mms)`.

**Timing line.** One line per resolved click: `timing: tip+140ms stable+190ms lit- open+205ms`, all relative to the click
(`-` = did not happen; `[match]` or `[timeout]` is appended when the gate did not reopen). Use it to tune.

## Troubleshooting

- **Exclusive fullscreen**: BitBlt returns black, so the slot is always UNKNOWN. Use windowed or borderless.
- **UI scale, resolution, window position or stash tab layout changed**: recalibrate (regions are absolute screen coordinates). AltGuard notices a resolution/DPI change itself, see Setup check.
- **Window gone after clicking X**: it is in the tray (`CloseToTray`); double-click the icon, or turn the option off.
- **The stash tab must be the active one** and the **search box must keep the regex**, otherwise nothing lights up.
- **HDR, colour filters, overlays or colour-altering software** change pixel colours; recalibrate with them on.
- **A software cursor drawn over the slot** changes the capture; move it off the sampled area or crop the region.
- **Clicks are never swallowed**: check `Settings > PoeWindowClass` (default `POEWindowClass`) or disable `GateOnlyOnPoeWindow`.
- **Clicks pass although armed**: with `GuardOnlyWhenGameActive` (default on) the guard only works while the foreground window has class `POEWindowClass` (or a title starting with "Path of Exile"). Alt-tab back to the game, or turn the option off.
- **Badge says IDLE**: the slot reads Unknown (item not hovered, orb not on the cursor, or the capture is unreadable). Clicks near the item stay blocked (clicks elsewhere pass); hover the item with your orb and the guard resumes by itself.
  The header shows `[HOOK NOT INSTALLED]` if the mouse hook failed.
- **Always UNKNOWN**: raise `SlotTolerance`, lower `MinConfidence`, or resample with better separation.
- **Always LIT / always UNKNOWN**: the samples were taken without currency on the cursor; resample while holding the orb.
- **Mask mode is not `border`, or separation is low**: reselect the slot including its frame; lower `MaskDelta`
  (default 60) if the border is faint, or lower `LineFraction` (default 0.7) if the border is only partly visible.
- **Hotkey fails to register**: another program owns it; change it in Settings.

## Log file

`altguard.log` (tab-separated, rotated at 1 MB to `altguard.log.1`) records every state transition, every
flash duration, swallowed clicks, and each frame while arming, waiting, settling or faulted:
`time  monotonic-ms  state  slot  confidence  change-score  message`. The Log tab shows the latest entries.

## Safety decisions

Everywhere there is a choice between blocking and allowing, AltGuard blocks.

- A passed click that is not followed by a visible update within the timeout puts the gate in Fault
  (timeout). It keeps swallowing and only returns after a confirmed update or you press Unlock.
- If the newest capture is older than the stale limit (default 250 ms), clicks are swallowed
  (the engine stalled, a capture hung, or the engine thread died).
- Reopening needs a stable tooltip, DIM frames after the last tooltip change and the settle floor (see Settle rule); the floor can only grow automatically.
- AltGuard's own windows are excluded from capture and the overlay is never placed over the slot or tooltip regions, so it cannot create an update signal.
- Unknown slot readings (unreadable capture, ambiguous colours, size mismatch) block, in every state.
- Clicks arriving while a previous click is still being resolved are swallowed; only one click can pass per OPEN period.
- A click is judged by timestamps: frames captured before the click are ignored.
- An unexpected LIT while OPEN blocks immediately.
- A flash is never treated as a match: only LIT held for the match hold time locks, and a LIT that persists keeps the gate closed either way.
- A match blocks clicks for `MatchLockMs`, then clicks pass until the slot reads non-match again, at which point the guard re-arms; 0 restores the permanent lock until you press Unlock. Unlock during the lock releases it at once. Re-arming while the slot is still lit locks again. Unlock after a fault re-arms; if the slot is then lit it goes to MATCH RELEASED (user override) instead of locking again.
- Clicks in MATCH RELEASED pass without the stale-frame check, exactly like DISARMED; the guard blocks again as soon as it re-arms and finds a match.
- The mouse-up always mirrors the mouse-down decision, so the game never sees an unpaired button state.
- Measure mode raises the effective match hold (to the lesser of 1000 ms and timeout minus 100 ms) so a long flash can never be mistaken for open.
- An engine crash or unhandled exception puts the gate in Fault and keeps swallowing until you disarm. If the whole process dies the hook disappears with it and clicks pass (the OS limits what a process can do after death).
- The hook callback allocates nothing, takes no locks, and does no logging; all capture, classification and logging run on the engine thread.
- Overlapping envelopes or zero distances to both samples (a frame inside both the LIT and DIM ranges) read as UNKNOWN.
- A frame within `SlotTolerance` of LIT is never reported as DIM: it is LIT if it is closer to LIT, otherwise UNKNOWN, so a pulsing match border cannot read as a non-match.
- Calibration is required before arming: arming with no samples is refused.
- Arming never times out into a fault: while the slot reads Unknown the gate stays in Arming (shown as IDLE) and keeps blocking clicks. An unreadable slot while OPEN also goes back to Arming (IDLE) instead of an error.
- Unlocking from a fault is a user override: if the item is lit when the gate re-arms it goes to MATCH RELEASED (clicks pass, re-arms on DIM) instead of locking again, so the unlock cannot immediately re-lock. Every other way into Arming (arming, re-arming after a release) still locks on a held LIT.
- The unlock mouse button is swallowed only while MATCH or BLOCKED shows and only over the guarded slot (and its button-up is swallowed too); in every other state it passes untouched. Pressing it never sends anything to the game: it only posts a message to AltGuard's own window.
- The foreground check uses only the window class, caption and owner process id of the foreground window (never opening any process). Unknown means game active, so it fails closed.
- IDLE still blocks clicks near the item (only the label differs from a fault). Clicks away from the item pass in every state.
- Auto-pause only ever lets clicks through when the slot reads Unknown AND the window anchor is clearly Absent for `PauseDelayMs`; a readable slot, an unclear anchor (Ambiguous) or a failed anchor capture never pauses. Near the item, paused clicks need a confirming frame captured after the cursor rested there (`PauseHoverSettleMs`), and the first readable slot or returning anchor re-arms the guard.

## The "never sends input" guarantee

AltGuard never sends input to the game or any other window. There is no `SendInput`, `mouse_event`,
`keybd_event`, `PostMessage`/`SendMessage` to foreign windows, no memory reading, no packet capture and no
automation of any kind. It only:

- copies pixels from two small screen regions with `BitBlt` (and one screenshot of the screen while you drag a region),
- swallows your physical left clicks (and, only while MATCH or BLOCKED shows and only over the guarded slot, the configured unlock mouse button) inside its own mouse hook callback,
- plays a sound file or the built-in chime on a match, and
- writes a regex to the clipboard when you press the Copy button.

The only messages it posts are `WM_QUIT` to its own hook thread when shutting down and a private unlock request (`WM_APP`+1) to AltGuard's own main window. The foreground check reads only the class name, caption and owner pid of the foreground window; the game process is never opened.
