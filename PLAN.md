# LivePreview: Design and Plan

When the cursor rests on a video file on the desktop or in File Explorer, a muted preview of the video plays right above the cursor. It closes when the cursor leaves.

Status (December 24, 2026): 1.0.0 is complete. Items marked **[verify]** have not been tested yet.

## 1. Scope

**In the first release**
- The desktop and Windows 11 File Explorer, including tabs
- All views: icons, list, details
- mp4, mkv, mov, avi, webm, wmv, m4v, ts
- Tray icon: turn on/off, start with Windows, exit

**Not in the first release**
- Videos on web pages (out of scope)
- "Open file" dialogs and third-party file managers
- Sound and playback controls in the preview

## 2. Behavior

| Situation | Behavior |
|---|---|
| Cursor rests on a video for 300 ms | The preview opens |
| Playback | Muted, starts at 10% of the video, loops |
| Size | At most 400×400 px, keeping the video's aspect ratio |
| Position | 16 px above the cursor, centered. Below it if there is no room above. Never leaves the screen |
| Cursor moves within the same file | The window follows the cursor; the video does not restart |
| Cursor moves to another video | The window stays open and the new video loads after 100 ms |
| Leaving the file, clicking, dragging, pressing a key | Closes immediately |
| Full-screen app or game | Detection stops by itself, because the window under the cursor is not Explorer |

## 3. Technology

| Part | Choice | Why |
|---|---|---|
| Language | C#, .NET 10 | Simple to develop, easy Win32 and COM access |
| Window and tray | WinForms | Borderless window and tray icon are built in; the player can take the HWND directly |
| Win32, COM, UI Automation | CsWin32 | No hand-written signatures |
| Player | libmpv | Broad format support including mkv, hardware decoding, fast seeking |
| Loading libmpv | `DllImport` | The DLL loads on the first call, that is, on the first preview |
| Settings | `System.Text.Json` | No extra package |

**Rejected options**
- **Rust:** uses less memory when idle, but takes more work. Playback speed would be the same, because libmpv plays the video either way.
- **Explorer shell extension:** info tip extensions can only show text, and a bug in the extension can crash Explorer.
- **Media Foundation (the built-in Windows player):** format support depends on the codecs installed on the system.
- **Generating GIFs or clips with ffmpeg in advance:** makes the first preview slow and needs a disk cache.

## 4. Architecture

```
Cursor tracking ──> File resolver ──> State machine ──> Preview window
(50 ms timer)       (UIA + Shell)     (delay, cancel)   (WinForms + libmpv)
```

### 4.1 Cursor tracking
- `GetCursorPos` every 50 ms. No global mouse hook, since a slow hook affects the mouse in the whole system.
- `WindowFromPoint` + `GetAncestor(GA_ROOT)` find the window under the cursor. Nothing else runs unless its class is `CabinetWClass` (Explorer), `Progman` or `WorkerW` (desktop).
- While a preview is open the file is queried again every 200 ms, which also catches scrolling under a still cursor.

### 4.2 File resolver (the riskiest part)
Runs on a separate background thread, because calls can block while Explorer is busy.

1. UI Automation `ElementFromPoint` returns the element under the cursor; walking up its parents finds the `ListItem`.
2. `IShellWindows` lists the Explorer views. The desktop uses `FindWindowSW` + `SWC_DESKTOP`.
3. **Tabs:** each tab of a window is a separate entry. The active tab is the one whose `IShellBrowser::GetWindow` window contains the window under the cursor. This call needs an STA thread and fails with `8001010D` from an MTA thread. Tested with one and with several tabs.
4. `IFolderView2` returns the item, and `SIGDN_FILESYSPATH` its full path.
   - Matching: in Explorer the UIA `AutomationId` is the item index. On the desktop it is empty, so siblings are counted. Both were tested; the name is compared as well.
   - Fallback: match by display name. With hidden extensions, `a.mp4` and `a.mkv` can look the same; if several items match, no preview opens.
5. If the extension is not in the video list, the result is empty.

Joining the folder path and the display name is not enough: it gives wrong paths with hidden extensions, in search results and in libraries.

