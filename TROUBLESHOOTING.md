# Troubleshooting

## How do I turn it on?

Run `TaskbarTune.exe` from the extracted release. Then open Spotify's Windows desktop app. A background TaskbarTune process must be running for **Follow Spotify** to work. Choosing **Quit** stops it; opening Spotify cannot restart an exited TaskbarTune process.

Enable **Start with Windows** from the widget's right-click menu for future sign-ins. Keep the EXE in the same folder after enabling startup, or toggle startup off/on after moving it.

## It says “nothing playing” while Spotify is playing

TaskbarTune needs Spotify to publish its media session to Windows. Version 0.4.0 adds periodic session discovery and recovery when the connection becomes stale after a restart or sleep.

1. Wait a few seconds after Spotify opens or changes tracks.
2. Check that the Spotify **desktop app** is running. A browser-only player is not supported by this fork.
3. If Spotify exposes a setting to show its desktop media overlay / media-key integration, ensure it is enabled. Names and availability vary by Spotify version.
4. Quit and reopen TaskbarTune. This reconnects the Windows media manager without restarting Spotify.
5. If it persists, include your app/Windows versions and a reviewed excerpt of `%APPDATA%\TaskbarTune\errors.log` in an issue.

A Windows media-session problem can affect title, artwork, progress, and playback controls together. A Spotify Web API login is not required to repair the normal local display.

## I can't find the widget

- Open Spotify; the default configuration hides TaskbarTune while Spotify is closed.
- Leave fullscreen apps on the widget's monitor; fullscreen detection hides the overlay.
- Make the taskbar visible if you use auto-hide.
- Look on the previously selected monitor. Dragging between monitors changes the saved taskbar selection.
- A crowded taskbar can make the player shrink or hide. Free some space or choose a different monitor.
- If reachable, right-click → **Reset to automatic position**.

If the saved position is unreachable, quit TaskbarTune and rename `%APPDATA%\TaskbarTune\settings.json` to `settings.backup.json`, then reopen the EXE. This resets appearance and monitor settings without deleting the separate encrypted authorization file. Keep the backup if you want to restore the old preferences.

## It won't move to another display

Drag the title/artwork or an empty surface, not a button or progress line. The pointer can cross negative coordinates and mixed-DPI display boundaries. On release, it docks to the taskbar on the pointer's monitor.

Windows must show a taskbar on that display. Enable the Windows taskbar option for all displays if you want to dock to a secondary monitor. When two taskbars already have widgets, dragging transfers the live instances while preserving one widget per selected taskbar.

## Queue selection takes a few seconds

Selecting a later queue row sends a sequence of **Next** commands. This intentionally preserves Spotify's existing playback context instead of starting a new one-song context. It skips intervening items and is not native queue reordering. Don't issue other playback commands while a selection is being processed; Spotify does not guarantee ordering across concurrent player commands.

## Shuffle, repeat, favorites, or volume look out of date

Some controls read Spotify's accessibility tree. Spotify may freeze or change that tree while minimized or after an update. Open its window and allow a few seconds for refresh. Unknown state is displayed neutrally. The optional **Save current track to library** action uses the Web API instead.

## Account-connected features fail

Follow [the Spotify connection guide](docs/spotify-setup.md). Check the exact redirect URI, Premium/development-mode eligibility, allowlist, and current Spotify access. Disconnect locally and reconnect if the stored grant is invalid. Rate limits require waiting.

## Antivirus or Windows blocks the EXE

The portable release is unsigned. Don't turn off Windows protection or add blanket exclusions. Verify that the file came from this repository's release and compare its SHA-256 against the published checksums. Building from reviewed source is another option. Report the detection name, app version, and file hash without uploading personal logs or tokens.
