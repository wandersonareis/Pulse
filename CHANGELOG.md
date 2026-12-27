# Changelog

All notable changes to Pulse are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.0.0] - 2026-12-27

### Return to the project

- Development resumed after **665 days, 15 hours, 8 minutes and 26 seconds**
  away (1 year, 9 months and 28 days). The gap runs from the last commit before
  the hiatus (`42424b2`, 2025-01-10 22:28:30 -03:00) to the restart on
  2026-11-07 (`6f93207`, 13:36:56 -03:00).

### Added

- Native filelist crypto for Final Fantasy XIII-2 and Lightning Returns:
  detect plain, crypto-header and encrypted filelists, decrypt on read and
  write encrypted listings with checksum validation. Replaces the bundled
  `ffxiiicrypt.exe`.
- ZTR container and text-unit layer: scan, read and write text inside WPD
  containers, with configurable compression mode and tie rule.
- File commander support for ZTR text units, both loose and inside WPD
  containers: browse, preview, extract and inject, rebuilding the container
  around the new payload.
- Part-3 `db/ai/npc/pack` containers are classified by magic and presented as
  text tables; Part-3 filelist names resolve to their `white_*.bin` archives,
  DLC listings are included and Part-3 listings are written through
  `ArchiveListingWriterV3`.
- Steam library discovery backed by a managed VDF parser (key-values, library
  folders, app manifest and path normalization), resolving the game across all
  Steam library folders; Steam registry lookup runs as a fallback.
- `Pulse.YkdProbe` analysis/export tool and `docs/ykd-format.md` reference for
  the YKD format.
- `Pulse.Tests` xUnit test suite covering legacy/modern VDF parsing, ZTR
  unpack/pack round-trips that preserve sibling records, and FFXIII text
  encoding.
- `FFXIIIEncodingMap.TryValueToIndex` and canonical font blocks for symbols
  (`0x8540..7E`) and Latin extended letters (`0x859F..DE`).

### Changed

- Migrated every project to SDK-style .NET 10 (`net10.0-windows`) and the
  latest C# language version. **Breaking:** requires the .NET 10 runtime/SDK.
- Rewrote `Pulse.DirectX` on WPF/Pfim, replacing SharpDX while keeping the
  DDS/Gtex API intact, and updated the preview/encoding consumers.
- Modernized dependencies (Xceed Toolkit, NAudio 3.x, Ookii dialogs,
  System.Management) and registered the code-page provider.
- Reworked `ValueToIndex`/`IndexToValue` in the FFXIII encoding map and removed
  `FFXIIITextTagAccents` and accent entries from `GameEncoding`.
- Merged the Steam registry lookup into `GameLocationSteamLibraryProvider`
  (trying both registry hives and views), removing the standalone
  `GameLocationSteamRegistryProvider`, `GamePathRegistryProvider` and their
  language strings.
- Archive tree hardening: normalized entry paths, kept text units out of the
  generic archive injector and allowed hosts to disable zone expansion;
  preserved the source ZTR type on injection.
- Updated `README.md` with supported games and format information.
- Translated remaining hardcoded Russian UI strings to English.
- Made the version lookup safe for single-file publishing.

### Fixed

- Rebuilt WPD text containers through `ZtrContainer.WriteText` and located the
  ZTR record by type instead of a fixed index, keeping the record table
  consistent when the text size changes.

### Removed

- Removed the `Yusnaan` project from the repository and solution.
- Removed `DifferenceEngine`, which was only referenced by Yusnaan, from the
  repository and solution.
- Removed the legacy `Pulse.Gui` and `Pulse.OpenGL` projects and the unused
  `Legacy` submodule reference.
- Removed the unused `HexTypeEditor` and its `Be.Windows.Forms.HexBox`
  dependency.
- Removed the dead WPD unpack helpers and the bundled `ffxiiicrypt.exe`
  resource.

[1.0.0]: https://github.com/wandersonareis/Pulse/releases/tag/v1.0.0
