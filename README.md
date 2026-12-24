# Luma Lyrics

A Windows desktop lyrics player with animated typography, a floating player and click-through overlays for multiple displays.

![Luma style gallery showing Fisheye](docs/gallery.png)

## Try it

1. Download `LumaLyrics-x64.exe` from the [latest release](https://github.com/JasonPretorius559/LumaLyrics/releases/latest), or `LumaLyrics-arm64.exe` for a PC with a Snapdragon or other ARM processor. It runs on Windows 10 version 2004 or later and needs nothing installed.
2. Put it in a folder of your own, such as Documents, and open it. The file is not code-signed, so Windows may ask you to confirm the first time.
3. Select a style card, use the arrow keys or click the dots to switch between the 20 styles. The gallery plays a sample when there are no timed lyrics.
4. Choose **Preview** to try the sample on the desktop. Under **Screen**, enable click-through lyrics and choose the displays. Minimize the gallery to see the overlay on its own.

## How it moves

Each word arrives on a spring at the moment it is sung, and lines glide rather than cut. Frames follow the display's refresh while lyrics are moving and stop when nothing is. Type is drawn as outlines in Segoe UI Variable, with Segoe UI as the fallback on Windows 10. Turn off **Animate transitions and moving scenes** under **Sync** for still lyrics. Luma also follows the Windows animation setting.

**Smoothness**, also under **Sync**, fits the animation to your PC. Automatic draws at the display's refresh rate, holds to about 60 frames a second on battery, and drops to 30 with simpler effects under Windows energy saver, over Remote Desktop or without graphics acceleration. If frames keep arriving late, it steps down by itself and tries the fuller look again later. Nothing is drawn while Windows is locked, and the wallpaper rests while a maximized or full-screen window covers it.

## Play your music

Luma follows Windows media controls and favours Spotify when multiple sessions are playing. Start your track, then use the folder icon to load a matching LRC or YRC file. Enhanced LRC and YRC can supply individual word timings. Luma estimates the word timing for line-only files.

Luma looks lyrics up online by default. It sends the title, artist and duration of what is playing to LRCLIB, and the title and artist to NetEase if LRCLIB has no match. Browser media can also appear in Windows media controls, so its titles may be sent too. Turn this off with **Online on** at the top of the gallery or under **Sync**, **Lyrics**; Luma remembers your choice.

Lyrics that are found, and files you open while their song is playing, are saved in `%LOCALAPPDATA%\LumaLyrics\lyrics`. Those songs then work offline. Some office and school networks block the lyric sites. Luma says so when that happens, saved songs keep working, and it looks again when you change network. To use lookup there, ask whoever runs the network to allow `lrclib.net` and `music.163.com`.

## Wallpaper and lock screen

Both are under **Screen** and in the notification area menu.

- **Wallpaper** plays the lyrics behind your desktop icons on the displays you have chosen. Your own wallpaper is untouched and returns when you turn it off.
- **Lyric lock screen** fills the screen with a clock, the lyrics and the current track. Start it yourself, or let it start when the PC has been idle with music playing. Windows does not let apps draw on its real lock screen, so **the PC is not locked while this is showing**. By default the first key or mouse movement locks Windows and you sign in as usual.

The backdrop for both can be the style's colours, the album art, a picture of yours or a plain colour you choose.

**Reset desktop**, under **Screen** and in the notification area menu, turns off the wallpaper and overlay and shows your own desktop again. Closing Luma's window leaves it running in the notification area; click the icon to open it again. **Exit Luma** in the icon's menu closes the app and restores the desktop too, but keeps your settings for next time. Windows 11 may keep the Luma icon behind the **^** arrow beside the clock; drag it onto the taskbar to keep it in view.

## Updates

Luma checks this repository's GitHub releases shortly after it starts and every six hours. A new version is downloaded in the background, compared with the SHA-256 checksum GitHub publishes for it, and started once out of sight to make sure it works on your PC. A notification says when it is ready. It is swapped in when you choose **Exit Luma**, or straight away with **Restart to update** in the notification area menu. Downloads wait while you are on a metered connection. Turn this off under **Sync**, **Updates**. The check sends GitHub nothing but Luma's version number.

## Customize

- **Size** adjusts type, alignment, overlay width and location.
- **Font** selects a preset or installed font. Some styles use their own lettering.
- **Screen** controls display selection, visibility and screen wake during playback.
- **Aesthetics** sets the lyric, highlight and secondary colours. Match the highlight to album art or pick a custom colour. The floating player also has a backdrop and opacity controls.
- **Sync** shifts lyrics in 0.1-second steps. Choose whether to keep the offset across tracks.

Use the pin beside **Floating player** to add a style to the notification area menu. Use **Customize** in the floating player to reopen the gallery. Preferences are saved in `%LOCALAPPDATA%\LumaLyrics\settings.json`.

## Build and check

Install the .NET 10 SDK. `dotnet run --project LumaLyrics.csproj` starts a development copy, which never updates itself.

```powershell
dotnet publish -c Release -o .\bin\publish
dotnet .\bin\publish\LumaLyrics.dll --test
dotnet .\bin\publish\LumaLyrics.dll --desktop-test
```

The first check exercises parsing, matching and display logic. The desktop check temporarily opens test overlays and tests preference persistence using a temporary file. Both require an interactive Windows desktop. Use `--probe` with an active media session to check detection. Use `--gallery` to render sample screenshots in the current folder, or `--motion` to render a strip of frames for every style along with the time spent building each one. Add style names to limit it, for example `--motion Silk "Song Wall"`.

## Release

Raise `<Version>` in `LumaLyrics.csproj` and push to `main`. The workflow builds and tests both files on x64 and ARM machines, then publishes the release that running copies update to. Pushes that leave the version alone are only built and tested. To build a release file yourself, add `-r win-x64` or `-r win-arm64` to `dotnet publish`.
