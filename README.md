# Timelapse Maker

A native Windows app (WinUI 3) that turns a folder of photos into a timelapse, sorted by the date they were made.
Everything runs on your own computer, and your photos are never changed. Only the check for updates uses the internet. The interface is available in English and Dutch.

## Features

- **Projects**: every timelapse is saved automatically. Add newer photos later, or let the app look for them when you
  open the project. Only the new photos are analyzed; the earlier selection is locked in until you choose
  *Re-analyze all photos*. While a project is open, new photos in its folders are added automatically.
- **Saved automatically**: next to the project name you see when changes are being saved and when they are saved.
- **Undo and redo**: Ctrl+Z and Ctrl+Y (or Ctrl+Shift+Z), for settings, added or removed photos, reference images and the
  project name. The text designer has its own undo. Photos the app found in your folders stay. The steps last until you
  open another project. F2 changes the project name.
- **Duplicate** a project from the list or the menu of the open project. The copy opens right away and uses the same photo files.
- **Backup**: save a project with its photos in one `.timelapse` file and restore it on any computer. Include all
  photos, or only the ones in the timelapse to save space; the app shows the size of both. When you moved the
  photos yourself, *Find moved photos* points the project to the new folder.
- **Several timelines in one project**: choose *Automatic* when you add photos and the app looks for photos that look alike
  and makes a timeline for each set. You choose how many similar photos a timeline needs. With *Manual* all photos go in one
  timeline. Each timeline has its own photos and settings, and you can add, rename and delete them.
- **Merge timelines** by dragging one sidebar timeline onto another. You can also Ctrl-click (⌘-click on Mac)
  several timelines and right-click to merge, or right-click one and choose *Merge with…*. Click the project name
  in the sidebar to select timelines from a list, rename the project, change folder watching or adjust the minimum
  group size for automatic searches. Expand a timeline in the merge dialog to see its settings, then choose one
  timeline to supply all settings. The result replaces the selected timelines in one undoable step. It combines
  their folders and reference images and keeps each photo path once. The destination wins conflicting manual choices.
- **Order**: oldest first or newest first. The date comes from the photo itself (EXIF), otherwise from the file name, otherwise from the file.
- **Similar images only**: add one or more reference images and set a similarity threshold. Each thumbnail shows its score.
  Photos that were left out are listed too, so you can still put them in by hand.
- **Selection**: date range, and at most one image per hour, day, week or month.
- **Text designer**: drag the date text to its place on a real photo, and resize or rotate it with the handles. Choose the
  font, color, background, outline and shadow, 13 date formats or your own, and extra text or a day counter.
- **Timelapse**: duration per image, crossfade, extra time on the last image, and fit, fill or blurred background.
- **Auto-align** (optional): shifts, rotates and scales each photo so that the scene stays in place. Photos from a very
  different viewpoint are left as they are. Empty edges get a blurred photo or the background color, or zoom in to hide them.
- **Timing based on real dates** (optional): a longer break between two photos lasts longer in the video, up to a limit
  you choose. The total length stays the same.
- **Progress bar** (optional): a bar, a bar with a dot, or a timeline with a mark per photo. Choose its place, thickness,
  width, margin and colors, whether it follows the video or the dates, and whether to show the first and last date.
- **Full screen** playback: F11 or double-click. Space plays and pauses, the arrow keys step, Esc exits.
- **MP4 export**: 720p to 4K, six aspect ratios, 24 to 60 frames per second, three quality levels, H.264 or H.265.
  Choose the place each time, or let exports go straight to one folder.
- **Project files for video editors**: XML for Premiere Pro and DaVinci Resolve, and FCPXML for Final Cut Pro and DaVinci
  Resolve. They contain the order, timing, crossfades and frame size, and use your original photos from their folder. Date
  text, the progress bar, auto-align and the background are not included.
- **Updates**: installed and portable versions update themselves from GitHub, show the release notes and can go back to an
  earlier version.

Supported files: JPEG, PNG, BMP, GIF, TIFF, WebP, HEIC, AVIF, JPEG XR and DNG. Other RAW files are not supported.

When a photo is there both as DNG and as JPEG, the JPEG is always used, because it already has the colors the camera intended.
That also works when they are in separate folders (same name and time taken), and when the JPEG is added later.

Everything the app needs is included; there is nothing else to install. Videos are made with the encoder that is part of
Windows. H.264 works on every normal Windows installation. H.265 is optional and depends on the graphics card.
The N editions of Windows leave out all media features, and need Microsoft's free Media Feature Pack.

## How similarity works

The app compares where edges are and which way they run (composition), plus the colors in each part of the picture.
It recognizes the same scene from a similar viewpoint, even in other light or seasons. It does not recognize what is *in* a
picture: the same house from another side counts as different. Add a reference image for each viewpoint or stage.

When photos contain a location, as drone and phone photos usually do, a photo taken within about 10 meters of a reference
image scores higher, and one taken more than 150 meters away scores lower. This can be switched off per project.

## Build and run

Requires 64-bit Windows 10 (x64) version 2004 or later and the .NET 10 SDK or later.

```powershell
dotnet run --project src/TimelapseMaker
```

Run the tests, which export real videos:

```powershell
dotnet test tests/TimelapseMaker.Tests
```

## Release a new version

1. Add a heading such as `## 1.4` with the changes at the top of `versions.md`. It sets the version and the release notes.
2. Build the files:

   ```powershell
   .\build.ps1
   ```

3. Create a release on [GitHub](https://github.com/paul-rodenburg/timelapse-maker/releases) with the tag `1.4`, paste the
   text of the `-notes.md` file, and upload **all** files from `releases\1.4.0`. Mark it as a prerelease to offer it only to
   people who chose to get those.

The app finds updates through `releases.win.json` and the `-full.nupkg` file, so do not rename them. The repository has to be
public. The files are not signed, so Windows may warn when someone runs the setup for the first time. The first build
downloads the packaging tool (Velopack). Building a release also needs the C++ build tools of Visual Studio, because the
Visual C++ runtime is copied from there into the app.

## Structure

| Folder | Contents |
| --- | --- |
| `src/TimelapseMaker.Core` | Projects, scanning, dates, similarity, alignment, timing, drawing, export, updates and all texts (`Strings.cs`) |
| `src/TimelapseMaker` | The WinUI 3 app |
| `tests/TimelapseMaker.Tests` | Tests |

App settings, the `Projects` folder, and an `error.log` if the app ever crashes, are stored in
`%LOCALAPPDATA%\TimelapseMaker`. Projects refer to your photos where they are; they do not contain copies.
Backups do.
Set `TIMELAPSEMAKER_DATA` to use another folder, for example while testing, and `TIMELAPSEMAKER_RELEASES` as well to update from a local folder instead of GitHub.

## Used software

DNG photos are read with [LibRaw](https://www.libraw.org) (LGPL 2.1 or CDDL 1.0) through Sdcb.LibRaw, and photos are aligned with
[OpenCV](https://opencv.org) (Apache 2.0) through OpenCvSharp. HEIC, AVIF
and WebP photos are read with [ImageMagick](https://imagemagick.org) (ImageMagick license) through Magick.NET when Windows cannot. Updates use [Velopack](https://velopack.io) (MIT).
