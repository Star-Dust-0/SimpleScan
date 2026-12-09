# Changelog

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
