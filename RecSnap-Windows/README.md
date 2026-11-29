# RecSnap for Windows

**Game screen recorder for Windows 10 / 11 - by KS (developer: Kaviru Sadil)**

| | |
|---|---|
| Name | RecSnap |
| Version | 1.0.0 |
| Windows | 10 (1809+) or 11, 64-bit |
| Built with | C# / .NET 8 (WinForms, drawn by hand - no UI libraries) |
| Recording engine | FFmpeg (GPL, used unchanged) + NAudio for sound |

## What it does

- **Screen-edge record button.** Push the mouse to the right screen edge (lower part, next to the taskbar tray) and a round red button slides in. Click it to record. While recording it becomes a pulsing red pill with a timer; click again to stop and save. (Left edge is a setting.)
- **Hotkey.** `Ctrl+Alt+R` starts and stops recording from anywhere, also inside games (changeable in Settings).
- **Games tab.** Games are found automatically while you play them (Steam, Epic, GOG, Xbox, Riot, EA, Ubisoft folders) or add one by hand. Each shows play time, sessions, last played, number of recordings and a **Play** button that launches the game.
- **Recordings tab.** Thumbnails, game name, date, length, resolution, fps, codec and size. Play, show in folder, delete.
- **Saved to:** `Videos \ RecSnap \ Gaming Recodings`.
- Animated splash with the KS emblem, animated tabs, buttons, switches and record button. Lives in the system tray.

## Low RAM and good quality by design

- The screen is captured by the GPU (Desktop Duplication) and encoded by your graphics card's video encoder (NVIDIA NVENC, AMD AMF or Intel QuickSync). Frames are never held in RAM. If no GPU encoder works, it falls back to a fast CPU encoder.
- The app itself is a single small window of plain controls. When you close it to the tray it hands its memory back to Windows and keeps only the hotkey and the edge watcher.
- The game list costs one tiny Windows call every 3 seconds - no process scanning.
- Sound is recorded in a separate file and joined with the video when you stop, so nothing big sits in memory. A steady clock keeps sound and picture in sync.

## Build the .exe with GitHub Actions

1. Upload this whole folder (`RecSnap-Windows`) to your repository, next to your Android folder.
2. Put `build-windows.yml` into `.github/workflows/` at the **top** of the repository.
3. Open the **Actions** tab. *Build RecSnap for Windows* runs on every push (or click *Run workflow*).
4. When it is green, open the run and download **RecSnap-Windows** under *Artifacts*. It contains:
   - `RecSnap-1.0.0.exe` - the app on its own (about 70 MB, needs no .NET install). It downloads the recording engine once on first start.
   - `RecSnap-1.0.0-Windows-Portable.zip` - `RecSnap.exe` + `ffmpeg.exe`, works fully offline. Extract it, then run `RecSnap.exe`.
5. Optional: push a tag such as `v1.0.0` and the files are also attached to a GitHub Release.

Local build (needs the .NET 8 SDK): `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish`

## First run

Windows SmartScreen may say *"Windows protected your PC"* because the app is not code-signed: choose **More info -> Run anyway**.

Then open a game, press `Ctrl+Alt+R` (or push the mouse to the right screen edge and click the red button), play, and press it again to stop.

## Things to know

- **Exclusive-fullscreen games** are captured through Desktop Duplication, which works for borderless and most fullscreen games. If a game records as a black screen, switch it to *Borderless/Windowed fullscreen*.
- **Games that lock the mouse** (many shooters) never let the cursor reach the screen edge - use the hotkey there.
- **Game sound** is recorded from your default speakers/headphones output. Choose *Game + Mic* to add your voice.
- **Folder name.** It is spelled `Gaming Recodings` exactly as requested. Change `SubFolder` in `Core/Settings.cs` for `Recordings`.
- **HEVC** needs a graphics card that supports it; otherwise RecSnap records H.264.
- Settings are stored in `%LocalAppData%\RecSnap`.

## Project layout

```
RecSnap.csproj          project (net8.0-windows, WinForms, NAudio)
Program.cs              start-up, single instance, tray context
Core/
  Recorder.cs           FFmpeg capture + encode, stop, join video and sound
  AudioRecorder.cs      game sound / microphone -> 48 kHz stereo WAV (NAudio)
  Engine.cs             finds / downloads ffmpeg.exe
  GameTracker.cs        finds the games you play, counts play time
  Library.cs            games and recordings database (small text files)
  Settings.cs           settings + folders
  Native.cs             Windows calls (hotkey, foreground app, layered window)
Ui/
  MainForm.cs           window, navigation, tray icon
  HomePage.cs, GamesPage.cs, RecordingsPage.cs, SettingsPage.cs
  Overlay.cs            the sliding record button + global hotkey
  Controls.cs, Theme.cs, Helpers.cs, Splash.cs
Assets/                 app.ico, KS emblem
```

By KS - Developer Kaviru Sadil
