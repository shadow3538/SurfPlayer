# Surf Player

An offline video and audio player for Android, written with .NET MAUI.

## Features
- Video player (LibVLC): gestures, picture-in-picture, A-B repeat and clip saving, subtitle position and background
- Audio player: eight animated styles, equalizer, lyrics (.lrc), car mode, resumes the last queue
- Crossfade between songs and a home screen widget
- Ringtone cutter, basic converter (FFmpeg), large and duplicate file finder
- Playlists, private vault, recycle bin, backup and restore

## Requirements
- .NET 11 SDK with the MAUI Android workload
- Android SDK
- A 64-bit (arm64) phone with Android 7.0 or newer

## Build

    dotnet build SurfPlayer.csproj -f net11.0-android -c Release

To sign with your own key, create a keystore with the alias `surfplayer` and add a
`signing.local.props` file next to the project (git ignores both):

    <Project>
      <PropertyGroup>
        <AndroidKeyStore>True</AndroidKeyStore>
        <AndroidSigningKeyStore>surfplayer.keystore</AndroidSigningKeyStore>
        <AndroidSigningKeyAlias>surfplayer</AndroidSigningKeyAlias>
        <AndroidSigningStorePass>your-password</AndroidSigningStorePass>
        <AndroidSigningKeyPass>your-password</AndroidSigningKeyPass>
      </PropertyGroup>
    </Project>

## Releasing an update
1. Raise `ApplicationDisplayVersion` and `ApplicationVersion` in `SurfPlayer.csproj`.
2. Build the signed release APK.
3. On GitHub, publish a release tagged `v` plus the display version (for example `v0.10.0`) and attach the APK.

The app checks the latest release once a day and offers the download.

## Developer
MD ABDUL MALEK · [GitHub](https://github.com/shadow3538) · [Facebook](https://www.facebook.com/shadow.xxy)
