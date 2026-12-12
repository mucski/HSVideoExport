# HSVideoExport

Video exporter for Honey Select Studio NEO. A rebuild of joan6694's Video Export with sound and modern encoders.

## Features

- **Timeline audio in the video.** Audio clips on Timeline tracks are mixed and added to the export, in sync with the recorded frames. Trims, offsets, fades, volumes and clips saved inside the scene are all included. Timeline speed changes pitch the sound, and a paused Timeline is silent, just like playback.
- **No dropped frames.** Recording is offline: every frame is exactly 1/fps of scene time, however slowly the game renders it. Hitches never show up in the video.
- **Formats:** WebM, MP4, MKV, MOV, GIF and PNG image sequences.
- **Encoders:** VP9, AV1 (SVT, NVIDIA, Intel, AMD), H.264 and HEVC (software, NVIDIA, Intel, AMD), ProRes, FFV1 and lossless H.264. At startup the plugin checks which encoders your PC can actually run and lists only those.
- **Simple quality and speed sliders** that show the actual encoder setting they map to.
- **Transparent backgrounds,** including a side-by-side colour + mask layout for players that can't read transparent video.
- **Small WebM preset:** one click for a small, widely supported WebM (VP9 + Opus).
- **Stop automatically** after a number of frames or seconds, a number of animation loops, or a number of Timeline loops (respects the Timeline preview range). Optional warm-up loops let physics settle first.
- **Capture sources:** Built-in (Normal, Immediate, or Win32 with the UI included) and HoneyShot, if it is installed.
- Optionally keep the frames as PNG images, add a prefix or suffix to file names, resize, rotate, pass extra ffmpeg options, and close Studio when done.

## Install

1. Copy the `Plugins` folder into your Honey Select folder.
2. Get ffmpeg: see `Plugins\HSVideoExport\ffmpeg\README.txt`.
3. Start Studio NEO and click the film-frame button on the Studio toolbar.

HSUIKit.dll is included and shared with other HSUIKit plugins. If you already have a newer copy, keep the newer one.

The old Video Export plugin can stay installed alongside it.

## Output

Videos go to `Plugins\HSVideoExport\Output` unless you set another folder in the window.

## Credits and licence

Based on Video Export by joan6694 (GPL-3). Released under the GNU General Public License v3, see LICENSE.
ffmpeg is a separate program by the FFmpeg project and is not included.

## Building

Needs the .NET Framework 3.5 targeting pack and MSBuild (Visual Studio 2019 Build Tools works).

1. Clone [HSUIKit](https://github.com/mucski/HSUIKit) next to this folder and build it.
2. Put a Honey Select install at `..\HoneySelect`, or pass its folder: `msbuild HSVideoExport.csproj /p:Configuration=Release /p:HSDir="C:\path\to\HoneySelect"`.
3. The build copies HSVideoExport.dll into that install's `Plugins` folder.

`Tests\HSVideoExport.Tests.csproj` is a small console program that tests the ffmpeg command lines, encoder catalogue and audio mixer; `build.sh` builds and runs it first.
