# Changelog

This file records notable changes to vMix List Highlighter. It follows the [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format.

## [Unreleased]

## [1.1.0] - 2026-12-18

### Added

- Pin and fade native vMix settings windows, make them click-through, and remove their taskbar thumbnails.
- Automatically apply pin-and-hide when the settings window for an input named `PINANDHIDEME` opens.
- Add Windows builds and manual draft release packaging through GitHub Actions.

### Fixed

- Restore and unpin the shared settings window when vMix switches it to another input.
- Keep highlights steady when vMix regains focus and hide them when Large Preview covers the row.

## [1.0.0] - 2026-12-07

### Added

- Highlight the current clip in red during playback and blue when paused or finished. Hide the highlight for disabled clips.
- Track the highlighted row through scrolling and automatic clip advance.
- Reorder single clips or Ctrl- and Shift-selected groups with a gold insertion line.
- Provide wheel scrolling on vMix 29 and use native wheel scrolling on vMix 30.
- Offer optional startup at Windows sign-in through the tray menu.

[Unreleased]: https://github.com/Feraris20/vMix-List-Highlighter/compare/v1.1.0...HEAD
[1.1.0]: https://github.com/Feraris20/vMix-List-Highlighter/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/Feraris20/vMix-List-Highlighter/releases/tag/v1.0.0
