<div align="center">

<img src="assets/icon.png" alt="SimpleScan icon" width="96" height="96">

# SimpleScan

**A fast, native document scanner for Windows, with no accounts and no bloatware.**

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-blue)
![Version](https://img.shields.io/badge/version-2.0.2-orange)
![License](https://img.shields.io/badge/license-MIT-green)

[Download](https://github.com/Star-Dust-0/SimpleScan/releases/latest) · [Features](#features) · [Screenshot](#screenshot) · [Install](#download-and-install)

</div>

SimpleScan scans documents from any WIA-compatible scanner or multifunction printer (HP, Canon, Epson, Brother and others) without a vendor account, telemetry or background services. It recognizes text locally with Windows OCR and saves searchable PDFs or JPG images. This is the WinUI 3 rebuild of [SimpleScan by Jorge (jorjanion)](https://github.com/jorjanion/SimpleScan), with a native Windows 11 interface and an English and Arabic interface.

## Features

| Feature | What it does |
| --- | --- |
| **Native Windows 11 design** | WinUI 3 with a native title bar, Mica Alt backdrop, and a workspace and a settings page. |
| **No account, no telemetry** | Nothing to sign into, no background services, and no data leaves the PC. |
| **Any Windows scanner** | Uses the Windows scanner stack, with a WIA fallback for older drivers: USB, network and multifunction printers. |
| **Scan quality control** | 150, 200, 300 or 600 DPI (from the range the scanner reports), in colour, greyscale or black and white. |
| **Document feeder** | Scan every sheet in the automatic feeder in one pass, one or two sided, or one page at a time on the flatbed. |
| **Local OCR** | Windows OCR recognizes text on the device and embeds it in the PDF, in any language pack you have installed. |
| **Searchable PDF export** | Multi-page PDFs with an invisible text layer you can search and copy. |
| **Image export** | Save every page as a JPG or PNG image into a folder of your choice. |
| **Page tools** | Rotate, delete or reorder pages in a thumbnail strip before exporting. |
| **Cancel any scan** | A scan can be cancelled, and a scanner that stops answering times out instead of freezing the app. |
| **Copy text** | Copy the recognized text of one page or the whole document. |
| **Print and share** | Print the pages through the Windows print dialog, or share the document through the share sheet. |
| **Live scanner list** | Scanners appear and disappear on their own, and each one reports its own resolutions and colour modes. |
| **Low memory** | Pages are kept in a temp session folder, not in memory, so a long feeder run stays small. |
| **Settings page** | Appearance and language, save folder and image quality, OCR languages, scanner order and updates. |
| **Built-in update check** | Checks the project releases, verifies the installer's SHA-256, and installs on request. |

## Screenshot

<div align="center">

<img src="docs/screenshot-main.png" alt="The SimpleScan window: scanner picker, resolution, colour mode, document source, OCR toggle, export buttons and a page preview" width="820">

</div>

## Download and install

The current version is **2.0.2**. Get the installer from the [latest release](https://github.com/Star-Dust-0/SimpleScan/releases/latest):

1. Download the installer.
2. Run it, and allow it to install when Windows asks.
3. Open SimpleScan, pick a scanner, and scan.

## Requirements

- Windows 10 or Windows 11, 64-bit.
- A WIA-compatible scanner or multifunction printer, connected over USB or the network.
- A Windows OCR language pack for the languages you want recognized.

## Project structure

```
SimpleScan/
├── src/                          the app, in WinUI 3
├── installer/SimpleScan.iss      the Inno Setup installer script
├── assets/                       icon and the icon generator
├── docs/screenshot-main.png      the screenshot above
├── build/ui-smoke.ps1            the UI smoke test
├── SimpleScan.sln                the solution
└── Directory.Build.props         shared build settings
```

## Branches and releases

`main` is the only branch, and every change lands on it. Releases are cut from `main` as signed installers published on the [releases page](https://github.com/Star-Dust-0/SimpleScan/releases), and the notes for each one live in `RELEASE_NOTES.md` and `CHANGELOG.md`, not in this file.

## Credit and license

SimpleScan is a WinUI 3 rebuild of [SimpleScan by Jorge (jorjanion)](https://github.com/jorjanion/SimpleScan). The original idea and the scanner workflow are his.

MIT. See [LICENSE](LICENSE).

<div align="center">

**brought to you by [Instinct](https://instinct.com)**

</div>
