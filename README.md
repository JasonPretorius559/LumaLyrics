# Luma Lyrics

A Windows desktop lyrics player with animated typography, a floating player and click-through overlays for multiple displays.

![Luma style gallery showing Fisheye](docs/gallery.png)

## Try it

1. Install the .NET 10 SDK on Windows 10 version 2004 or later, or Windows 11.
2. Run `dotnet run --project LumaLyrics.csproj` in this directory.
3. Select a style card, use the arrow keys or click the dots to switch between the 20 styles. The gallery plays a sample when there are no timed lyrics.
4. Choose **Preview** to try the sample on the desktop. Under **Screen**, enable click-through lyrics and choose the displays. Minimize the gallery to see the overlay on its own.

## How it moves

Each word arrives on a spring at the moment it is sung, and lines glide rather than cut. Frames follow the display's refresh while lyrics are moving and stop when nothing is. Type is drawn as outlines in Segoe UI Variable, with Segoe UI as the fallback on Windows 10. Turn off **Animate transitions and moving scenes** under **Sync** for still lyrics. Luma also follows the Windows animation setting.

## Play your music

Luma follows Windows media controls and favours Spotify when multiple sessions are playing. Start your track, then use the folder icon to load a matching LRC or YRC file. Enhanced LRC and YRC can supply individual word timings. Luma estimates the word timing for line-only files.

**Find lyrics** enables online matching for the current session. With your consent, Luma sends track metadata, including title, artist and duration, to LRCLIB and may query NetEase using title and artist. Browser media can also appear in Windows media controls. Availability varies with the track and network. The offline preview and local files work without those services.

## Wallpaper and lock screen

Both are under **Screen** and in the notification area menu.

- **Wallpaper** plays the lyrics behind your desktop icons on the displays you have chosen. Your own wallpaper is untouched and returns when you turn it off. It rests while a maximized window covers it.
- **Lyric lock screen** fills the screen with a clock, the lyrics and the current track. Start it yourself, or let it start when the PC has been idle with music playing. Windows does not let apps draw on its real lock screen, so **the PC is not locked while this is showing**. By default the first key or mouse movement locks Windows and you sign in as usual.

The backdrop for both can be the style's colours, the album art or a picture of yours.

## Customize

- **Size** adjusts type, alignment, overlay width and location.
- **Font** selects a preset or installed font. Some styles use their own lettering.
- **Screen** controls display selection, visibility and screen wake during playback.
- **Aesthetics** sets the lyric, highlight and secondary colours. Match the highlight to album art or pick a custom colour. The floating player also has a backdrop and opacity controls.
- **Sync** shifts lyrics in 0.1-second steps. Choose whether to keep the offset across tracks.

Use the pin beside **Floating player** to add a style to the notification area menu. Use **Customize** in the floating player to reopen the gallery. Preferences are saved in `%LOCALAPPDATA%\LumaLyrics\settings.json`.

## Build and check

```powershell
dotnet publish -c Release -o .\bin\publish
dotnet .\bin\publish\LumaLyrics.dll --test
dotnet .\bin\publish\LumaLyrics.dll --desktop-test
```

The first check exercises parsing, matching and display logic. The desktop check temporarily opens test overlays and tests preference persistence using a temporary file. Both require an interactive Windows desktop. Use `--probe` with an active media session to check detection. Use `--gallery` to render sample screenshots in the current folder, or `--motion` to render a strip of frames for every style along with the time spent building each one. Add style names to limit it, for example `--motion Silk "Song Wall"`.
