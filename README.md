# D-Log M Studio

A small Windows app that turns flat D-Log M footage from the DJI Osmo Action 5 Pro into finished video, without opening a full editor.

- Converts D-Log M to Rec.709 with a LUT you choose
- Eight looks: Natural, Cinematic, Dreamy, Vintage, Golden hour, Moody, Cool blue, Black & white
- Exposure, warmth, contrast, saturation, glow, grain, vignette and widescreen bars
- Before/after comparison, in the preview and in exports
- Exports one clip or many, and never changes your originals

## Setup

1. Use 64-bit Windows 10 or 11.
2. Install [FFmpeg](https://ffmpeg.org/) (a full build):
   ```powershell
   winget install Gyan.FFmpeg
   ```
3. Download the **D-Log M to Rec.709 LUT** from [DJI's Osmo Action 5 Pro download page](https://www.dji.com/osmo-action-5-pro/downloads).
4. Build the app (see below) and open it. Click **Choose LUT** and select the `.cube` file. The app remembers it.

The LUT is not included in this repository.

## Export formats

| Format | Use it for |
|---|---|
| H.264 | Sharing. Plays almost everywhere (8-bit) |
| H.265 10-bit | Smoother skies and gradients at a small size |
| ProRes for editing | Editing again in Resolve, Premiere or Final Cut. ProRes 422 HQ, 10-bit, with uncompressed sound. Up to about 10 GB per minute at 4K 30 fps |

H.264 and H.265 use an NVIDIA graphics card when there is one, and the processor otherwise.

For the most room to grade in another editor, export with the **Natural** look. Rec.709 output has less highlight and shadow range than the original D-Log M clip, so keep your originals.

## Build

No tools to install. The script uses the C# compiler that comes with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

## Known limits

- Tested on one PC, with an NVIDIA graphics card
- 50 and 60 fps clips preview at half their frame rate. Exports keep every frame
- Reads 3D `.cube` LUTs with a standard 0 to 1 input range

## Disclaimer

This is an independent project, not affiliated with or endorsed by DJI. DJI and Osmo are trademarks of their respective owner.

## License

[MIT](LICENSE)
