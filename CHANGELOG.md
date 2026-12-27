# Changelog

## 2.1.0

- **Fixed: crashes when clicking preview toolbar buttons (delete, rotate, view modes, zoom) and switching pages.** `v2.0.2` disposed `SoftwareBitmap` immediately after `SoftwareBitmapSource.SetBitmapAsync`, causing WinUI 3's background `AsyncCopyToSurfaceTask` to fail-fast (`RO_E_CLOSED` / `0xC000027B`) whenever a preview or thumbnail was re-uploaded to a surface. Decoded previews and thumbnails now copy synchronously into a self-owned `WriteableBitmap` before disposing the `SoftwareBitmap`, keeping memory low while eliminating the crash completely.
- **Fixed: Windows OCR, WinRT scanning, and `WinRT.Runtime 2.2.0.0` assembly mismatch.** Removed the stale `WindowsSdkPackageVersion` pin (`10.0.19041.41`) that caused `SimpleScan.WinUI` to ship an older `WinRT.Runtime` than `SimpleScan.Core` (`2.2.0.0`). CI now verifies `WinRT.Runtime` version alignment and exercises every preview toolbar button on real loaded pages.
- **Fixed: broken and reversed rotation icons.** Added `RenderTransformOrigin="0.5,0.5"` and aligned the rotate-left (counter-clockwise) and rotate-right (clockwise) icons so they sit cleanly centered in their 32×32 buttons with accurate directions.
- **Fixed: page Grid view stability and usability.** Replaced the plain `ItemsControl` + `ItemsWrapGrid` (an unsupported WinUI 3 pairing that lacked scrolling and could crash on collection updates) with a native `GridView` featuring selection highlight, scrolling, right-click page actions, and double-click to open a page in Single view. Empty state now stays visible when switching to Grid view with no pages.
- **Fixed: zoom toolbar and preview fitting.** The zoom percentage now initializes to `100%` instead of leaving an empty gap, zoom buttons disable cleanly in Grid view and empty state, and pages fit cleanly inside the preview viewport at 100% before zooming.
- **Fixed: printing and sharing native interop.** Corrected `StartDocW`'s x64 return type, replaced `Marshal.FreeHGlobal` with Win32 `GlobalFree` for `PRINTDLGW` handles, enabled `HALFTONE` scaling for sharper printed text, ensured print session cleanup on errors, and released the COM pointer in `NativeShell.ShareFile`.
- **Fixed: subtle state and workflow bugs.** Switching scanners now refreshes device capabilities immediately, scanner refresh events are coalesced safely, the Cancel button properly re-enables for subsequent scans, 1200 DPI survives restarts, `Status_PagesScanned` passes both count and DPI, keyboard shortcuts respect busy/empty state, and Settings scanner toggles no longer fire spurious writes when expanding the list.
- **WinUI 3 Fluent Design polish.** Unified card surfaces (`CardBackgroundFillColorDefaultBrush`) across the command bar, preview pane, booklet second page, page strip, and Settings cards; added Fluent icons and full-width alignment to Settings cards; polished title bar button styling; and localized tooltips, pluralized page counts ("1 page" / "صفحة واحدة"), and status messages in both English and Arabic.

## 2.0.2

- **Fixed: Settings crashed the app.** Two things in that page failed as it was built: the JPEG quality slider pushed its value to its own minimum while the label beside it did not exist yet, and fourteen card headings carried a dot in their resource id, which Windows does not accept. The page opens now, in English and in Arabic, and the test build opens it and leaves it on every run so this cannot come back quietly.
- **Fixed: one scanner listed twice.** The Windows scanner API and the older WIA one name the same device differently, so the two lists never matched and the same scanner appeared twice. The two lists are merged by device name now, and the Windows entry wins.
- **Fixed: a preview scan showed nothing.** A preview taken before the first real page left the canvas on the empty state; the preview is displayed and labelled as a preview.
- **Fixed: Save this page saved the whole document.** It exports the page it was opened on, in the image format chosen in Settings instead of always JPEG. Save as images no longer both opens its menu and starts saving.
- **Fixed: Share sent an empty request.** The share request was completed before the file had been read; it is now held open until the file is attached, and the previous share's handler is removed instead of piling up.
- **Fixed: previews held their memory.** The decoded bitmap behind every preview and thumbnail is released as soon as the image has it.
- **Fixed: printing froze the window.** The dialog still opens on the window's thread, but the pages are drawn on a background thread, and the document actions are unavailable while a job is being sent.
- **Fixed: resolution and colour lists came from the wrong source.** A scanner's options are the union of what its glass and its feeder can do, instead of only the feeder's when a feeder is fitted.
- **A quieter toolbar.** The command bar holds the five document actions. Rotate, delete, the three view modes and zoom sit in the preview header, one click each, instead of behind the overflow menu.
- **Add page follows the pages.** It sits at the end of the page strip rather than alone at the far edge of the window.
- **Settings remembers an update.** Opening it no longer replaces an update already found with "not checked yet".
- **Ctrl+comma opens Settings, Escape leaves it.** Page thumbnails and their menu are translated in both languages.

