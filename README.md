# LivePreview

Rest the cursor on a video file in Windows 11 and a muted preview plays right above it. Works on the desktop and in File Explorer, with nothing to click or open.

![A preview of a beach clip playing above IMG_2154 in a folder of holiday videos](docs/images/camera-roll.png)

## What it is good for

### Finding the right clip in a camera roll

Names like `IMG_2154` say nothing, and a thumbnail shows only one frame. Hover to see what actually happens in the clip. Vertical phone videos keep their shape.

![A vertical fireworks video previewed in a folder of phone videos](docs/images/vertical-video.png)

### Sorting game clips

Every replay from the same game has nearly the same thumbnail. Move across the files to find the moment you want to keep.

![Gameplay previewed above one of forty similar-looking clips](docs/images/game-clips.png)

### Browsing screen recordings in list view

List view fits many files on screen but has no useful thumbnails. The preview shows which recording is which.

![A coding tutorial previewed above a file in a long list of screen recordings](docs/images/screen-recordings.png)

*The screenshots show the real app in File Explorer. The sample videos were generated for the demo.*

## Features

- Plays mp4, mkv, mov, avi, webm, wmv, m4v and ts files
- Works with Explorer tabs, search results and hidden file extensions
- Follows the cursor and never takes focus; closes when you click or press a key
- Always muted
- Skips cloud-only OneDrive files, so hovering never downloads them
- Uses about 48 MB of RAM when idle. The player runs in a separate process (about 250 MB while playing) that exits after 30 seconds without use

## Install

There is no prebuilt package yet, so you build it from source. You need Windows 11 (x64) and the [.NET SDK 10](https://dotnet.microsoft.com/download) or later.

```powershell
git clone https://github.com/onurguray/LivePreview.git
cd LivePreview
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

The script downloads libmpv, which plays the videos (about 30 MB), verifies its SHA-256 hash and builds the app into `dist\LivePreview`. Move that folder somewhere permanent and run `LivePreview.exe`.

The app has no window. It sits in the system tray; right-click its icon to turn previews on or off, start it with Windows, or exit.

## Settings

Settings are stored in `%APPDATA%\LivePreview\settings.json`. The file is created the first time you turn previews on or off from the tray menu. Restart the app after editing it.

| Setting | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Whether previews are on |
| `OpenDelayMs` | `300` | How long to hover before a preview opens (ms) |
| `SwitchDelayMs` | `100` | Delay when moving to another video (ms) |
| `MaxSize` | `400` | Longest side of the preview (px) |
| `StartPercent` | `10` | Where in the video the preview starts (%) |
| `UnloadAfterSeconds` | `30` | How long the unused player stays in memory (s) |
| `Extensions` | the formats above | File extensions to preview |

## Known limits

- Only the desktop and File Explorer are supported, not web pages or "Open file" dialogs.
- Multiple monitors and display scaling other than 100% have not been tested yet.

## Development

```powershell
powershell -ExecutionPolicy Bypass -File scripts\get-libmpv.ps1
dotnet test LivePreview.slnx
```

[PLAN.md](PLAN.md) covers the design, the measurements and the options that were rejected. If playback fails, set the `LIVEPREVIEW_MPV_LOG` environment variable to a file path to get the mpv log.

## License

The code is licensed under [MIT](LICENSE). libmpv is not part of this repository; the script downloads an LGPL build from [zhongfly/mpv-winbuild](https://github.com/zhongfly/mpv-winbuild). See [mpv-player/mpv](https://github.com/mpv-player/mpv) for its license.
