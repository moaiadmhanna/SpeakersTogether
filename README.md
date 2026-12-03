# Speakers Together

Play your PC's sound on several Bluetooth speakers at the same time.

Windows only sends audio to one output device at a time. Speakers Together captures whatever Windows is playing and streams it to every Bluetooth speaker you switch on, with a per-speaker delay so they stay in sync.

## Features

- Lists every paired Bluetooth speaker, connected or not, and updates when one connects or disconnects
- Turn each speaker on or off with a switch
- Volume and delay slider per speaker
- Sync click: plays a tick on every speaker so you can line them up by ear
- Mutes your PC speakers while playing and points Windows output at the source, then restores both when you stop
- Remembers your speakers and delays between sessions

## Requirements

- Windows 10 or 11
- A Bluetooth adapter. Streaming to 3 or more speakers works best on Bluetooth 5.x. If one speaker stutters, a USB Bluetooth 5 dongle usually fixes it.
- To build from source: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## Usage

1. Pair your speakers in Windows (**Settings → Bluetooth & devices**).
2. Open Speakers Together and switch on the speakers you want to play on.
3. Leave **Sound from** on your PC speakers and click **Start**.
4. Play music in any app.

### Syncing speakers

Each Bluetooth speaker has its own delay, and different models can be 100–300 ms apart. To line them up:

1. Turn on **Sync click**.
2. Stand between the speakers.
3. Slide **Delay** up on the speaker you hear first until the ticks sound like one.

Speakers of the same model usually need little or no adjustment.

## Build

```powershell
dotnet build -c Release
```

Run it:

```powershell
dotnet run -c Release
```

Package a single `.exe` that runs without .NET installed:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

## How it works

| File | Role |
|------|------|
| `AudioEngine.cs` | Captures the source device with WASAPI loopback and feeds every output channel; generates the sync click |
| `OutputChannel.cs` | One Bluetooth output: buffers audio, applies the delay, resamples to the speaker's rate, corrects slow drift |
| `AudioDevices.cs` | Detects Bluetooth (A2DP) speakers, watches for device changes, switches the Windows default output |
| `SpeakerItem.cs` | State for one speaker in the list |
| `Settings.cs` | Saves selection and delays to `%AppData%\MultiBtAudio\settings.json` |
| `MainWindow.xaml` | The window |

Audio is handled with [NAudio](https://github.com/naudio/NAudio).

## Limitations

- Bluetooth speakers don't report their internal delay, so syncing different speaker models is done by ear.
- If the app crashes while playing, your PC speakers stay muted. Unmute them with the volume key.
- Hands-free (call) profiles are ignored; only stereo Bluetooth audio speakers are listed.
