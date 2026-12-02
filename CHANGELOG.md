# Changelog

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
