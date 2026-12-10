# DeoTisBooth 0.1

Independent offline photo booth prototype for Windows 10/11. Public reference: dslrBooth/LumaBooth. Original implementation; no proprietary assets or code. REA (https://github.com/morluto/rea, MIT) was reviewed as an analysis workflow reference, not executed against dslrBooth binaries.

## Run
Install Python 3.11 or 3.12 x64 with Tkinter and run `run_windows.bat`. Start in Demo mode, or choose Webcam / UVC in Settings and apply. Set the event and print layout, then start a capture or import existing DSLR photos. Session data is stored in `~/DeoTisBooth`. Use the OS photo viewer for printing; the app does not automatically submit print jobs.

## Build
Run `build_windows.bat` on Windows. The executable folder is `dist/DeoTisBooth/`. Windows hardware and EXE not yet validated. GitHub Actions workflow builds an unsigned Windows artifact.

## Tests
`python -m unittest test_engine -v` and `python test_ui.py` (Linux headless: `xvfb-run -a python test_ui.py`).

## Scope
Demo, webcam live view, countdown, multi-shot session, manual DSLR import, three layouts with 300-DPI JPEG, captions and PNG overlays, event storage, gallery and fullscreen. Native Canon/Nikon/Sony SDK, automated print queue, drag-and-drop designer, video/GIF, QR sharing and kiosk lock are not yet implemented. No commercial parity is claimed.
