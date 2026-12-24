<p align="center">
  <img src="assets/icon.png" width="96" height="96" alt="SimpleScan icon" />
</p>

<h1 align="center">SimpleScan</h1>

<p align="center">
  <strong>A fast, native document scanner for Windows, with no accounts and no bloatware</strong>
</p>

<p align="center">
  <a href="https://github.com/Star-Dust-0/SimpleScan/releases/latest"><img src="https://img.shields.io/github/v/release/Star-Dust-0/SimpleScan?color=2ea44f&label=Latest%20release" alt="Latest release" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue.svg" alt="License: MIT" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0078D6.svg" alt="Platform: Windows 10 and 11" />
  <img src="https://img.shields.io/badge/UI-WinUI%203-0067C0.svg" alt="UI: WinUI 3" />
</p>

---

SimpleScan scans documents from any WIA-compatible scanner or multifunction printer (HP, Canon, Epson, Brother and others) without a vendor account, telemetry or background services. It recognizes text locally with Windows OCR and saves searchable PDFs or JPG images.

This is the WinUI 3 rebuild of [SimpleScan by Jorge (jorjanion)](https://github.com/jorjanion/SimpleScan), with a native Windows 11 interface and an English and Arabic interface.

<p align="center">
  <img src="docs/screenshot-main.png" alt="The SimpleScan window: scanner picker, resolution, color mode, document source, OCR toggle, export buttons and a page preview" width="900" />
</p>

## Features

| | |
| :--- | :--- |
| **Native Windows 11 design** | WinUI 3 with a native title bar, Mica Alt backdrop, and a workspace and a settings page |
| **No account, no telemetry** | Nothing to sign into, no background services, no data leaves the PC |
| **Any Windows scanner** | Uses the Windows scanner stack, with a WIA fallback for older drivers: USB, network and multifunction printers |
| **Scan quality control** | 150, 200, 300 or 600 DPI (from the range the scanner reports), in color, grayscale or black and white |
| **Document feeder** | Scan every sheet in the automatic feeder in one pass, one or two sided, or one page at a time on the flatbed |
| **Local OCR** | Windows OCR recognizes text on the device and embeds it in the PDF, in any language pack you have installed |
| **Searchable PDF export** | Multi-page PDFs with an invisible text layer you can search and copy |
| **Image export** | Save every page as a JPG or PNG image into a folder of your choice |
| **Page tools** | Rotate, delete or reorder pages in a thumbnail strip before exporting |
| **Cancel any scan** | A scan can be cancelled, and a scanner that stops answering times out instead of freezing the app |
| **Copy text** | Copy the recognized text of one page or the whole document |
| **Print and share** | Print the pages through the Windows print dialog, or share the document through the share sheet |
| **Live scanner list** | Scanners appear and disappear on their own, and each one reports its own resolutions and colour modes |
| **Low memory** | Pages are kept in a temp session folder, not in memory, so a long feeder run stays small |
| **Settings page** | Appearance and language, save folder and image quality, OCR languages, scanner order, updates |
| **Built-in update check** | Checks the project releases, verifies the installer's SHA-256, and installs on request |

## Download

Open the [releases page](https://github.com/Star-Dust-0/SimpleScan/releases/latest) and pick one of the three downloads:

- **Portable**: unzip the whole archive and run `SimpleScan.exe`. Keep all files together.
- **Installer**: installs to `C:\Program Files\SimpleScan`, offers a desktop shortcut, and closes a running copy before updating.
- **Full offline kit**: the installer plus the original Microsoft runtime installers, for a PC with no internet access.

.NET and the Windows App SDK are bundled in every download, so nothing else needs to be installed.

## Requirements

- Windows 10 version 2004 or later, or Windows 11, 64-bit
- A scanner or multifunction printer with a WIA driver
- A language pack with OCR support if you want text recognition (English is included with Windows)

## Usage

1. Turn the scanner on and connect it by USB or Wi-Fi.
2. Pick the scanner, resolution and color mode in the left panel.
3. Choose the document source in the settings: **flatbed** for one sheet at a time, or **feeder** to pull every sheet in the tray.
4. Press **Scan**. Pages collect in the strip at the bottom; **Cancel** stops a scan that is still running.
5. Rotate or delete pages if a sheet went in crooked.
6. Press **Save as PDF** or **Save as images (JPG)**.

## Built with

C#, .NET 8, WinUI 3 (Windows App SDK), WIA 2.0 through COM interop, Windows Media OCR, and PdfSharpCore for PDF output.

## Credits

- Original SimpleScan by [Jorge (jorjanion)](https://github.com/jorjanion/SimpleScan), MIT licensed.
- WinUI 3 interface and English rebuild by Mohamed Elnaggar.

brought to you by [Instinct](https://instinct.com)

## License

[MIT](LICENSE). The original copyright notice is kept in the license file.