## 2.0.1

- **Fixed: the Scan button.** It was a split button painted with the accent brushes by hand, and the accent fill did not survive the control's own states: in dark mode it drew as a near-black bar with dim text, which read as a disabled or half-drawn button even with a scanner picked. Scan is now a normal accent button next to a small options button, so it keeps its contrast in light and dark and looks disabled only when it is.
- **Fixed: the Scan button's enabled state.** Whether a scan can start is now one rule in one place, a scanner is picked and nothing else is running, and the button, the empty-state Scan now button and the add-page button all read it.
- **The scan bar stays put.** The cards above it scroll, the bar does not, so a short window loses settings to scrolling instead of cutting the Scan button. The window also has a minimum size now, so the bar and the status line always have room.

## 2.0.0

- **A new window.** Windows draws the caption buttons itself again, so Snap Layouts, the close hover and right-to-left mirroring are the real ones instead of a redrawn copy. The workspace and Settings are two pages: Back returns to the document.
- **A cleaner workspace.** Scanner, source, colour mode, resolution and paper size sit in one rail, with the rest under Advanced settings. The document actions are a command bar above the page, and the page strip reorders by dragging.
- **Settings is a page, not a dialog.** Appearance and language, save and export, text recognition, scanners, updates and about, each in its own card. The update button works now that it is not inside the dialog that was blocking it.
- **Windows scanner engine.** The app uses Windows.Devices.Scanners where it can: scanners appear and disappear on their own, the resolution and colour lists come from the device, a scan can be cancelled in the hardware, and Preview scan is offered when the scanner supports it. WIA stays for older devices.
- **Pages on disk.** A page is written to a temp session folder instead of being kept in memory, so a twenty-page 600 DPI document no longer costs gigabytes of RAM. The folder is removed when the window closes, and one left by a crash is cleaned up on the next start.
- **Rotation without re-encoding.** Rotating a page turns the preview, not the full-resolution file; the full turn happens once, during export.
- **Fixed: the document feeder.** FEED_READY was read as a paper jam, so a loaded feeder refused to scan. Only a real jam or an empty feeder is reported now.
- **Fixed: feeder and paper-size settings.** These are device properties in WIA; they are read and written on the device first, with the scanning item as a fallback, which is why some drivers ignored them.
- **Fixed: the flatbed.** The flatbed source is selected explicitly, so a driver that stayed in feeder mode now scans from the glass.
- **Fixed: the searchable text layer on turned pages.** The invisible text was mapped from the already-turned image, which swapped its sides a second time at 90 and 270 degrees and pushed the text off the words.
- **Fixed: auto orient.** A sideways page is turned before it is recognized, so the text layer, the preview and the thumbnail all start upright.
- **Fixed: 200 DPI.** It is offered again, and it survives a restart.
- **Print, Share and the taskbar.** Print the scanned pages straight from the app through the Windows print dialog, with the printer, the copies and the orientation chosen there. Share a document through the Windows share sheet, and watch a long scan or export on the taskbar.
- **English and Arabic through Windows.** The interface text lives in resource files, so the app follows the Windows application language and mirrors right to left in Arabic. A language change applies after a restart.
- **Keyboard shortcuts.** F5 or Ctrl+N scan, Ctrl+S saves a PDF, Ctrl+Shift+S saves images, Ctrl+C copies the text, Ctrl+R and Ctrl+Shift+R rotate, Delete removes a page, Ctrl+plus, Ctrl+minus and Ctrl+0 zoom, Escape cancels.
- The version lives in one place, so the app, the installer and the build cannot drift apart.

## 1.2.2

- Changing the preview view no longer hides the view and page buttons. The toolbar sits in the preview card, and Grid view used to hide the whole card. Now only its body changes.
- The More settings flyout is no longer cut off on the right or at the bottom. The flyout was wider than the 456 px limit of its presenter. The limit is raised and the content scrolls when the window is short.
- The Settings dialog scrolls, so About and updates can be reached. Its content now sits in a scroll area sized to the window.
- The status bar follows the app again. The language code rewrote the status text and removed its link to the app, so it stayed on "Looking for available scanners...". Linked text is left alone now.
- English is the default language for new installs. A language already saved in Settings still wins, so a saved choice is never overridden.

