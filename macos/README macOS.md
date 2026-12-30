# Timelapse Maker for macOS

The native SwiftUI and AppKit app has the features of the Windows app and runs on Apple silicon and Intel Macs with macOS 14 or later. On macOS 26 and 27 it uses Liquid Glass, and earlier versions use the system materials. Metal draws the preview and the video with the same code, and VideoToolbox encodes the video. Nothing else needs to be installed.

The [main README](../README.md) describes the features and how similarity works.

## Use

Drop a folder or photos on the window or the Dock icon, or choose **Select folder**. You can also use **Open With** in Finder, or double-click a `.timelapse` backup. Dropping photos on an open project adds them to it.

- Click a photo below the preview to go to it. Select several with ⌘ or ⇧ and leave them out with the button, the ⌫ key or a right-click. **Left out** shows the others, so you can put them back.
- The options are in the panel on the right (⌥⌘I). **Use these settings for new projects** is at the bottom.
- In the text designer, drag the text to move it, a corner to resize it and the round handle to rotate it. It snaps to the edges and the center. Hold ⇧ to turn that off. The arrow keys move the text, and + and - change its size.
- Next to the export controls you see whether everything is saved. **Undo** and **Redo** beside it work for settings, photos, reference images and the project name, and separately in the text designer. Steps last until you open another project.
- **Duplicate** in the ⋯ menu or in the list of projects copies a project to try something else. The copy uses the same photo files.
- A backup holds all photos or only those in the timelapse. The app shows the size of both before you choose where to save.
- A project with several timelines lists them in the sidebar. Add one with the + menu, and rename or delete it in the ⋯ menu.
- Click the project name in the sidebar to change project settings or select timelines and choose **Merge timelines**.
  You can also drag a timeline onto another, ⌘-click several and right-click to merge, or right-click one and choose
  **Merge with…**. Expand any timeline to review its settings. Pick one to supply all settings. ⌘Z undoes the merge.
- Projects and backups can be exchanged with the Windows app. Older versions of either app show only the first timeline. After moving the photos, use **File → Find moved photos**.

| Shortcut | |
| --- | --- |
| ⌘N, ⌘O, ⇧⌘O | New timelapse, from photos, from a folder |
| ⇧⌘P | Projects |
| ⌘I, ⇧⌘I | Add photos or a folder to the project |
| ⌘R | Check for new photos |
| ⌘Z, ⇧⌘Z | Undo and redo |
| F2 | Change the name of the project |
| ⌘E | Export to MP4 (H.264); the other formats are under **File → Export** |
| Space, ←, → | Play or pause, previous and next image |
| ⌘↩, ⌘[, ⌘], ⌘L | The same from anywhere, and repeat |
| ⇧⌘F or double-click | Play in full screen, Esc exits |
| ⌃⌘S, ⌥⌘I | Show or hide the sidebar, the options |
| ⌘, | Settings |

Projects are saved in `~/Library/Application Support/com.paul-rodenburg.timelapse-maker`.

Supported files: JPEG, PNG, BMP, GIF, TIFF, WebP, HEIC, AVIF and DNG. macOS cannot read JPEG XR. Fonts that are not on the Mac, such as Segoe UI in a project from Windows, are replaced by the system font.

## Build and run locally

Install Xcode with the macOS 26 SDK or newer and run these commands from the repository root.

```sh
./macos/build.sh
open "macos/.build/Timelapse Maker.app"
./macos/Tests/run.sh
bash macos/Tests/updates.sh
```

The first build downloads the pinned Sparkle framework, which installs updates. The version comes from the first heading in [versions.md](../versions.md). The local app has its own bundle identifier and is ad hoc signed. It can check for releases but not install them. Set `TIMELAPSEMAKER_DATA` to a folder to keep test projects away from your own.

`Tests/run.sh` also exports real videos. Pass names such as `Backup` to run only those checks. The code is in `Sources/Core` (everything without an interface) and `Sources/App`.

## Install

Open the `.dmg` from [GitHub Releases](https://github.com/paul-rodenburg/timelapse-maker/releases) and drag the app to **Applications**. The app has no paid Apple Developer signature, so macOS blocks the first launch. Open it once, close the message, then choose **System Settings → Privacy & Security → Open Anyway**. Updates installed from the app do not need this step.

## Build a GitHub release

1. Build once locally to download Sparkle. Then create the update key. This is needed only once.

   ```sh
   ./macos/build.sh
   ./macos/.build/sparkle/bin/generate_keys
   ```

   The private key stays in your Keychain. If you already have one for another app, the command shows that key and it is used here too. Back it up with `generate_keys -x FILE` and store that file safely outside the repository. Installed apps only accept updates signed with this key.
2. Add the version to [versions.md](../versions.md) and build the release. The files expect a GitHub tag with three numbers, such as `1.3.0`. Pass `--tag` for another one, such as `--tag 1.4`. Finder opens briefly to arrange the disk image.

   ```sh
   ./macos/build.sh --release
   ```

3. Attach both files from `macos/.build/releases/VERSION/` to the GitHub release with that tag, next to the Windows files. Keep their names.
   - `TimelapseMaker-VERSION-macOS.dmg` installs the app. The updater uses the same file.
   - `appcast.xml` describes and signs the update.

The app looks for the newest GitHub release that has both files, so Windows-only releases are skipped. **Settings → Updates** can include prereleases and go back to an earlier version, which also turns off automatic updates. When a new version fails to start twice, the next successful start offers to go back.

With a paid Apple Developer account, set `MACOS_SIGN_IDENTITY` to the Developer ID Application identity and `MACOS_NOTARY_PROFILE` to a [notarytool Keychain profile](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow). The release build then signs and notarizes the app and the disk image, and macOS no longer blocks the first launch.
