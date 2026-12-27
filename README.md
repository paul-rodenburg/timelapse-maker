# Timelapse Maker

A native Windows app (WinUI 3) that turns a folder of photos into a timelapse, sorted by the date they were made.
Everything runs on your own computer, and your photos are never changed. The interface is available in English and Dutch.

## Features

- **Order**: oldest first or newest first. The date comes from the photo itself (EXIF), otherwise from the file name, otherwise from the file.
- **Similar images only**: add one or more reference images and set a similarity threshold. Each thumbnail shows its score.
- **Selection**: date range, subfolders, at most one image per hour, day, week or month, and right-click to leave images out.
- **Date on the image**: 13 date formats or your own, with position, color, size and background.
- **Timelapse**: duration per image, crossfade, extra time on the last image, and fit, fill or blurred background.
- **Full screen** playback: F11 or double-click. Space plays and pauses, the arrow keys step, Esc exits.
- **MP4 export**: 720p to 4K, six aspect ratios, 24 to 60 frames per second, three quality levels, H.264 or H.265.

Supported files: JPEG, PNG, BMP, GIF, TIFF, WebP, HEIC, AVIF and JPEG XR. HEIC and AVIF need the matching extension from
the Microsoft Store. RAW files (such as DNG) are not used.

## How similarity works

The app compares where edges are and which way they run (composition), plus the colors in each part of the picture.
It recognizes the same scene from a similar viewpoint, even in other light or seasons. It does not recognize what is *in* a
picture: the same house from another side counts as different. Add a reference image for each viewpoint or stage.

## Build and run

Requires Windows 10 version 2004 or later and the .NET 10 SDK or later.

```powershell
dotnet run --project src/TimelapseMaker
```

Run the tests, which export real videos:

```powershell
dotnet test tests/TimelapseMaker.Tests
```

Create a version that runs on computers without .NET, in the `publish` folder:

```powershell
dotnet publish src/TimelapseMaker -c Release --self-contained -o publish
```

## Structure

| Folder | Contents |
| --- | --- |
| `src/TimelapseMaker.Core` | Scanning, dates, similarity, timing, drawing, export and all texts (`Strings.cs`) |
| `src/TimelapseMaker` | The WinUI 3 app |
| `tests/TimelapseMaker.Tests` | Tests |

Settings, and an `error.log` if the app ever crashes, are stored in `%LOCALAPPDATA%\TimelapseMaker`.
