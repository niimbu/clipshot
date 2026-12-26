<p align="center">
  <img src="docs/images/velvetshot-logo.png" alt="VelvetShot logo" width="88" height="88">
</p>

<p align="center">
  <img src="docs/images/velvetshot-banner.png" alt="VelvetShot" width="720">
</p>

<p align="center">
  <b>A screenshot tool that stays out of the way until you need it.</b><br>
  Press a key, drag a region or grab every display, mark it up in place,<br>
  then copy with <kbd>Space</kbd> or save a PNG. Record a region or every display to an MP4 on this PC.
</p>

<p align="center">
  <a href="https://github.com/niimbu/clipshot/releases/latest"><img src="https://img.shields.io/badge/Download-latest%20release-7900DF?style=for-the-badge&labelColor=210E33" alt="Download latest release"></a>
</p>

<p align="center">
  <a href="#why-velvetshot">Why VelvetShot</a> ·
  <a href="#see-it">See it</a> ·
  <a href="#what-it-does">What it does</a> ·
  <a href="#install">Install</a> ·
  <a href="#use-it">Use it</a> ·
  <a href="#shortcuts">Shortcuts</a> ·
  <a href="#privacy">Privacy</a> ·
  <a href="#development">Development</a>
</p>

<p align="center">
  <a href="https://github.com/niimbu/clipshot/actions/workflows/build.yml"><img src="https://github.com/niimbu/clipshot/actions/workflows/build.yml/badge.svg" alt="Build"></a>
  <a href="https://github.com/niimbu/clipshot/releases/latest"><img src="https://img.shields.io/github/v/release/niimbu/clipshot?color=7900DF&label=release" alt="Latest release"></a>
  <a href="https://github.com/niimbu/clipshot/releases"><img src="https://img.shields.io/github/downloads/niimbu/clipshot/total?color=C424F9" alt="Downloads"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-0078D4" alt="Windows 10 | 11 x64">
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-16181D" alt="MIT license"></a>
</p>

