# Security

Please don't post tokens, Client Secrets, OAuth callback URLs, or raw authorization files in public issues. A Client ID is public by design, but sharing personal app configuration is unnecessary for most bug reports.

Use GitHub's **Report a vulnerability** feature if it is available for this repository. Otherwise open an issue saying you need a private reporting route, without exploit details or credentials.

TaskbarTune uses local Windows media/accessibility APIs and optional Spotify OAuth PKCE. Refresh authorization is protected with DPAPI for the Windows user. This is not a protection boundary against code already executing as that user.

Releases are unsigned at present. Keep Windows protection enabled; verify the source and published SHA-256 checksums rather than working around a security block. A checksum confirms matching bytes, not that a program is safe.
