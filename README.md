<p align="center">
  <img src="Branding/Negar.png" width="88" alt="Negar arch logo">
</p>

<h1 align="center">Negar</h1>

<p align="center">High-resolution wallpapers, personal photo playlists and a quiet timer for Windows.</p>

<p align="center">
  <strong><a href="https://github.com/SOLONIAx/Negar/releases/latest/download/Negar.exe">Download latest for Windows (.exe)</a></strong>
  &nbsp; · &nbsp;
  <a href="https://github.com/SOLONIAx/Negar/releases/latest/download/Negar-Windows.zip">Portable ZIP</a>
  &nbsp; · &nbsp;
  <a href="https://github.com/SOLONIAx/Negar/releases/latest">Release notes &amp; checksums</a>
</p>

![The Moments theme in Negar showing a breakfast photograph and recent previews](docs/moments.png)

## Start in preview mode

1. Save **Negar.exe** to a folder you want to keep. If you chose the ZIP, extract it first.
2. Open **Negar.exe**, choose a theme and click **Next photo** to browse.
3. Choose **Set wallpaper** to apply once or **Start** to rotate automatically. Click the interval to change the schedule.

Closing the window keeps Negar in the system tray. Right-click its tray icon and choose **Exit** to quit.

**Requirements** · Windows 10 or 11 with .NET Framework 4.8. No installer, administrator access or account is required. The executable is unsigned. The release includes SHA-256 checksums for both downloads.

## What you can do

- **Discover photos.** Explore landscapes, cities, rain, ocean, night scenes, Neon illustrations and everyday Moments. Use Theme mix to combine your favorites.
- **Build a collection.** Save a photo with the heart, import your own files or create a playlist in Gallery. Recent keeps the last ten previews within reach.
- **Match your display.** Fill covers the screen with a centered crop. Fit keeps the full photo visible. Negar checks each screen’s resolution and skips undersized photos.
- **Adjust one picture at a time.** Brightness, contrast, saturation and warmth follow each photo. Your originals stay intact.
- **Use it offline.** The app includes 27 images. Online themes look for new pictures while you browse. Switch on **Settings → App & sources → Use saved photos only** to stop downloads.

## Privacy

Your library, edits and preferences stay in <code>%LOCALAPPDATA%\Negar</code>. Negar has no telemetry and never uploads your photos. Online discovery makes requests directly to eligible providers. Favorites and personal playlists only play photos you select.

[Quick start and photo credits](QuickStart.txt) · [Version history](CHANGELOG.md)

## Upgrading

Exit the old copy through the tray. If you use sign-in startup, disable it in the old copy first and enable it again in the new one. Existing 2.x libraries carry over. Previously enabled rotation can resume on launch. See [Quick start](QuickStart.txt) for migration details.

## Build and test from source

Use Windows PowerShell from this folder on 64-bit Windows with .NET Framework 4.8 and curl.exe. The build uses the Windows C# compiler, embeds the supplied branding files, verifies 24 images by SHA-256 and renders three original scenes. A Git checkout or automatic GitHub source archive fetches missing files from Commons and NASA during the build. Subsequent builds reuse matching local assets. No administrator access, package manager or SDK is needed.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1 -Tests
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1 -Online
~~~

The policy option applies to that process only. The output is in `Negar-2.6.0`. Use `-SkipPhotos` for a build without the 24 embedded photographs if downloading the assets is unavailable. The test suite requires the standard embedded assets. Tests run with isolated data under `bin`, hidden windows and a fake desktop writer. The online option makes real requests and may fail if providers are unavailable.

## How it works

A Windows Forms application using the .NET Framework 4.8 libraries included with modern Windows. The desktop adapter handles each connected monitor. Photo providers and the local library are separate from the window and tray, so tests can substitute the wallpaper writer and exercise the real application logic safely.

Generated binaries, local development checks and downloaded photographs stay outside version control.

Automatic selection checks the visible crop for clarity behind desktop icons. Night also checks scene brightness. Photos remain unchanged. The build renders original Neon scenes from [NeonArt](tools/NeonArt.cs).

## Photo sources and credits

Screenshot photograph by THE 5TH, [Relaxing Breakfast](https://commons.wikimedia.org/wiki/File:Relaxing_Breakfast_(Unsplash).jpg), CC0. See [the full list of credits](QuickStart.txt).

The built-in catalog contains titles, source page references, dimensions, and author and license metadata. It references [Commons Featured Pictures](https://commons.wikimedia.org/wiki/Commons:Featured_pictures) and the [NASA Image Library](https://images.nasa.gov/). The executable includes 22 CC0 photographs, two credited NASA photographs and three original illustrations. Additional photos are downloaded for individual use. Follow the source link for licensing before sharing a photo.

Live [Wallhaven searches](https://wallhaven.cc/help/api) request general SFW photography. Neon combines SFW general and anime scene references with live scenery searches. The app verifies the returned category and rating, uses an HTTPS host allowlist, bounds response sizes and validates images. Community labels are imperfect. Local albums work without network requests.