## 1.2.1

- Arabic and English interface, Arabic by default, switched from Settings and remembered. The whole window mirrors to right to left, and text that comes from the code follows the same choice.
- The Pages strip and the add-page card stay visible with no pages, so the first page is one click away.
- Scan settings are laid out in two columns with a label over each field: Item Type, Page Sides, Page Size, Auto Orient, Source and Resolution (ppi).
- Item Type picks a starting resolution and colour mode. Page Sides asks the driver for both sides from the feeder. Page Size hands the paper size to the driver. Auto Orient turns a sideways page upright, and its text layer with it.
- More settings is a flyout from the button of that name: the Scan, Image, Document and Destination groups on the left, the full fields on the right, and Less closes it. The panel stays inside the window, so no field is cut off.
- Settings and About are icon buttons in the title bar, in front of the window buttons, instead of text buttons in the status bar.
- The Settings dialog holds the window effect (Mica, Mica Alt, Acrylic), the theme, the save folder, the OCR language, scanner management, About and updates. Everything is stored and applied straight away.
- Scanners can be reordered, one of them set as the default, and an unchecked scanner leaves the scanner list on the main window.
- About shows the version and the project links. Updates download the release installer, check it against the release's SHA256SUMS.txt, and install only after you confirm. Automatic checks run 45 seconds after launch and then every six hours, and can be switched off.
- The save location sits in the Save and export card, with Browse and Open folder, and is the folder every export starts from.
- Preview view modes: Single page, Grid, Booklet and Fit, chosen with icon buttons above the preview, and the choice is remembered.
- The PDF can be written on A4, Letter or Legal, portrait or landscape, with the scan fitted inside the sheet instead of the page always taking the size of the image. Auto keeps the previous behaviour.
- One spacing rhythm, one control height and one card padding across the window: 32px for every button and combo, 4/8/12/16 for spacing, equal columns, and no dead space under the title bar.
- Every new setting is stored and checked on load, so an older or hand-edited settings file cannot leave a control showing a wrong value.

## 1.2.0

- Add page card at the end of the page strip: the same tile size as a thumbnail, the same scan action as the Scan page button, and it is disabled with it when no scanner is selected.
- Scan settings laid out in two columns with a label over each field: Item Type, Page Sides, Page Size, Auto Orient, Source and Resolution (ppi).
- Item Type picks a starting resolution and colour mode. Page Sides asks the driver for both sides from the feeder. Page Size hands the paper size to the driver. Auto Orient turns a sideways page upright, and its text layer with it.
- The PDF can be written on A4, Letter or Legal, portrait or landscape, with the scan fitted inside the sheet instead of the page always taking the size of the image. Auto keeps the previous behaviour.
- Every new setting is stored and checked on load, so an older or hand-edited settings file cannot leave a control showing a wrong value.

## 1.1.0

First release of the WinUI 3 rebuild.

- New WinUI 3 interface with Mica Alt backdrop and an integrated title bar, matching the rest of Mohamed's Windows apps.
- English interface throughout, replacing the previous Spanish UI.
- Same scanning engine as before: WIA device discovery, 150/300/600 DPI, color, grayscale and black-and-white modes.
- Document feeder support: scan every sheet in the tray in one go, with the document source picked in the settings.
- Cancel button and a scan timeout, so a scanner that stops answering never leaves the app stuck.
- Local text recognition with Windows OCR, a picker for the installed OCR languages, and searchable PDF export. The language actually used is reported after each scan.
- The resolution and color mode reported by the scanner are shown when a driver cannot honor the requested ones, instead of silently scanning at a different setting.
- Export is safe: a PDF is written beside the destination and moved into place, and an image export rolls back instead of leaving half a set behind.
- Searchable text stays aligned when a page was rotated before export.
- Export to PDF or JPG, copy recognized text to the clipboard.
- Rotate or delete individual pages before exporting, with a live thumbnail strip.
- Settings for the default save folder, "ask where to save each time", the document source, the OCR language and the app theme (match Windows, light, dark). Settings are checked on load, so a hand-edited or older file cannot leave a control showing a wrong value.
- In-app update check against the project's releases.
- Three downloads: portable ZIP, installer for C:\Program Files\SimpleScan, and a full offline kit.

## 1.0.5

- Upstream release: WiX and Inno Setup installers, app icon, empty-state visibility fixes.
