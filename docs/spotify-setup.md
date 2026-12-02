# Connect the optional Spotify features

The taskbar display and basic playback controls work without this. Connect an account only if you want queue viewing, Spotify Connect device switching, saving tracks, or adding tracks to playlists.

## Before you start

You need a Spotify account and your own app in the [Spotify Developer Dashboard](https://developer.spotify.com/dashboard). As of December 2026, Spotify's [development-mode documentation](https://developer.spotify.com/documentation/web-api/concepts/quota-modes) requires the app owner to have Premium, limits an app to five authenticated users, and requires other users to be allowlisted. These are Spotify's rules and may change.

This repository deliberately includes no maintainer Client ID or credentials. Creating your own app also makes it clear which integration you are authorizing.

## 1. Create your developer app

1. Sign in at the [Developer Dashboard](https://developer.spotify.com/dashboard).
2. Choose **Create app**, give it a name and description, and select **Web API**.
3. Add this exact redirect URI:

   ```text
   http://127.0.0.1:43821/callback
   ```

4. Review Spotify's terms and save the app.
5. Open its basic information and copy the **Client ID**. Leave the **Client Secret** alone.

Spotify permits HTTP for an explicit loopback IP address. Use `127.0.0.1`, not `localhost`, and keep the path exactly `/callback`. See [Spotify's redirect URI requirements](https://developer.spotify.com/documentation/web-api/concepts/redirect_uri).

## 2. Connect TaskbarTune

1. Run TaskbarTune and open Spotify.
2. Right-click TaskbarTune → **Connect Spotify features…**.
3. Paste your **Client ID** and choose **Continue in browser**.
4. Sign in on Spotify's own website if prompted, review the requested access, and approve it if you agree.
5. Wait for TaskbarTune's success message. You can then close the callback tab.

The browser is used only for Spotify's login and consent. TaskbarTune uses [Authorization Code with PKCE](https://developer.spotify.com/documentation/web-api/tutorials/code-pkce-flow), so no Client Secret is stored or sent by this app.

## Requested access

| Scope | Used for |
| --- | --- |
| `user-read-playback-state` | Available devices and playback information. |
| `user-read-currently-playing` | Current item and queue. |
| `user-modify-playback-state` | Device transfer and advancing through the queue. |
| `user-library-read`, `user-library-modify` | Library access and saving the current track. |
| `playlist-read-private` | Listing playlists, including private ones. |
| `playlist-modify-private`, `playlist-modify-public` | Adding the current track to a chosen playlist. |

Spotify's consent screen describes the full permissions granted. The app does not automatically create or edit playlists merely because you connect it.

## After connecting

- **Queue** lists upcoming tracks. Clicking a row skips through the existing queue to that position; it does not reorder it.
- **Devices** lists Spotify Connect devices. Choosing one transfers playback and asks Spotify to play there.
- Right-click → **Save current track to library** saves the current item.
- Right-click → **Add current track to playlist** lists playlists to choose from. Spotify decides which are editable by your account.

## Disconnect or reconnect

Right-click → **Disconnect Spotify account** deletes the local encrypted refresh token and clears the Client ID. To revoke the account grant as well, remove TaskbarTune from Spotify's connected-app settings.

If Spotify expires or revokes authorization, use **Connect Spotify features…** again. If the app thinks it is connected but requests fail, disconnect locally first and reconnect.

For `403` errors, check Premium eligibility, the app's user allowlist, and the granted permissions. For `429`, wait and retry later; don't repeatedly click queue items. A redirect error usually means the dashboard URI differs from the one above. A connection timeout can mean another local app is already using port `43821`.
