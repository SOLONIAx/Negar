<img src="Branding/Negar.png" width="72" alt="Negar">

# Negar

A portable wallpaper app for Windows 10 and 11. Explore high-resolution photography, save favorites and rotate a theme or a personal playlist from the system tray.

## Get started

1. Open **Releases** and download **Negar-2.6.0-portable.zip** under **Assets**. The automatic source archives are for developers.
2. Extract the ZIP to a folder you want to keep. Open **Negar.exe**. Negar uses .NET Framework 4.8 and needs no administrator privileges or account.
3. Pick a theme and click **Next photo** to browse. Choose **Set wallpaper** to apply once or **Start** to turn on rotation.

The first launch starts in preview mode. Closing the window keeps the app in the system tray. Right-click its tray icon and choose **Exit** to quit.

[Quick start and photo credits](QuickStart.txt) · [Release notes](CHANGELOG.md)

## Library and privacy

Your pictures, playlists, settings and adjustments stay in <code>%LOCALAPPDATA%\Negar</code> on your PC. There are no analytics or photo uploads. Online themes request pictures directly from providers. Enable **Settings → App & sources → Use saved photos only** to work offline.

**Gallery** brings all photos, favorites, recent previews, imports and your playlists together. The **Favorites** shortcut still opens a focused view of liked photos.

- Use **Add to playlist** from Home or a selected photo to choose a destination or create one.
- Inside a playlist, choose **Add photos** and select thumbnails from any collection. Your selections carry over as you switch sources. Confirm the count to add them together. **Import photos** copies local files into the library even if you cancel adding them to a playlist.
- **Remove from playlist** affects membership only. Use **Undo** to restore the last removal. **Delete playlist** asks for confirmation. Deleting the active playlist pauses rotation.
- **Preview** opens the selected image on Home. **Play playlist** sets the selected image if eligible and starts rotation.

## Wallpaper and rotation

**Settings** groups Wallpaper, Adjustments, Rotation and App & sources in a sidebar. Fill uses a centered crop at each screen's native resolution. A compact frosted rim surrounds the sharp home preview. Native captions follow the dark palette on supported Windows versions. High contrast and system dialogs retain Windows styling.

Automatic theme selection compares screen crops for texture, brightness and contrast, with extra weight on the left where desktop icons often sit. It never edits the photo to improve a score. Curated IDs and verified provider tags constrain theme matches. Night also checks the actual image for a dark sky and scene. These checks are approximate. If no eligible match is available, the current wallpaper stays in place. Personal collections are exempt from these preferences.

- Click the interval on the home screen to choose a preset or enter custom minutes. Paused rotation stays paused.
- **Settings → Adjustments** has four live controls. Edits are saved by photo. Untouched photos start neutral. **Set wallpaper** applies the current photo without advancing. Reset restores the neutral values. Cancel discards edits.
- **Restore defaults** is staged until you save. It clears all per-photo edits, pauses playback, turns off sign-in startup for this copy, restores the default mix and returns to Discover with Fill, online sources and a two-hour timer. It retains favorites, playlists, imports, history and the current desktop.

## Themes

- **Discover** includes every built-in subject. Use **Theme mix** for a specific combination. Your private imports stay in the library and your own collections.
- **Moments** covers cars, still life and everyday details. The offline collection includes 14 full-resolution photographs at 4K or larger, including 12 historical CC0 photographs via Wikimedia Commons and two NASA still lifes. Online browsing adds related Commons and NASA originals and runs rotating subject searches on Wallhaven. See [photo credits](QuickStart.txt). Negar does not connect to the [Unsplash API](https://help.unsplash.com/en/articles/2511257-guideline-replicating-unsplash), whose rules exclude wallpaper applications.
- **Online discovery** prepares one new picture in the background for every built-in theme, Discover and Theme mix. Next photo and automatic rotation can use new downloads even while the local collection has unplayed pictures. Each search combines matching catalog entries and live results, subject to availability, safety and screen size. Favorites and personal playlists only play your selections.
- **Offline notice** appears after Windows reports no Internet access for at least 15 seconds. It clears on reconnection. Slow providers and failed downloads stay silent. Turn on **Use saved photos only** to stop online requests. You can change themes or open Gallery or Settings during a preview search. The shared thumbnail and preview cache has a 96 MiB budget. Additional memory is used for active windows, decoding and full-size wallpaper rendering.
- **Neon** is an illustration theme on Home and in Theme mix. Gallery groups these pictures with your other photos. Its three original 5120 × 2880 scenes are generated at build time by [NeonArt](tools/NeonArt.cs). Online mode can fetch additional game, anime and cyberpunk landscapes after checking the current Wallhaven rating, file details and subject tags. Third-party artwork is never packaged.
- **Landscapes** now includes Mountains and Forest. Both remain available in Theme mix. Existing personal playlists named Neon or Moments gain a (personal) suffix and a number if needed.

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

## Architecture

A Windows Forms application using the .NET Framework 4.8 libraries included with modern Windows. The desktop adapter handles each connected monitor. Photo providers and the local library are separate from the window and tray, so tests can substitute the wallpaper writer and exercise the real application logic safely.

Generated binaries, local development checks and downloaded photographs stay outside version control.

The sidebar pairs the blue and lavender arch with the name Negar in Segoe UI Semibold, a Windows system font. The build embeds the original transparent [arch](Branding/Negar.png) and the [ten-size Windows icon](Branding/Negar.ico) directly. These files are included in source archives. No additional fonts or graphics tools are required.

## Photo sources

The built-in catalog contains titles, source page references, dimensions, and author and license metadata. It references [Commons Featured Pictures](https://commons.wikimedia.org/wiki/Commons:Featured_pictures) and the [NASA Image Library](https://images.nasa.gov/). The executable includes 22 CC0 photographs, two credited NASA photographs and three original illustrations. Additional photos are downloaded for individual use. Follow the source link for licensing before sharing a photo.

Live [Wallhaven searches](https://wallhaven.cc/help/api) request general SFW photography. Neon combines SFW general and anime scene references with live scenery searches. The app verifies the returned category and rating, uses an HTTPS host allowlist, bounds response sizes and validates images. Community labels are imperfect. Local albums work without network requests.
