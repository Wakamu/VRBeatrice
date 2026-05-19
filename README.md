# VRBeatrice

SteamVR wrist overlay and desktop app for Beatrice VST models, with WASAPI/ASIO audio via MiniVSTHost.

## Build

```powershell
dotnet build VRBeatrice.sln -c Release
```

Outputs (both apps in one folder):

- `bin\Release\WristOverlay.exe` — requires SteamVR
- `bin\Release\VRBeatrice.Desktop.exe` — standalone WPF UI

Only one of the two may run at a time.

## Requirements

- Windows x64, .NET 8
- `MiniVSTHost.exe` and `plugins\` next to the executables (copied from `WristOverlay\` on build if present)
- SteamVR (overlay app only)

## Settings

Audio and models are stored under:

- `%LocalAppData%\VRBeatrice\audio-settings.json`
- `%AppData%\VRBeatrice\` (model chunks and settings)