**OneDrive:** files with `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS` are skipped. Otherwise moving the cursor around would download them.

### 4.3 State machine
`Idle → Waiting → Open → Idle`

Every request carries a sequence number and late results are dropped. Otherwise moving quickly would open the wrong video.

### 4.4 Preview window
- Styles: `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`. It never takes focus or shows in the taskbar.
- Shown with `SWP_NOACTIVATE`; `DwmSetWindowAttribute` rounds the corners.
- The window must never be under the cursor. That would interrupt detection and make the window flicker. The 16 px gap prevents it.
- It is not shown until the first frame is ready, so there is no black box.
- When a video needs a different window size, the window resizes while hidden and appears once mpv reports drawing at that size (150 ms at most). Otherwise the picture looked squashed for about 60 ms.
- Per-Monitor V2 DPI.

### 4.5 Player
The preview window and libmpv run in a separate helper process (`LivePreview.exe --player`). When they ran in the main process, about 150 MB was not returned even after libmpv was closed. Ending the process returns all of it.

1. It does not start with the app.
2. When the cursor reaches a video, it starts during the 300 ms delay and sets up the GPU.
3. While it runs, videos are switched with `loadfile` in the same process. The window follows the cursor by itself.
4. The process ends 30 seconds after the last preview (`settings.json`: `UnloadAfterSeconds`).
5. If the player crashes, the main app keeps running and skips that file.

```
wid=<window HWND>    hwdec=auto-safe   aid=no         sid=no
start=10%            loop-file=inf     hr-seek=no     osc=no
idle=yes             profile=fast      input-default-bindings=no
```

`stop` is sent whenever the preview closes. Renaming a file while it plays was tested and works. Deleting **[verify]**.

## 5. Project structure

```
LivePreview/
├─ LivePreview.slnx
├─ src/LivePreview/
│  ├─ Program.cs               startup, single instance check, --probe diagnostics
│  ├─ TrayIcon.cs              tray icon and menu
│  ├─ Settings.cs              %APPDATA%\LivePreview\settings.json
│  ├─ HoverController.cs       timer, queries, opening and closing
│  ├─ HoverState.cs            state machine
│  ├─ ExplorerItemResolver.cs  path of the file under the cursor
│  ├─ PlayerClient.cs          starts and manages the helper process
│  ├─ PlayerHost.cs            the helper process itself
│  ├─ PreviewForm.cs           preview window
│  ├─ PreviewPlacer.cs         size and position
│  └─ MpvPlayer.cs             libmpv loading and playback
├─ scripts/                    libmpv download, packaging, icon
└─ tests/LivePreview.Tests/    placement and state transitions
```

`LivePreview.exe --probe` prints the path of the file under the cursor to the console.

## 6. Measurements

| Metric | Goal | Measured |
|---|---|---|
| First frame after the delay, player running | < 200 ms | 47-119 ms; 91-169 ms if the shape changes |
| First frame after the delay, player not running | < 400 ms | 141-420 ms |
| Idle CPU | < 0.5% | 0.00% |
| Idle memory (player not running) | < 60 MB | 48 MB (11 MB private) |
| Extra memory while playing (1080p) | < 250 MB | 251-257 MB, borderline |

Measured on December 24, 2026 with generated test videos (H.264 1080p, HEVC 4K, vertical H.264, MPEG-4 AVI) on a PC with an RTX 5070.

## 7. Risks

| Risk | Mitigation |
|---|---|
| A Windows update changes the internals of Explorer | Detection lives in one class; if no path is found, simply no preview opens |
| Explorer's own info tip overlaps | The tip usually appears below the cursor, the preview above |
| Slow network drive | Loading is canceled after 2 seconds |
| Memory is not returned when libmpv closes (it happened) | The player runs in a separate process, and ending it returns the memory |
| Broken video | The file is skipped for the rest of the session |

## 8. Requirements

- **.NET SDK:** 10 or later
- **libmpv:** `src/LivePreview/lib/libmpv-2.dll`, downloaded by `scripts/get-libmpv.ps1` (LGPL build from zhongfly/mpv-winbuild)
- **Untested:** display scaling other than 100% and multiple monitors **[verify]**
