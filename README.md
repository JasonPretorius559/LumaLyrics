# Luma Lyrics

A Windows desktop lyrics player with animated typography, a floating player and click-through overlays for multiple displays.

![Luma style gallery showing Fisheye](docs/gallery.png)

## Try it

1. Install the .NET 10 SDK on Windows 10 version 2004 or later, or Windows 11.
2. Run `dotnet run --project LumaLyrics.csproj` in this directory.
3. Select a style card, use the arrow keys or click the dots to switch between the 20 styles. The gallery plays a sample when there are no timed lyrics.
4. Choose **Preview** to try the sample on the desktop. Under **Screen**, enable click-through lyrics and choose the displays. Minimize the gallery to see the overlay on its own.

## Play your music

Luma follows Windows media controls and favours Spotify when multiple sessions are playing. Start your track, then use the folder icon to load a matching LRC or YRC file. Enhanced LRC and YRC can supply individual word timings. Luma estimates the word timing for line-only files.

**Find lyrics** enables online matching for the current session. With your consent, Luma sends track metadata, including title, artist and duration, to LRCLIB and may query NetEase using title and artist. Browser media can also appear in Windows media controls. Availability varies with the track and network. The offline preview and local files work without those services.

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

The first check exercises parsing, matching and display logic. The desktop check temporarily opens test overlays and tests preference persistence using a temporary file. Both require an interactive Windows desktop. Use `--probe` with an active media session to check detection. Use `--gallery` to render sample screenshots in the current folder.
