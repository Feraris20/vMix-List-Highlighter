# vMix List Highlighter

A Windows tray app that highlights the current clip in the vMix List panel and lets you reorder clips by dragging them.

## Features

- **Playback colors.** The current filename appears in bold white on red while playing and on blue when paused or finished. Disabled clips receive no highlight.
- **Row tracking.** The highlight follows the clip as the list scrolls or advances. It stays visible when another app has focus and the row is still on screen.
- **Drag-and-drop sorting.** Drag a clip to the gold insertion line. Use Ctrl-click for individual clips or Shift-click for a range, then drag the selection as a group. Clips keep their relative order. Release outside the list to cancel.
- **Mouse-wheel scrolling.** The helper adds wheel scrolling on vMix 29 and uses native scrolling on vMix 30.

![Playback highlighting example](docs/images/playback.png)

### Video demos

#### Playing

![Red highlight following the playing clip](docs/images/demo-playing.gif)

[Open playing MP4](docs/videos/playing.mp4)

#### Stopped

![Blue highlight showing the loaded clip while playback is stopped](docs/images/demo-stopped.gif)

[Open stopped MP4](docs/videos/stopped.mp4)

#### Drag and drop

![Reordering a clip using the gold insertion line](docs/images/demo-drag-and-drop.gif)

[Open drag-and-drop MP4](docs/videos/drag-and-drop.mp4)

#### Original vMix behavior

![Native vMix list selection for comparison](docs/images/demo-original.gif)

[Open original vMix MP4](docs/videos/original.mp4)

## Fix Rootic Audio on Browser Input

Open an input's gear window, then select it under **Pin and Hide vMix Window** in the tray menu. The native settings window stays on top, becomes nearly invisible and click-through, and disappears from the taskbar. Select it again to restore it.

For automatic pinning, name a transparent Colour input **`PINANDHIDEME`** and open its gear window. This can help on systems where Web Browser Input audio distorts when vMix is covered. Opening another input's gear restores the shared settings window and removes its always-on-top setting. Reopen the named input's gear window to reapply the workaround.

## Run

1. Enable the vMix Web Controller on port 8088. The helper reads playback status from `http://127.0.0.1:8088/api`.
2. Run `ListHighlighter.exe` on the same PC, in the same Windows desktop session as vMix.
3. Open the **List** panel in vMix and choose a List input.

Right-click the tray icon and select **Start with Windows** to launch the helper at sign-in. Select **Exit highlighter** to close it. The helper can start before vMix.

## Build

From the project folder, run this in PowerShell on 64-bit Windows with the .NET Framework 4.x compiler installed:

```powershell
.\build.ps1
```

The script writes `ListHighlighter.exe` into the project folder.

The [Windows build workflow](https://github.com/Feraris20/vMix-List-Highlighter/actions/workflows/build.yml) also runs on pushes, pull requests, and manual requests. Download the executable from the successful run's **Artifacts** section.

## Release

Update the changelog and push the release commit to `main`. Run the release command with a new version.

```powershell
gh workflow run release.yml --ref main -f version=v1.1.0
```

The [Windows release workflow](https://github.com/Feraris20/vMix-List-Highlighter/actions/workflows/release.yml) builds the selected commit and publishes a GitHub release with a portable Windows x64 ZIP. You can also use **Run workflow** and enter the version on that page. Find the published ZIP and notes on the [Releases page](https://github.com/Feraris20/vMix-List-Highlighter/releases).

## Compatibility

Highlighting and sorting have been tested on vMix 29 and 30. Native scrolling was verified on vMix 30.0.0.39. The latest version-detection change for vMix 29 was tested with a Windows list control; a live vMix 29 retest is pending.
