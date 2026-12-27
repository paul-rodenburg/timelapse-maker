# Timelapse Maker

A native Windows app (WinUI 3) that turns a folder of photos into a timelapse, sorted by the date they were made.
Everything runs on your own computer, and your photos are never changed. The interface is available in English and Dutch.

## Features

- **Projects**: every timelapse is saved automatically. Add newer photos later, or let the app look for them when you
  open the project. Only the new photos are analyzed; the earlier selection is locked in until you choose
  *Re-analyze all photos*.
- **Order**: oldest first or newest first. The date comes from the photo itself (EXIF), otherwise from the file name, otherwise from the file.
- **Similar images only**: add one or more reference images and set a similarity threshold. Each thumbnail shows its score.
  Photos that were left out are listed too, so you can still put them in by hand.
- **Selection**: date range, and at most one image per hour, day, week or month.
- **Text designer**: drag the date text to its place on a real photo, and resize or rotate it with the handles. Choose the
  font, color, background, outline and shadow, 13 date formats or your own, and extra text or a day counter.
- **Timelapse**: duration per image, crossfade, extra time on the last image, and fit, fill or blurred background.
- **Full screen** playback: F11 or double-click. Space plays and pauses, the arrow keys step, Esc exits.
- **MP4 export**: 720p to 4K, six aspect ratios, 24 to 60 frames per second, three quality levels, H.264 or H.265.

Supported files: JPEG, PNG, BMP, GIF, TIFF, WebP, HEIC, AVIF and JPEG XR. HEIC and AVIF need the matching extension from
the Microsoft Store. RAW files (such as DNG) are not used.

## How similarity works

The app compares where edges are and which way they run (composition), plus the colors in each part of the picture.
It recognizes the same scene from a similar viewpoint, even in other light or seasons. It does not recognize what is *in* a
picture: the same house from another side counts as different. Add a reference image for each viewpoint or stage.

When photos contain a location, as drone and phone photos usually do, a photo taken within about 10 meters of a reference
image scores higher, and one taken more than 150 meters away scores lower. This can be switched off per project.

## Build and run

Requires Windows 10 version 2004 or later and the .NET 10 SDK or later.

```powershell
dotnet run --project src/TimelapseMaker
```

Run the tests, which export real videos:

```powershell
dotnet test tests/TimelapseMaker.Tests
```

Build a setup program and a portable version that run on computers without .NET:

```powershell
.\build.ps1 -Version 1.1.0
```

The results are placed in `artifacts\release\<version>`. The first run downloads the packaging tool (Velopack).

## Structure

| Folder | Contents |
| --- | --- |
| `src/TimelapseMaker.Core` | Projects, scanning, dates, similarity, timing, drawing, export and all texts (`Strings.cs`) |
| `src/TimelapseMaker` | The WinUI 3 app |
| `tests/TimelapseMaker.Tests` | Tests |

App settings, the `Projects` folder, and an `error.log` if the app ever crashes, are stored in
`%LOCALAPPDATA%\TimelapseMaker`. Projects refer to your photos where they are; they do not contain copies.
Set `TIMELAPSEMAKER_DATA` to use another folder, for example while testing.
