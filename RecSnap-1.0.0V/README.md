# RecSnap

**Game screen recorder for Android - by KS (developer: Kaviru Sadil)**

| | |
|---|---|
| Name | RecSnap |
| Version | 1.0.0 |
| Package | `ks.dev.recsnap.app` |
| Android | 10 or newer (API 29+) |
| Built with | Kotlin, plain Android framework (no third-party libraries) |

## What it does

- **Swipe-to-record button.** Swipe up on the bottom corner of the navigation bar, to the right of the Back button. A record button pops out. Tap it to start recording; it turns into a pulsing red recording button. Tap it again to stop - the clip is saved to the Gallery.
- **Games tab.** Every game you play is found automatically (or add one by hand), with play time, number of sessions, last played, how many recordings it has, and a **Play** button that launches the game.
- **Recordings tab.** Thumbnails, game name, date, resolution, fps, codec and size. Tap to watch, or use the menu to share, open the game, or delete.
- **Saved to:** `Movies / RecSnap / Gaming Recodings` (shows in the Gallery as the album *Gaming Recodings*).
- **Settings:** resolution (Native / 1080p / 720p / 480p), 30 or 60 fps, quality, H.264 or HEVC, audio (off / game / mic / game + mic), trigger corner (right or left), optional auto-hide of the button while recording.
- Animated splash with the KS emblem, animated tabs, lists, buttons and record button.

## Low RAM by design

- The screen goes straight from the VirtualDisplay into the **hardware video encoder** through a Surface - frames are never copied into app memory.
- No AndroidX, no Material, no image/loader libraries: only framework views and the Kotlin stdlib.
- The recorder service exists only while you record. The trigger is one tiny view in an accessibility service that does nothing between swipes.
- Thumbnails come from a 5 MB LRU cache, loaded by a thread that disappears when idle; caches are cleared when the app goes to the background.

## Build the APK with GitHub Actions

1. Create a new GitHub repository and upload everything in this folder (keep the `.github` folder).
2. Open the **Actions** tab. The *Build RecSnap APK* workflow runs on every push (or click *Run workflow*).
3. When it turns green, open the run and download **RecSnap-APK** under *Artifacts* - it contains `RecSnap-1.0.0.apk`.
4. Optional: push a tag such as `v1.0.0` and the APK is also attached to a GitHub Release.

### Signing

The repo ships with `keystore/recsnap-release.jks` so every build is signed with the same key and new versions install over old ones. **That key is public if your repo is public.** For a real release, create your own keystore and add these repository secrets (Settings > Secrets and variables > Actions): `KEYSTORE_BASE64` (the .jks file run through `base64`), `KEYSTORE_PASSWORD`, `KEY_ALIAS`, `KEY_PASSWORD`. The workflow uses them automatically.

### Build locally

```
./gradlew assembleRelease      # APK: app/build/outputs/apk/release/app-release.apk
```

Needs JDK 17 and the Android SDK (platform 35, build-tools 35.0.0).

## First run on the phone

1. Install the APK and open **RecSnap**.
2. On *Home > Setup* tap **Enable** next to *Swipe trigger* and turn RecSnap on in Accessibility settings.
   - Android 13+ may grey the switch out for apps installed outside the Play Store: open **App info**, tap the three dots, choose **Allow restricted settings**, then try again.
3. Allow notifications and the microphone (used for game audio and voice) when asked.
4. Open a game, swipe up on the bottom-right corner of the navigation bar, tap the red button, accept the system dialog, play, then tap the button again.

Android shows its own "Start recording?" dialog every time (Android 14+ requires this for every recording, apps cannot skip it).

## Things to know

- **Folder name.** It is spelled `Gaming Recodings` exactly as requested. Change `SUB_FOLDER` in `Storage.kt` if you want `Recordings`. Android does not let apps create folders at the root of storage, so the folders live inside `Movies`.
- **Game audio** is captured from the game itself and works for games that allow audio capture. A game that opts out records silence (use *Game + Mic* or *Mic* then).
- **Protected screens** (banking apps, some video apps) appear black in recordings - Android blocks that, not the app.
- **30 fps** is a request to the encoder; some phones still record at the display rate.
- **Landscape with 3-button navigation:** the trigger sits in the bottom corner of the screen. You can switch corners in Settings.
- The recorder tries the settings you chose and automatically falls back to a smaller size or H.264 if the phone's encoder can't do it.

## Project layout

```
.github/workflows/build-apk.yml     GitHub Actions build
app/src/main/java/ks/dev/recsnap/app/
  TriggerService.kt     accessibility service: swipe trigger overlay + foreground-app tracking
  RecordButtonView.kt   the animated record / recording button (Canvas)
  ProjectionActivity.kt invisible activity that shows the system recording dialog
  RecorderService.kt    foreground service, notification, saving
  ScreenRecorder.kt     VirtualDisplay -> MediaCodec -> MediaMuxer engine (video + audio)
  Storage.kt            MediaStore saving into Movies/RecSnap/Gaming Recodings
  Library.kt / GameTracker.kt   recordings + games database and play-time tracking
  MainActivity.kt, HomePage.kt, GamesPage.kt, RecordingsPage.kt, SettingsPage.kt, Ui.kt   the app UI
app/src/main/res/      icons (adaptive launcher icon + themed icon), KS emblem, animations
```

By KS - Developer Kaviru Sadil
