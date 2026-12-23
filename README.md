# D-Log M Studio

A small Windows app that turns flat D-Log M footage from the DJI Osmo Action 5 Pro into finished video, without opening a full editor.

- Converts D-Log M to Rec.709 with a LUT you choose
- Eight looks: Natural, Cinematic, Dreamy, Vintage, Golden hour, Moody, Cool blue, Black & white
- Exposure, warmth, contrast, saturation, glow, grain, vignette and widescreen bars
- Before/after comparison, in the preview and in exports
- Exports one clip or many, and never changes your originals

## Get started

1. Download the zip from [Releases](https://github.com/batfishh/d-log-m-studio/releases) and extract the whole folder. FFmpeg is included, so there is nothing to install.
2. Open `D-Log M Studio.exe`. If Windows shows a warning, it is because the app is not signed: choose **More info**, then **Run anyway**.
3. Download the **D-Log M to Rec.709 LUT** from [DJI's Osmo Action 5 Pro download page](https://www.dji.com/osmo-action-5-pro/downloads).
4. Click **Choose LUT** and select the `.cube` file. The app remembers it.

The LUT is not included, because it is DJI's file. You need 64-bit Windows 10 or 11 and up-to-date graphics drivers.

## Export formats

| Format | Use it for |
|---|---|
| H.264 | Sharing. Plays almost everywhere (8-bit) |
| H.265 10-bit | Smoother skies and gradients at a small size |
| ProRes for editing | Editing again in Resolve, Premiere or Final Cut. ProRes 422 HQ, 10-bit, with uncompressed sound. Up to about 10 GB per minute at 4K 30 fps |

H.264 and H.265 use an NVIDIA graphics card when there is one, and the processor otherwise.

For the most room to grade in another editor, export with the **Natural** look. Rec.709 output has less highlight and shadow range than the original D-Log M clip, so keep your originals.

## Build

The script uses the C# compiler that comes with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

An app you build yourself needs FFmpeg: `winget install Gyan.FFmpeg`. With that installed, this makes the ready-to-use zip in `dist`:

```powershell
powershell -ExecutionPolicy Bypass -File src\package.ps1
```

## Known limits

- Tested on one PC, with an NVIDIA graphics card
- 50 and 60 fps clips preview at half their frame rate. Exports keep every frame
- Reads 3D `.cube` LUTs with a standard 0 to 1 input range

## Disclaimer

This is an independent project, not affiliated with or endorsed by DJI. DJI and Osmo are trademarks of their respective owner.

## License

[MIT](LICENSE) for this project. The release zip also contains an unmodified [FFmpeg build from gyan.dev](https://www.gyan.dev/ffmpeg/builds/), a separate program under the GPL v3. Its license and source link are in the `ffmpeg` folder.
