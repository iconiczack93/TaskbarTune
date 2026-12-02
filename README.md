# TaskbarTune

**Spotify controls that live in your Windows taskbar.**

Album art, the current song, and previous / play / next stay within reach. Hover to unfold the extra controls, drag it to another monitor, and get back to what you were doing.

![TaskbarTune's compact player showing album art, song, artist, progress, and playback controls](docs/player.png)

*The compact player. Extra controls unfold on hover.*

This started as a personal customization of [MechanicWB's Now Playing — Taskbar Widget](https://github.com/mechanicwb2-hub/now-playing-taskbar-widget). It became something I use every day, so I'm sharing the source and the setup.

[Download the latest release](https://github.com/iconiczack93/TaskbarTune/releases/latest) · [Spotify connection guide](docs/spotify-setup.md) · [Troubleshooting](TROUBLESHOOTING.md)

## What it does

- Keeps album art, song title, artist, previous, play/pause, and next in the taskbar.
- Expands smoothly on hover to reveal volume, shuffle, repeat, lyrics, queue, and devices.
- Shows playback progress and remaining time; click the progress line to seek.
- Drags between monitors and snaps into the destination taskbar. Remembers the position.
- Offers Minimal, Glass, and Album Tint themes, album-derived accents, sizes, rounded corners, and individual button visibility.
- Can start with Windows and show/hide with Spotify. Hides on the taskbar's monitor during fullscreen apps.
- Shows lyrics from LRCLIB on request, synchronized when timestamps are available.
- Optionally connects to Spotify for its queue, Connect devices, saved tracks, and playlists.

**No Spotify developer app is needed for the basic player controls.** Those use Windows media sessions and Spotify's desktop accessibility interface. The account connection is optional.

## Install and start

1. On [Releases](https://github.com/iconiczack93/TaskbarTune/releases/latest), download `TaskbarTune-win-x64.zip`.
2. Extract it to a permanent folder, such as a folder under Documents. Don't run it from inside the ZIP.
3. Open the Spotify desktop app and start a song.
4. Double-click `TaskbarTune.exe`. Look for it in the empty part of your taskbar.
5. Right-click the widget to customize it. Enable **Start with Windows** and **Follow Spotify** if you want it available every day.

The release includes the .NET runtime. You don't need Visual Studio, a terminal, or a separate runtime install to use that build.

**Requirements:** 64-bit Windows 10 version 2004 (build 19041) or newer, or Windows 11, and Spotify's Windows desktop app. This fork is used on Windows 10; Windows 11 support is inherited from the base project and has not been independently verified for every layout. Secondary-monitor placement needs a Windows taskbar on that display. Horizontal taskbars are the supported layout.

TaskbarTune is a borderless overlay docked over the taskbar; it does not patch Explorer. Release binaries are currently unsigned. If Windows or antivirus blocks a release, use the source and checksums to investigate; do not disable protection or add blanket exclusions.

## Everyday use

| Action | How |
| --- | --- |
| Play, pause, previous, next | Use the three transport buttons. |
| Reveal extra controls | Hover over the player. |
| Move it | Drag the album/title or another empty, non-button area. Release over the destination monitor to dock to its taskbar. |
| Recover the automatic position | Right-click → **Reset to automatic position**. |
| Put a widget on several taskbars | Right-click → **Monitor** and select the displays. |
| Adjust volume | Use the speaker control or scroll over the player. |
| Seek | Click the progress line. |
| Open Spotify | Click the album/title without dragging. |
| Read lyrics | Open the music-note button. Availability depends on LRCLIB. |
| Change the appearance | Right-click for size, themes, corner shape, brightness, accents, and buttons. |
| Close TaskbarTune | Right-click → **Quit**. Run the EXE again to start it. |

### What “Follow Spotify” means

TaskbarTune keeps a background process alive: it shows the widget when Spotify is open and hides it when Spotify closes. Enabling this option also configures startup at Windows sign-in.

**Quit stops that background process.** Opening Spotify afterward cannot relaunch a program you quit. Start `TaskbarTune.exe` again, or let it start at the next Windows sign-in.

### Queue behavior

The queue popup displays Spotify's upcoming items. Selecting item 5 advances through five **Next** operations so Spotify continues from that point in its existing queue. Tracks before the selection are skipped; later selections take longer and can briefly pass through intervening songs.

This is not drag-to-reorder or a queue editor. The public Spotify API exposes reading/appending the queue but no native move/remove/reorder operation. The queue can change while the popup is open; close and reopen it for a fresh list. Avoid repeated clicks while a skip is in progress.

## Optional Spotify account connection

For queue, devices, saving tracks, and adding to playlists, follow [the step-by-step Spotify setup guide](docs/spotify-setup.md). Each user brings their own Spotify developer app and Client ID. No shared developer credentials are bundled.

TaskbarTune uses OAuth Authorization Code with PKCE. It never needs your Client Secret or receives your Spotify password. Spotify's development-mode and account restrictions still apply.

## Privacy

Settings live in `%APPDATA%\TaskbarTune\settings.json`. Optional Spotify refresh authorization is encrypted for the current Windows user with DPAPI in a separate file. These files are not part of the source or release.

There is no analytics backend. Lyrics queries go to LRCLIB only when requested; optional account actions go to Spotify; release checks contact GitHub. See [PRIVACY.md](PRIVACY.md) for details, permissions, and disconnect instructions.

## Build from source

On Windows, install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then:

```powershell
git clone https://github.com/iconiczack93/TaskbarTune.git
cd TaskbarTune
dotnet publish SpotifyTaskbarWidget.csproj -c Release -r win-x64 --self-contained true -o publish
```

Run `publish\TaskbarTune.exe`. The project keeps its original filename/namespace for continuity; its output is `TaskbarTune.exe`.

For a smaller build requiring the .NET 8 Desktop Runtime, use `--self-contained false`. Build results, local settings, logs, and authorization files are excluded by `.gitignore`.

An optional [GitHub Actions workflow template](docs/ci/windows-build.yml) is included. To enable hosted builds, a maintainer can copy it to `.github/workflows/build.yml` using an account with permission to create workflows. It builds Windows on pushes/pull requests and creates portable artifacts for tags; publishing a GitHub Release remains an explicit maintainer step. The first release was built and verified locally on Windows.

## Contributing

Bug reports and small, focused improvements are welcome. Include the TaskbarTune version, Windows version, monitor arrangement/scaling, and reproduction steps. Review logs and screenshots before sharing them; they can contain local paths or song information. See [CONTRIBUTING.md](CONTRIBUTING.md).

## Credits and license

TaskbarTune is a customized fork of [MechanicWB's Now Playing — Taskbar Widget](https://github.com/mechanicwb2-hub/now-playing-taskbar-widget), starting from commit `a60265efe16032d29e083ad887cf5d523b9db9d8`. That project supplies the WPF player, Windows media integration, taskbar positioning, and Spotify accessibility foundation.

This fork adds hover expansion, themes and album accents, lyric integration, optional Spotify OAuth features, queue interaction, lifecycle options, cross-monitor dragging, and media-session recovery.

Released under the [MIT License](LICENSE), with the original copyright retained. Lyrics are supplied by [LRCLIB](https://lrclib.net/). “Spotify” is a trademark of Spotify AB; TaskbarTune is independent and is not affiliated with or endorsed by Spotify.
