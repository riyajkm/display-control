# Update notifications: design

Status: requested 2026-12-29 ("if a new version is released, they need to be notified to install that").

## Approaches

1. **Ask GitHub for the latest release, tell the user, update when they click (chosen).** No server, no cost, no extra packages. Releasing works exactly as today.
2. **Install silently in the background.** The installer isn't code-signed and may need admin rights, and screens blink when the app restarts. People should choose the moment.
3. **An update framework (Velopack, Squirrel).** Replaces the installer people already have, for little gain.

## Design

- About a minute after starting, then once a day, the app asks `api.github.com` for the latest release. Drafts and pre-releases are never offered.
- A newer version shows one Windows notification per version, a line at the top of the panel, and an Update button in Settings > About.
- **Update** downloads the setup file from this project's own GitHub releases, checks its size and SHA-256 fingerprint against what GitHub lists, runs it silently and starts the app again. If anything doesn't match, the file is deleted and nothing runs.
- The installer keeps the install type (just me / everyone) and doesn't touch the Start with Windows choice.
- Portable (zip) copies open the download page instead. Microsoft Store copies don't check at all.
- **Settings > General > Check for updates** turns it off.

## Privacy

This is the app's first network connection, so the privacy policy, README and About page say so. The request holds no information about the user or PC. GitHub sees the IP address, as with any website.

## Release checklist

Automatic updates need the release asset to be named `DisplayControl-<version>-setup.exe` and the tag `v<version>`, as now.

## Limits

- Versions before 1.4.0 have no update check, so those users must update by hand once.
- The fingerprint protects against damaged or swapped downloads. It can't protect against someone taking over the GitHub account; code signing would be the next step.
