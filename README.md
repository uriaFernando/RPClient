<div align="center">

<img src="docs/images/logo.png" width="96" alt="">

# RPClient

Customize your Discord Rich Presence from Windows, without the hassle.

[![Release](https://github.com/uriaFernando/RPClient/actions/workflows/release.yml/badge.svg)](https://github.com/uriaFernando/RPClient/actions/workflows/release.yml)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=uriaFernando_RPClient&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=uriaFernando_RPClient)

**English** · [Español](README.es.md)

**[Download for Windows](https://github.com/uriaFernando/RPClient/releases/latest)**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/editor-dark.png">
  <img src="docs/images/editor-light.png" width="820" alt="RPClient editor: the Discord card on the left and the options for the selected part on the right">
</picture>

</div>

The card is the editor: you see your activity much as it will look in Discord, click the part you want to change, and only its options appear next to it.

## What you can customize

| Part | Options |
|---|---|
| **Activity** | Playing, Listening, Watching or Competing, and the display name |
| **Texts** | Details and state, each with an optional link |
| **Images** | Large and small, from the Discord portal or a URL, with hover text and a link |
| **Time** | Since you activate the profile, since Discord connects, the current time, the length of the song or between two dates |
| **Party** | How many people you are, and the maximum |
| **Buttons** | Up to two, with their text and link |
| **Member list** | Whether it shows the name, the details or the state |

## What changes on its own

- **Live data:** click **Insert live data** in any text to add the song, the artist, the program in use, the time, the days left until a date or your PC's usage.
- **Music:** create a **New music profile** from the profile menu to show what's playing, with its cover, its progress, the player's logo and a link to the song. It works with any player that appears in the Windows media controls.
- **Live images and links:** any image can turn into the cover or the player's logo while music plays, and links and buttons accept live data too.
- **Alternatives:** add several texts or images to the same part and they take turns.
- **Rules:** in **Automatic**, choose which profile is shown when you open a program, play music, step away from the PC or reach a certain time. Rules can also show nothing, or show your profile only while they apply.

<div align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/automatic-dark.png">
  <img src="docs/images/automatic-light.png" width="720" alt="Automatic screen with three rules: nothing is shown when away from the PC, the Music profile when music plays, and the Studying profile when OneNote is open">
</picture>
</div>

## And also

- **Keyboard shortcuts** to activate, stop or switch to the next profile from any program.
- Unlimited **profiles** that you can duplicate, import and export.
- **System tray:** activate, stop or change profile without opening the window.
- **Automatic reconnection** if Discord closes or restarts.
- Optional **start with Windows**, with your last profile already active.
- **Light or dark theme**, following Windows.
- **In English and Spanish**, following Windows or your choice in Settings.

<div align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/tray-dark.png">
  <img src="docs/images/tray-light.png" width="260" alt="Tray menu with the presence switch and the profiles">
</picture>
</div>

## Lightweight

| | RPClient.exe | RPClient-standalone.exe |
|---|---|---|
| **Download** | Under 1 MB | About 59 MB, because it includes .NET |
| **Needs** | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) | Nothing |
| **Memory in the tray** | About 9 MB | About 9 MB |
| **Memory with the window open** | About 40 MB | About 105 MB |

They are the same app and share your profiles and settings. Memory as shown by Task Manager on Windows 11, with an active profile.

## Get started

You need 64-bit Windows and the Discord desktop app open. RPClient is developed and tested on Windows 11; it hasn't been tested on Windows 10.

1. Download **RPClient.exe** from the [latest release](https://github.com/uriaFernando/RPClient/releases/latest) and save it wherever you want to keep it. If Windows says that .NET Desktop Runtime is missing, choose **Download it now**, install it and open RPClient again. If you can't install it, use **RPClient-standalone.exe**, which includes it.
2. Create an application in the [Discord Developer Portal](https://discord.com/developers/applications). Its name is what will be shown by default.
3. Open RPClient and paste your application's **Application ID**.
4. Fill in the card and click **Activate**.

The Application ID is public. RPClient never asks for your password, a token or the *Client Secret*.

> [!NOTE]
> The executable isn't signed, so Windows may warn you the first time you open it. To continue, click **More info → Run anyway**.

**To update**, click **New version** at the top of the window when it appears, download the file, exit RPClient from the tray and replace the file with the new one. Your profiles are kept. If you move it to another folder, turn on starting with Windows again in Settings.

## If something doesn't show up

| Problem | What to check |
|---|---|
| The activity doesn't appear | In Discord's privacy settings, turn on sharing your activity. Also check that you're not invisible. |
| You don't see your buttons | Discord may not show you your own. Everyone else sees them. |
| An image from the portal is missing | Its name must match the one in **Rich Presence → Art Assets**. New images can take a few minutes. |
| An image from a URL stops showing | Links to Discord attachments expire. Use another host or upload it to the portal. |
| The song doesn't appear | Check that it's in the Windows media controls (next to the volume) and that the player isn't in **Settings → Programs that are never shown**. |
| The player isn't recognized | In a browser it's recognized by the tab title, so open the tab once while it plays. If you use a side panel, choose the site in **Settings → Music in the browser**. |
| Videos, or series on Netflix and similar, appear as music | In **Settings → Music in the browser → YouTube and other sites or videos**, choose “Only if it's a song” or “Never show”. |
| YouTube Music stops appearing with that filter | Its tab hasn't been recognized and the site doesn't give the album. Open the tab once while it plays, or choose “Only if it's a song”. |
| The link opens a search | On Spotify it links to the exact song when it's found. On other sites it opens their search for the song. |
| My profile stays after the music ends | In **Automatic**, choose “Nothing” in **If no rule applies, show**. |
| The cover doesn't appear | Discord only accepts public images, so the cover is looked up on Deezer. If the song isn't there, as with many videos, the image you chose is used. |
| Another activity appears above | Discord doesn't let you choose the priority. “Competing” goes first, then “Playing”, then “Listening” and “Watching”; in a tie, the most recent goes first. You can change the type in the first line of the card. |
| A rule does nothing | Your presence has to be active. If you chose a profile by hand, it stays until the rule that applies changes. |
| Changes take a while | Discord accepts 5 changes every 20 seconds. RPClient waits and sends the last one. |

## Privacy

- No accounts, telemetry or ads.
- Your profiles and settings are stored in `%APPDATA%\RPClient`, as JSON files.
- The music, the program in use, the open programs and the PC's usage are read only to show them in the window or when the profile or a rule uses them. They aren't stored, and they only leave your PC if you put them in your presence.
- In **Settings → Programs that are never shown** you choose which ones must never appear as the program in use or as the source of the music.
- The presence is sent to Discord through its local connection, inside your PC.
- Online, RPClient only looks up your application's public name and images on Discord, and downloads the image URLs you add to show them on the card.
- If you use the cover, it sends the song's title and artist to Deezer. If the song plays on Spotify and you use its link, it also sends them to ListenBrainz, with the album. Without those options it doesn't.
- If you choose “Only if it's a song” for videos, it sends their title and channel to Deezer to find out. It's off by default.
- Once a day it asks GitHub for the number of the latest version. It doesn't download anything, and you can turn it off in **Settings**.
- To know which site is playing the music, it compares the song's title with the titles of the open windows. It doesn't store or send them.

Whatever you put in your presence is visible to anyone who can see your Discord profile.

## Development

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows:

```powershell
git clone https://github.com/uriaFernando/RPClient.git
cd RPClient
dotnet run --project src/RPClient.App
```

- [CONTRIBUTING.md](CONTRIBUTING.md): how to test, translate, propose changes and publish versions.
- [docs/arquitectura.md](docs/arquitectura.md) (in Spanish): how the code is organized and why.

## License

[MIT](LICENSE). Inspired by [Discord-CustomRP](https://github.com/maximmax42/Discord-CustomRP), without sharing any code with it.

RPClient is an independent project, not affiliated with Discord Inc.
