<p align="center">
  <img src="docs/banner.webp" alt="D-Log M Studio: flat DJI footage in, finished video out" width="100%">
</p>

<p align="center">
  A small Windows app that turns flat D-Log M video from the DJI Osmo Action 5 Pro into finished video, without opening a full editor.
</p>

<p align="center">
  <a href="https://github.com/batfishh/d-log-m-studio/releases/latest/download/D-Log-M-Studio.exe"><img src="docs/download.png" alt="Download for Windows" width="300"></a>
</p>

<p align="center">
  <a href="#get-started">Get started</a> &nbsp;·&nbsp;
  <a href="#looks">Looks</a> &nbsp;·&nbsp;
  <a href="#export-formats">Export formats</a> &nbsp;·&nbsp;
  <a href="#build-it-yourself">Build it yourself</a> &nbsp;·&nbsp;
  <a href="https://github.com/batfishh/d-log-m-studio/issues">Report a problem</a>
</p>

![The app with a before and after comparison: flat footage on the left, the Cinematic look on the right](docs/app.webp)

## What it does

- **Converts** D-Log M to normal Rec.709 color with the LUT you choose
- **Adds a look,** with sliders for exposure, warmth, contrast, saturation, glow, grain and vignette
- **Compares** before and after, in the preview and in exports
- **Exports** one clip or a whole batch, and never changes your originals

## Looks

![All eight looks on the same scene](docs/looks.webp)

Each look has a strength slider, so you can make it subtle or push it further.

<sub>The pictures on this page show a drawn sample scene, processed by the app.</sub>

## Get started

1. **[Download the app](https://github.com/batfishh/d-log-m-studio/releases/latest/download/D-Log-M-Studio.exe)** and open it. The first launch takes a few seconds to set up.
2. Click **Get it from DJI** and download the **D-Log M to Rec.709 LUT**. This file turns the flat footage into normal color.
3. Click **Choose LUT** and select the file you downloaded. You only do this once.
4. Drag in your videos, pick a look, and click **Export this clip**.

> [!NOTE]
> Windows may show a warning because the app is not signed. Choose **More info**, then **Run anyway**.

**You need** 64-bit Windows 10 or 11, up-to-date graphics drivers and about 700 MB of free space, plus room for your videos.

<details>
<summary>Why is the LUT not included?</summary>
<br>

It is DJI's file, so you download it from them. The app also accepts other 3D `.cube` LUTs with a standard 0 to 1 input range.
</details>

<details>
<summary>How do I remove the app?</summary>
<br>

Delete the `.exe` and the `D-Log M Studio` folders in `%LOCALAPPDATA%` and `%APPDATA%`.
</details>

## Export formats

| Format | Best for | Details |
|---|---|---|
| **H.264** | Sharing | Plays almost everywhere, 8-bit |
| **H.265 10-bit** | Smooth skies and gradients | Small files, needs a newer player |
| **ProRes for editing** | Resolve, Premiere or Final Cut | ProRes 422 HQ, 10-bit, uncompressed sound. Up to about 10 GB per minute at 4K 30 fps |

H.264 and H.265 use an NVIDIA graphics card when there is one, and the processor otherwise.

> [!TIP]
> Planning to edit further? Export with the **Natural** look, and keep your originals. They hold more highlight and shadow detail than any Rec.709 export.

## Known limits

- Tested on one PC so far, with an NVIDIA graphics card
- 50 and 60 fps clips preview at half their frame rate. Exports keep every frame

## Build it yourself

Install FFmpeg, then build with the C# compiler that comes with Windows:

```powershell
winget install Gyan.FFmpeg
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

To make the shareable downloads in `dist`, with FFmpeg included:

```powershell
powershell -ExecutionPolicy Bypass -File src\package.ps1
```

## License

[MIT](LICENSE) for this project. The downloadable app also contains an unmodified [FFmpeg build from gyan.dev](https://www.gyan.dev/ffmpeg/builds/), a separate program under the GPL v3. Its license and source link are under **Licenses** in the app.

This is an independent project, not affiliated with or endorsed by DJI. DJI and Osmo are trademarks of their respective owner.
