# Contributing

Build on Windows with the .NET 8 SDK:

```powershell
dotnet build SpotifyTaskbarWidget.csproj -c Release
dotnet publish SpotifyTaskbarWidget.csproj -c Release -r win-x64 --self-contained true -o publish
```

Keep changes focused. For UI work, explain the visible before/after and verify at compact and expanded sizes. For positioning, check left/right and negative-coordinate monitors, different display scales, auto-hide, and fullscreen behavior when the hardware is available. Do not change someone else's playback merely to test a non-playback change.

For media-session work, check launch before/after Spotify, track changes, and recovery after Spotify reconnects. Clearly state which scenarios were actually tested.

Do not commit local settings, logs, credentials, OAuth callback URLs, authorization files, build outputs, or personal desktop screenshots. New release artifacts must be built from the public source. Preserve the original MIT attribution when modifying inherited code.

## Source map

| File | Responsibility |
| --- | --- |
| `MainWindow.xaml` | WPF widget, controls, popup styles, context menu. |
| `MainWindow.xaml.cs` | Layout, taskbar positioning, drag/drop, artwork, lyrics UI, lifecycle. |
| `MainWindow.SpotifyFeatures.cs` | Optional queue, devices, library, and playlist interactions. |
| `MediaService.cs` | Windows Spotify media-session discovery, reconnection, and transport. |
| `SpotifyUiaService.cs`, `SpotifyVolume.cs` | Spotify accessibility and audio-session integration. |
| `SpotifyWebApi.cs`, `SpotifyConnectDialog.cs` | Optional OAuth PKCE and Spotify Web API. |
| `LyricsService.cs` | LRCLIB lookup and in-memory caching. |
| `Interop.cs`, `TaskbarAnchors.cs` | Native Windows/taskbar integration. |
| `WidgetSettings.cs` | Local settings and migration. |
| `UpdateService.cs` | GitHub release check and user-confirmed update. |

## Releases

Update `<Version>` in the project and add release notes. Build a self-contained Windows x64 release, package the EXE with the README/license/privacy documents, and generate SHA-256 checksums. Review the package, then attach the EXE, ZIP, and checksums to a GitHub Release.

For hosted builds, copy `docs/ci/windows-build.yml` to `.github/workflows/build.yml` using a GitHub account permitted to create workflows. Once enabled, pushing a version tag builds portable artifacts. This template does not automatically publish releases. CI is not enabled by the initial source snapshot.