> [!IMPORTANT]
> **Get VelvetShot only from this repository’s [Releases](https://github.com/niimbu/clipshot/releases/latest).**  
> Each release ships `VelvetShot.exe`, `VelvetShot.zip`, and `SHA256SUMS.txt`. Prefer the [one-line installer](#one-line-installer) or those assets. Nobody from VelvetShot will ask you to paste a random command from a comment or DM.

> [!WARNING]
> **Windows SmartScreen may say “Windows protected your PC” on first launch.**  
> Tagged builds are published from this repo’s GitHub Actions. Signing via [SignPath](https://signpath.io/) OSS is in progress; until then releases can be unsigned. Click **More info → Run anyway**, or use the installer (it clears the download mark). Details: [docs/RELEASING.md](docs/RELEASING.md).

---

## Why VelvetShot

<table>
  <tr>
    <td width="33%" valign="top">
      <h3>Hotkey → capture</h3>
      Lives in the tray with global shortcuts. <kbd>PrtScn</kbd> starts a region on any display. <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>1</kbd> grabs every screen. <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>R</kbd> starts or stops a recording. Capture, overlay, editor, and recording shortcuts are editable in Settings.
    </td>
    <td width="33%" valign="top">
      <h3>Annotate before you share</h3>
      Pen, highlighter, arrows, shapes, text, numbered steps, blur, and pixelate — drawn on the capture itself. <kbd>Space</kbd> copies and closes (default).
    </td>
    <td width="33%" valign="top">
      <h3>Free and yours</h3>
      No account, no ads, no telemetry. Screenshots never leave this PC unless you paste or save them. MIT licensed, every line here to read.
    </td>
  </tr>
</table>

### Compared to what you already have

Honest feature check — not a speed race. VelvetShot aims to be the calm middle: lighter than a full ShareX toolkit, more annotate-ready than Snipping Tool, simpler than Greenshot’s older desktop footprint.

| | VelvetShot | Snipping Tool | Greenshot | ShareX |
|---|:---:|:---:|:---:|:---:|
| Region + multi-monitor | Yes | Yes | Yes | Yes |
| Local screen recording | Yes (region / all displays) | Yes | — | Yes |
| Annotate before copy | Yes (in place) | Limited | Yes | Yes |
| Blur / pixelate | Yes | — | Limited | Yes |
| Numbered steps | Yes | — | — | Plugins / workarounds |
| Tray + global hotkeys | Yes | Partial | Yes | Yes |
| Configurable shortcuts | Yes | Limited | Yes | Yes |
| Local only / no account | Yes | Yes | Yes | Optional uploads |
| Open source | MIT | — | GPL | GPL |
| Feels like one job | Capture → mark → copy | Capture | Capture + editor | Capture + upload + automate |

If you want a Swiss-army workflow with a hundred destinations, use ShareX. If you want **press a key, mark it, paste it**, use VelvetShot.

---

## See it

<p align="center">
  <img src="docs/images/velvetshot-hero.gif" alt="VelvetShot: hotkey, region, annotate, copy" width="720"><br>
  <sub>Region → annotate → <kbd>Space</kbd> to copy.</sub>
</p>

<br>

<p align="center">
  <img src="docs/images/velvetshot-hub.png" alt="VelvetShot capture-first hub" width="620"><br>
  <sub><b>Hub.</b> Capture first. Full page asks which window or browser to stitch. Settings opens on the right.</sub>
</p>

<br>

<p align="center">
  <img src="docs/images/velvetshot-region.png" alt="Region selection with dimmed desktop" width="820"><br>
  <sub><b>Region.</b> Drag on any display. Outside dims. Wheel scrolls the page underneath. Release the drag to open the editor and tool panel. Hold <kbd>Shift</kbd> for a square. Esc or right-click cancels.</sub>
</p>

<br>

<p align="center">
  <img src="docs/images/velvetshot-editor.png" alt="Annotation editor on a capture" width="820"><br>
  <sub><b>Editor.</b> Tools and colors on a compact bar. <kbd>Space</kbd> copies. Save writes a PNG. Esc discards. Those keys are editable.</sub>
</p>

<br>

<p align="center">
  <img src="docs/images/velvetshot-settings.png" alt="Settings expander with shortcuts and region dim" width="620"><br>
  <sub><b>Settings.</b> Opens on the right of the hub. Choose screenshot and recording folders, remap grouped shortcuts, and tune startup and region dim 0–90%. Changes save immediately.</sub>
</p>

---

## What it does

- **Capture.** Region on any monitor, every connected display, or a window or browser’s full page.
- **Record.** Region or every display to an MP4 in `Videos\VelvetShot`, or a folder you choose in Settings. Stop saves; Cancel discards. No microphone, no system audio, no upload.
- **Annotate.** Pen, highlighter, arrow, line, rectangle, ellipse, text, numbered steps, and stickers (emoji + tintable icons) — with thickness, opacity, arrow type, outline style, and size you can tune while drawing or after select.
- **Privacy.** Blur and pixelate with live preview; move, rescale, and dial strength / block size afterward.
- **Edit.** Select, recolor with the swatches, move, endpoint grips, box handles, eraser, undo / redo.
- **Ship it.** Copy to clipboard or save a PNG. Nothing is uploaded.
- **Stay ready.** Tray presence, Start with Windows, in-app update check from GitHub Releases.

<details>
<summary><b>Every feature in detail</b></summary>

### Capture

**Region.** Drag the area you want. The desktop outside the selection dims; the **Region dim** slider runs from 0% (outside stays fully visible) to 90%. Scroll the mouse wheel to move the page, navigator, or other content underneath. Release the drag to open the editor and tool panel on that crop. Hold <kbd>Shift</kbd> while dragging for a square. Right-click or <kbd>Esc</kbd> cancels. Overlay keys can be changed in Settings. A drag smaller than a few pixels is ignored. Works on the primary display and on secondary monitors. After the editor opens, <kbd>Space</kbd> copies the capture.

**Full screen.** Captures every connected display, then opens the editor across them. **Save PNG** on the full-screen card writes every display without opening the editor.

**Full page.** Choose **Full page** on the hub, or press the Full page key (default <kbd>F</kbd>) from anywhere. A dialog lists open windows and browsers by app name and window title. Pick one, or press <kbd>Esc</kbd> to cancel. VelvetShot brings that window forward and stitches its full page, starting at the top. Capture stops when scrolling no longer changes the content or the stitch reaches 12,000 px, 40 frames, or 20 megapixels. <kbd>Esc</kbd> or right-click aborts the stitch. A capture that hits the limit keeps what was already stitched. The Full page key can be changed in Settings.

### Recording

**Region.** Same overlay as a screenshot: dim outside the selection, wheel to scroll, <kbd>Shift</kbd> for a square, Esc or right-click to cancel. After you release the drag, VelvetShot records that area.

**Every display.** Records the combined desktop of every connected monitor.

**Controls.** A small always-on-top bar shows elapsed time, **Stop**, and **Cancel**. Stop writes the MP4. Cancel discards it. The default start/stop shortcut is <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>R</kbd>; while idle it starts a region recording. Closing the hub still hides VelvetShot to the tray and recording continues.

**Files.** Recordings stay on this PC. The default folder is `%USERPROFILE%\Videos\VelvetShot`. Settings can point recordings and screenshot Save dialogs at folders you choose. Files are named `VelvetShot-yyyyMMdd-HHmmss.mp4`. After a recording is saved, a notice offers **Show in folder**. This version records video only — no microphone and no system audio. Window recording is not included.

### Annotation

**Draw.** Pen and highlighter (hold <kbd>Shift</kbd> for a straight stroke). Arrow and line (hold <kbd>Shift</kbd> for axis-aligned). An arrow can be one-way, two-way, or an open chevron, and its head grows and shrinks with the thickness. Rectangle, area highlight, and ellipse (hold <kbd>Shift</kbd> for square / circle). Line, rectangle, and ellipse outlines can be solid or dashed. Area highlight keeps the chosen box clear, draws a thin colored border around it, and dims the rest of the capture. Several boxes can stay clear together. The color swatches set that border. Opacity sets how dark the dimmed area is. The hold-to-constrain key is editable.

**Callouts.** Text labels: click to place, type, <kbd>Enter</kbd> starts a new line, click elsewhere to commit, <kbd>Esc</kbd> cancels that label. <kbd>Space</kbd> does not copy while the text field is focused. Numbered steps with styles **1**, **a**, **1.1**, or **1a** (the constrain hold key or Sub nests outline children). Stickers: pick an emoji or tintable icon, click the capture to place; hover a stamp to move or resize; swatches recolor icon stamps.

**Colors.** Red, orange, yellow, green, blue, purple, white, black. With an annotation selected, a swatch recolors that mark (pen, highlight, shapes, area highlight borders, text, numbers).

**Options strip.** Under the toolbar: thickness for pen / shapes, arrow type (one-way / two-way / open), solid or dashed outline for line / rectangle / ellipse, thickness + opacity for highlight, opacity for area highlight, size for text / numbers, numbering style (1 / a / 1.1 / 1a), strength for blur, block size for pixelate. The controls edit the selection when one is active; otherwise they set the next draw. Changing thickness on an arrow also resizes its head.

**Privacy.** Blur and pixelate preview on the capture. Hover the box to move it, drag its handles, or tune strength. Hold <kbd>Shift</kbd> while creating or resizing to keep it square.

### Editing

**Select.** Hover a mark that is already on the capture to move it, drag its handles to resize it, or change its color and options. This works while another drawing tool is active. Lines and arrows have endpoint grips. Shapes, blur, and pixelate have box handles. Click empty space to keep drawing. The Eraser still removes the mark under the pointer. <kbd>Delete</kbd> removes the selection, or the last annotation when nothing is selected.

**Eraser.** Scrub pen strokes, shapes, text, and numbers. It removes only the top mark under the pointer, so a number sitting on pixelation does not delete the pixelation.

**History.** <kbd>Ctrl</kbd>+<kbd>Z</kbd> undoes one mark. <kbd>Ctrl</kbd>+<kbd>Y</kbd> or <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Z</kbd> redoes. Pixelation and a number on top of it stay separate in the stack.

### App shell

**Tray.** Closing the main window hides VelvetShot to the tray; shortcuts stay active. The first time, a balloon says so. Double-click the icon or choose **Open VelvetShot** to bring the window back. The tray menu can start a region or full-display recording, and can stop or cancel while a recording is running. **Exit** quits; if a recording is in progress it is stopped and saved first.

**Shortcuts.** Defaults include <kbd>PrtScn</kbd> (region), <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>1</kbd> (full screen), <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>R</kbd> (recording), overlay cancel/square, and the editor copy, close, undo, redo, delete, and constrain keys. Click a field, press a combination, it saves immediately. Hold-to-constrain fields take a single key. **Reset** restores defaults. Duplicate combos for actions that can fire together are rejected, including a recording combo already used by region or full-screen capture. If Windows will not register a capture combo, the status line says so.

**Startup.** Optional “Start VelvetShot in the tray when I sign in to Windows” (current-user Run entry — not a service).

**Settings file.** `%APPDATA%\VelvetShot\settings.json` stores the shortcuts, region-dim value, and numbering style.

**Updates.** In-app **Updates** checks GitHub Releases. A banner and tray item appear when a newer version exists. **Update now** downloads `VelvetShot.exe` from this repo, replaces the app, and reopens it. Store builds update through the Store instead.

</details>

---

## Install

Windows 10 or 11, **64-bit**. Releases are self-contained — you do not need the .NET SDK to run VelvetShot.

### One-line installer

In PowerShell:

```powershell
irm https://raw.githubusercontent.com/niimbu/clipshot/main/install.ps1 | iex
```

This downloads the latest `VelvetShot.exe` into `%LOCALAPPDATA%\Programs\VelvetShot`, clears the download mark, and creates a Start Menu shortcut. If VelvetShot is already running, it closes first so the file can be replaced. Then launch from the Start Menu or:

```powershell
& "$env:LOCALAPPDATA\Programs\VelvetShot\VelvetShot.exe"
```

### Portable

Download **`VelvetShot.exe`** or **`VelvetShot.zip`** from the [latest release](https://github.com/niimbu/clipshot/releases/latest). Run `VelvetShot.exe`. Settings still live in `%APPDATA%\VelvetShot\settings.json`.

### Uninstall

```powershell
irm https://raw.githubusercontent.com/niimbu/clipshot/main/uninstall.ps1 | iex
```

More on distribution and checksums: [docs/DISTRIBUTION.md](docs/DISTRIBUTION.md). Store packaging: [docs/MICROSOFT_STORE.md](docs/MICROSOFT_STORE.md).

---

## Use it

1. Launch VelvetShot — it stays in the tray so hotkeys work with the window closed.
2. Press <kbd>PrtScn</kbd> (region) or <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>1</kbd> (every display), or use the hub buttons.
3. For a region, scroll the wheel if you need more of the page, then drag and release. The editor and tool panel open on that crop. <kbd>Shift</kbd> = square. Esc / right-click = cancel. For a whole page, press <kbd>F</kbd> or use **Full page** on the hub, pick the window or browser, and wait for the stitch. Esc cancels the picker.
4. Annotate on the capture. Pick a tool and a color. Use the options strip for thickness, opacity, blur strength, and sizes. Select a mark, then a swatch, to recolor it.
5. <kbd>Space</kbd> copies and closes. **Save** writes a PNG (`VelvetShot-yyyyMMdd-HHmmss.png` suggested). Esc discards.
6. To record, use **Record region** or **Record displays** on the hub or tray, or press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>R</kbd> for a region. **Stop** saves an MP4 under Videos\VelvetShot, or the recording folder chosen in Settings. **Cancel** discards it.

That is the whole loop: **capture → mark → paste somewhere else.** Recording is a separate local MP4.

---

## Shortcuts

Every shortcut below except text-box editing keys can be changed in Settings. The table lists the defaults.

| Where | Keys | What it does |
|---|---|---|
| Anywhere | <kbd>PrtScn</kbd> | Start a region capture (default) |
| Anywhere | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>1</kbd> | Capture every display (default) |
| Anywhere | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>R</kbd> | Start a region recording, or stop and save if one is running (default) |
| Region overlay | drag | Choose the area; release opens the editor and tool panel |
| Anywhere | <kbd>F</kbd> or **Full page** | Choose a window or browser, then stitch its full page, up to 12,000 px (default) |
| Region overlay | <kbd>Shift</kbd> while dragging | Keep the selection square (default hold key) |
| Region overlay | right-click or <kbd>Esc</kbd> | Cancel |
| Editor | <kbd>Space</kbd> | Copy and close (ignored while typing text) |
| Editor | <kbd>Esc</kbd> | Clear the selection, or discard the capture |
| Editor | <kbd>Esc</kbd> while typing | Cancel the text label |
| Editor | <kbd>Enter</kbd> | New line while typing a text label (not remappable) |
| Editor | <kbd>Ctrl</kbd>+<kbd>Z</kbd> | Undo |
| Editor | <kbd>Ctrl</kbd>+<kbd>Y</kbd> | Redo |
| Editor | <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Z</kbd> | Redo (alternate) |
| Editor | <kbd>Delete</kbd> | Delete selection (or last mark) |
| Editor | <kbd>Shift</kbd> | Straight / square / axis-aligned constraints (default hold key) |
| Update dialog | <kbd>Esc</kbd> | Close the dialog unless an update is installing |

Caret movement, <kbd>Backspace</kbd>, and <kbd>Ctrl</kbd>+<kbd>C</kbd> / <kbd>V</kbd> / <kbd>X</kbd> inside a text label stay ordinary text editing.

---

## Privacy

VelvetShot captures the screen **on your computer**. Images go to the clipboard or a folder you choose. Recordings are saved as MP4 files on this PC and are never uploaded. There is **no telemetry** and **no account**.

GitHub installs talk to the network only when you:

- check for updates (`api.github.com`)
- download an update (`github.com` release assets)

Microsoft Store installs do not use those GitHub update calls; they update through the Store.

---

## Development

Build with the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows x64:

```powershell
git clone https://github.com/niimbu/clipshot.git
cd clipshot
dotnet build ClipShot.slnx -c Release
dotnet run --project src/ClipShot.App/ClipShot.App.csproj -c Release
```

WPF for the UI; Windows Forms for the tray icon and screen copy helpers. Branding scripts under `assets/branding/` build the `.ico` / Store tiles (ImageMagick). CI publishes a self-contained `win-x64` exe; a `v*` tag also creates the GitHub Release assets.

[Distribution](docs/DISTRIBUTION.md) · [Microsoft Store](docs/MICROSOFT_STORE.md) · [Releasing](docs/RELEASING.md) · [Roadmap](docs/ROADMAP.md) · [Launch kit](docs/LAUNCH.md)

Issues and pull requests are welcome. For a bug, include your Windows version and steps to reproduce.

### Code signing

Published by [niimbu](https://github.com/niimbu) from this repository’s Actions. SignPath OSS signing is configured in docs; until secrets are live, tagged releases may be unsigned and SmartScreen can warn. See [docs/RELEASING.md](docs/RELEASING.md).

---

## License

[MIT](LICENSE) — © 2026 VelvetShot contributors.

<p align="center">
  Made for people who just need a clean shot.<br>
  If VelvetShot becomes your everyday screenshot tool, a star helps others find it.
</p>

<p align="center">
  <a href="https://star-history.com/#niimbu/clipshot&Date"><img src="https://api.star-history.com/svg?repos=niimbu/clipshot&type=Date" alt="Star history" width="600"></a>
</p>
