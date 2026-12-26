# Release notes

## 2.6.0 · 2026-12-26

- Expanded Moments from two to fourteen full-resolution offline photos. Added offline coverage for Rain, Ocean, Forest and Mountains and an extra City photo. The full release includes 27 images.
- Added background searches to every built-in theme, Discover and Theme mix. New photos can appear before local choices run out. Searches rotate among matching sources and recheck dimensions, ratings and subject tags where applicable.
- Removed the special Neon shortcut from Gallery and the playlist picker. Neon remains available in Home, Discover and Theme mix.
- Show a single connection notice after Windows reports an outage for at least 15 seconds. Temporary provider delays no longer trigger a warning.

## 2.5.0 · 2026-12-26

- Merged Gallery and Playlists on Home and in the tray. Gallery now includes Favorites.
- Saved color adjustments per photo, including automatic playback. Migrated legacy global adjustments to the last preview only.
- Added Restore defaults with confirmation and cancel. Personal collections and wallpaper stay intact.
- Included Neon and Moments in Discover. Added 17 curated CC0 Moments records, with a vintage camera and yellow car available offline.
- Added offline and provider notices, thumbnail-scale decoding, a bounded shared preview cache and interruptible preview searches.

## 2.4.0 · 2026-12-26

- Organized Settings into Wallpaper, Adjustments, Rotation and App & sources. Added rounded controls, plain-language guidance and interval shortcuts.
- Combined the playlist editor and photo gallery. A new playlist opens with an invitation to add photos. Select multiple thumbnails across sources, import files or undo the most recent removal.
- Added a direct playlist picker to Home, Favorites and Gallery. Existing memberships are marked. Creating a destination can save the current photo in the same step.
- Kept the existing library format, wallpaper renderer and automatic rotation rules. Removing the last photo or deleting the active playlist pauses rotation.

## 2.3.1 · 2026-12-26

- Added global brightness, contrast, saturation and warmth with live preview, reset, cancel and non-destructive rendering. Older libraries start at neutral.
- Restored the home interval menu with presets and custom timing at regular and compact sizes.
- Added Neon in the sidebar, Gallery and Theme mix. Three original 5K illustrations play offline. The app checks additional Wallhaven references before downloading.
- Grouped Mountains and Forest under Landscapes while keeping individual mix choices. Moved personal playlist shortcuts into Gallery and Playlists.
- Preserved existing favorites, playlists and display settings. Older personal playlists named Neon receive a unique personal name.

### Layout refinements

- Lowered the name slightly beside the arch and gave native title bars a deeper ink shade.
- Balanced the photo between the heading, navigation controls and recent thumbnails at regular and compact sizes. Wallpaper framing and resolution checks are unchanged.

## 2.2.0 · 2026-12-25

- Paired the Latin name Negar with the blue and lavender arched landscape in the sidebar. The executable, windows, tray and taskbar share the same ten-size icon.
- Updated the interface with midnight navy, petrol blue, light blue controls and periwinkle accents. Windows manages the appearance of native controls and system dialogs.
- Kept the existing library, playback, wallpaper and sign-in controls. First-time migration skips temporary libraries from logo trials.
- Included the original transparent PNG and multi-size ICO in the source distribution. Added checks for both sidebar sizes at 96, 120, 144 and 192 DPI.

## 2.1.0 · 2026-12-21

- Added darker colors and native dark title bars where supported. Enlarged and centered the sharp preview with a thin frosted edge.
- Separated Favorites from Gallery. Gallery opens the full library and includes recent photos, imports and all playlists. The recent strip opens Recent directly.
- Added screen-aware ranking for quieter icon backgrounds. Manual choices and personal collections retain their original presentation.
- Corrected the Night and Rain catalogs, verified Wallhaven tags and added a Night brightness check. Recheck cached matches and keep manual previews separate from theme labels. Added a 6000 × 4000 Iceland aurora for offline use.
- Kept the 2.0 library and native-resolution checks. Exit the previous copy from the tray before launching this version.

## 2.0.0 · 2026-12-20

- Adopted the name Negar and updated the tray icon.
- Fixed crashes when opening Gallery and Playlists. Each modal now uses its actual parent window. Removed early window creation and allowed cached preview files to be released during rapid navigation.
- Added a vertically scrollable Favorites gallery, thumbnail previews, individual wallpaper actions and playlist playback. Unavailable photos can be removed from Favorites without opening the file.
- Added a recent-photo strip and soft, photo-derived lighting to the home window. Moved Fill and Fit into Settings with timer, startup and saved-only browsing preferences.
- Added first-run library import with tests for independent copies, playlist membership, photo history and existing destination protection.
- Tested Windows Forms controls with temporary profiles and a simulated wallpaper writer. Live sign-in and wallpaper changes are excluded from the suite.

## 1.1.0 · 2026-12-20

- Fill is the default for fresh and upgraded libraries. A centered crop covers each screen without faded margins or stretched pixels. Fit remains available for whole-photo viewing.
- The preview and lossless wallpaper renderer use the same cropping calculation. The layout menu offers a preview for each distinct display resolution.
- Selection gives more weight to photos that match the proportions of the connected displays. Both native dimension checks still apply to all sources.
- Existing photos, favorites, playlists and timer preferences carry over. Exit the old tray process before opening the new build and click Set wallpaper to reapply a photo.
- Regression tests compare the perimeter of saved bitmaps with the preview, including 3:2 images on 1920 × 1080 and simulated portrait displays. Actual Windows wallpaper and startup writes remain excluded from tests.

## 1.0.0 · 2026-12-20

First portable Windows release.

- Browse seven photographic themes, Discover, and a custom theme mix.
- Explore 215 Wikimedia Commons featured photos and 10 NASA photos on demand, plus live general SFW Wallhaven results. Two CC0 photographs are included for offline use.
- Save favorites, revisit ten recent pictures and create personal playlists from online photos or local imports.
- Run a configurable 1-minute to 7-day timer, pause, or apply a single photo. Sign-in startup is optional.
- Check the oriented photo's actual dimensions against each monitor. Render an uncropped foreground onto a lossless bitmap for each distinct display resolution.
- Keep settings and protected photo copies per Windows user. Limit unprotected photo storage to 250 MiB.

### Verification and limitations

The Windows test harness renders hidden forms, exercises playback with a simulated wallpaper writer, verifies cache eviction and restart behavior, checks EXIF orientation, and rejects undersized foregrounds including 1080p on 4K. Live tests separately exercise the three image hosts.

The desktop adapter was tested through read-only enumeration on one physical display and simulated target sizes. Wallpaper changes and sign-in startup writes were deliberately excluded. Provider availability and third-party safety labels can vary. The executable is unsigned.
