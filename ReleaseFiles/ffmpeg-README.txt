HSVideoExport needs ffmpeg.exe, which is not included in this download.

1. Get a Windows build of ffmpeg 7 or newer, for example the "full" build from https://www.gyan.dev/ffmpeg/builds/
2. Unzip it and copy bin\ffmpeg.exe into this folder (Plugins\HSVideoExport\ffmpeg\ffmpeg.exe).

The plugin also finds ffmpeg in these places, in this order:
- the path set under "Show advanced options" in the Video Export window
- this folder
- Plugins\VideoExport\ffmpeg (the old Video Export plugin's copy; too old for AV1 and some hardware encoders)
- any ffmpeg.exe on your PATH

After changing ffmpeg, press "Re-check encoders" under "Show advanced options".
