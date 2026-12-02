# Privacy

TaskbarTune runs locally on Windows. It has no analytics or developer-operated server.

## Local data

The Windows media-session API supplies Spotify's title, artist, art, timing, and playback state. Windows UI Automation reads Spotify's player controls and, for automatic placement, taskbar anchors. It is not used to read unrelated applications' content.

The app stores the following under `%APPDATA%\TaskbarTune\`:

- `settings.json`: display preferences, positions, startup/lifecycle preferences, and an optional Spotify Client ID (a public application identifier).
- `spotify-refresh-token.dat`: optional Spotify refresh authorization, encrypted with Windows DPAPI for the current Windows user. Access tokens are held in memory.
- `errors.log`: bounded diagnostic messages. Logs can contain local paths, app identifiers, and Spotify control labels. Review them before posting publicly.

DPAPI protects the saved token at rest; software already running as your Windows user may still access data available to that account. Never publish the authorization file, even though it is encrypted.

## Network requests

- Basic track display and normal media controls use local Windows/Spotify interfaces.
- Opening lyrics sends the song title, artist, and usually duration to [LRCLIB](https://lrclib.net/). Results are cached in memory. A failed exact lookup may also use LRCLIB search.
- Optional Spotify features use Spotify's login, token, and Web API endpoints with the permissions you grant. Authentication is in your browser; TaskbarTune never handles your Spotify password or asks for a Client Secret.
- Release checks use GitHub's public release API for `iconiczack93/TaskbarTune`. Downloading an update is initiated by the user through the update prompt. The app has no telemetry upload.

Third-party services receive ordinary connection metadata, such as the IP address used to reach them, and apply their own policies.

## Remove data

**Disconnect Spotify account** deletes the app's local refresh authorization and clears its Client ID. Revoke the grant in Spotify's connected-app settings to remove server-side permission.

To remove the app completely, first disable **Start with Windows**, choose **Quit**, then delete its extracted program folder and `%APPDATA%\TaskbarTune\`. The app does not modify your Spotify installation.
