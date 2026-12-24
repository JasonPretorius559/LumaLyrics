# Luma Lyrics

Lyrics for whatever is playing on your PC, in a window of its own, behind your desktop icons, or floating over your apps. 67 themes, 27 looks, and every theme works with every look.

![Now Playing, with a line of lyrics filling as it is sung](docs/now-playing.png)

![Forty of the themes side by side](docs/themes.png)

![The Looks page with its cards](docs/gallery.png)

## Try it

1. Download `LumaLyrics-x64.exe` from the [latest release](https://github.com/JasonPretorius559/LumaLyrics/releases/latest), or `LumaLyrics-arm64.exe` for a PC with a Snapdragon or other ARM processor. It runs on Windows 10 version 2004 or later and needs nothing installed.
2. Put it in a folder of your own, such as Documents, and open it. The file is not code-signed, so Windows may ask you to confirm the first time.
3. Play something in Spotify or YouTube Music. **Now Playing** shows the lyrics; with nothing on, **Try a demo** plays a sample.
4. Pick what it is made of under **Themes** and how the words move under **Looks**, and put them behind your icons or over your apps under **Desktop**.

## Themes

A theme brings the lettering, the colours, the pattern behind the words and the finish, and dresses the whole app in them.

| Kind | Themes |
| --- | --- |
| Classic | Classic, Swiss, Mono, Midnight, Noir, Royal |
| Dark | Cybersigil, Chrome, Acid, Glitch, Cyberpunk, Matrix, Necro, Vampire, Metalhead, Horror |
| Street | Graffiti, Tagger, Wildstyle, Subway, Wet Paint, Stencil, Sticker Bomb, Wheatpaste |
| Retro | Vaporwave, Synthwave, Arcade, Terminal, Amber, Seventies, Disco, Diner, Saloon, Gatsby, Y2K, Cassette |
| Paper | Newsprint, Comic, Manga, Riso, Typewriter, Notebook, Kraft, Blueprint |
| Nature | Ocean, Sunset, Forest, Aurora, Lava, Sakura, Frost, Desert, Storm, Meadow |
| Sweet | Pastel, Bubblegum, Peach, Lavender, Mint, Candy |
| Glow | Neon, Tokyo, Galaxy, Gold Leaf, Ember, Ice, Blood Moon |

**Classic** is Luma as it was before version 2.4: a colour for every look, clean type, and the album's colours behind the words. **Surprise me** in the tray panel puts on a random theme. A colour or typeface you pick by hand wins over the theme until you choose another theme.

## Looks

| Look | What the words do |
| --- | --- |
| Lines | Glide up and fill as they are sung |
| Verse | Show the lines before and after, so you can read ahead |
| Sweep | Fill one big line from left to right |
| Haze | Gather letter by letter out of a blur |
| Tide | Rise through a waterline and sink back under it |
| Thread | Arrive as a conversation |
| Skyline | Stand on towers, one letter each |
| Departures | Flap into place on a station board |
| Labels | Get stuck down like strips of tape |
| Code | Get typed into a source file, with functions, syntax colours and a blinking caret |
| Poster | Fill the whole width, one at a time |
| Marquee | Slide past as one long line |
| Embers | Hold while they are sung, then burn away as sparks |
| Sigil | Arrive in chrome with blades growing out behind them |
| Tag | Get sprayed on, a little crooked, and start to run |
| Fisheye | Fill a stage that is warped like the view through a fisheye lens |
| Warp | Bend past that lens in one long line |
| Lens | Swell behind a round glass lens |
| Fishbowl | Swim past the glass in one line |
| Slots | Drop into three drums, with an emoji for the payout |
| Vinyl | Lift off a spinning record with the album cover on its label |
| Rose | Gather out of a flower made of dust |
| Constellation | Light a star each |
| Branches | Grow along a branch and come into leaf |
| Web | Spin a web around the line |
| Flash | Land one at a time, full force |
| Moments | Come in short phrases with an emoji above |

Point at a card to see it move. The star on a card keeps that look in the tray panel. The looks under **Retro** come from version 1 and were drawn again for this one.

Words such as *love*, *fire* or *rain* bring their emoji along in Fisheye, Warp, Lens, Fishbowl, Tag, Slots, Flash, Moments, Thread and Labels. Turn that off with **Emoji for some words** under **Font and more**.

## How it moves

Each word arrives on a spring at the moment it is sung, and lines glide rather than cut. Frames follow the display's refresh while lyrics are moving and stop when nothing is. Type is drawn as outlines in [Inter](https://rsms.me/inter/), which comes with the app, with Segoe UI for scripts it does not cover. Turn off **Animate the lyrics** under **General** for still lyrics. Luma also follows the Windows animation setting.

**Smoothness**, also under **General**, fits the animation to your PC. Automatic draws at the display's refresh rate, holds to about 60 frames a second on battery, and drops to 30 with simpler effects under Windows energy saver, over Remote Desktop or without graphics acceleration. If frames keep arriving late, it simplifies the effects by itself, halves the rate only when the PC can't manage much more than that, and tries the fuller look again later. The words for the wallpaper, the overlay and Luma's window are drawn once per frame on one shared surface, which Windows shows on every display, so a laptop with only built-in graphics can keep up with several displays. Nothing is drawn while Windows is locked, and the wallpaper rests while a maximized or full-screen window covers it.

## Play your music

Luma follows Windows media controls, so most players work. When several are playing it prefers Spotify, then YouTube Music. The button in the bottom left corner of the window shows which player that is; click it to follow only one of them.

**YouTube Music** works in Chrome, Edge and other browsers that report to Windows media controls, in a tab or installed as an app, with nothing to connect. Windows does not say which site a tab is playing, so choosing YouTube Music follows whatever your browser plays. Luma skips its adverts, and other browser clips of 65 seconds or less without an album name. A music video that runs longer than the album version may have no match; playing the song version instead usually finds it.

Start your track, then use **Open a lyrics file** under **Timing** to load a matching LRC or YRC file. Enhanced LRC and YRC can supply individual word timings. Luma estimates the word timing for line-only files.

Luma looks lyrics up online by default. It sends the title, artist and duration of what is playing to LRCLIB, and the title and artist to NetEase if LRCLIB has no match. Browser media can also appear in Windows media controls, so its titles may be sent too. Turn this off with **Find lyrics online** under **General**; Luma remembers your choice.

Lyrics that are found, and files you open while their song is playing, are saved in `%LOCALAPPDATA%\LumaLyrics\lyrics`. Those songs then work offline. Some office and school networks block the lyric sites. Luma says so when that happens, saved songs keep working, and it looks again when you change network. To use lookup there, ask whoever runs the network to allow `lrclib.net` and `music.163.com`.

## Wallpaper and lock screen

Both are under **Desktop** and in the panel that opens from Luma's icon beside the clock. Click a display's picture to use it or leave it out.

- **Wallpaper** plays the lyrics behind your desktop icons on the displays you have chosen. Your own wallpaper is untouched and returns when you turn it off.
- **Lyric lock screen** fills the screen with a clock, the lyrics and the current track. Press **Ctrl+Alt+L** or start it from the panel, or let it start when the PC has been idle with music playing. Windows does not let apps draw on its real lock screen, so **the PC is not locked while this is showing**. By default the first key or mouse movement locks Windows and you sign in as usual.

The background for both can be the theme's own scene, the album art, a plain colour or a photo of yours.

**Reset desktop**, under **Desktop** and in the panel, turns off the wallpaper and overlay and shows your own desktop again. Closing Luma's window leaves it running; click its icon beside the clock for the panel, and **Open Luma** to bring the window back. **Exit Luma** in the panel closes the app and restores the desktop too, but keeps your settings for next time. Windows 11 may keep the icon behind the **^** arrow beside the clock; drag it onto the taskbar to keep it in view.

## Updates

Luma checks this repository's GitHub releases shortly after it starts and every six hours. A new version is downloaded in the background, compared with the SHA-256 checksum GitHub publishes for it, and started once out of sight to make sure it works on your PC. A notification says when it is ready. It is swapped in when you choose **Exit Luma**, or straight away with **Restart to update** in the panel. Downloads wait while you are on a metered connection. Turn this off under **General**. The check sends GitHub nothing but Luma's version number.

## Settings

- **Looks** also has the lyric size and the colour of the word being sung. **Font and more** adds typefaces, alignment, the other colours and a dark backing.
- **Desktop** chooses displays, the wallpaper and its background, the overlay and where it sits, the floating player and the lyric lock screen.
- **Timing** shifts the lyrics in steps of 0.1 seconds, for one song or all of them.
- **General** covers online lyrics, animation, the floating player and updates.

The window takes the colours of the theme. In Classic it follows the Windows light or dark setting. Preferences are saved in `%LOCALAPPDATA%\LumaLyrics\settings.json`.

## Build and check

Install the .NET 10 SDK. `dotnet run --project LumaLyrics.csproj` starts a development copy, which never updates itself.

```powershell
dotnet publish -c Release -o .\bin\publish
dotnet .\bin\publish\LumaLyrics.dll --test
dotnet .\bin\publish\LumaLyrics.dll --desktop-test
```

The first check exercises parsing, matching and display logic. The desktop check temporarily opens test overlays and tests preference persistence using a temporary file. Both require an interactive Windows desktop. Use `--probe` with an active media session to check detection. Use `--gallery` to render sample screenshots in the current folder, or `--motion` to render a strip of frames for every look along with the time spent building each one. Add names to limit it, for example `--motion Tide Skyline`.

## Release

Raise `<Version>` in `LumaLyrics.csproj` and push to `main`. The workflow builds and tests both files on x64 and ARM machines, then publishes the release that running copies update to. Pushes that leave the version alone are only built and tested. To build a release file yourself, add `-r win-x64` or `-r win-arm64` to `dotnet publish`.

## Credits

Inter is by The Inter Project Authors, under the [SIL Open Font License](fonts/OFL.txt). The themes use these faces from Google Fonts, all under the same licence, with each one's text in the [fonts](fonts) folder: Abril Fatface, Audiowide, Bangers, Black Ops One, Bungee, Creepster, Cutive Mono, Jacquard 24, Knewave, Lilita One, Limelight, Metal Mania, New Rocker, Pacifico, Pirata One, Press Start 2P, Protest Revolution, Righteous, Rubik Glitch, Rubik Wet Paint, Rye, Sedgwick Ave Display, Shrikhand and VT323.
