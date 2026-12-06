# Patchd EQ Manager

An unofficial Windows companion application for managing parametric EQ presets in Patchd.

## Features

- Named EQ preset library.
- Save, duplicate, rename and edit presets.
- Import Equalizer APO and Peace EQ text files.
- Import PEQ settings directly from the clipboard.
- Compatible with common Squiglink and Hangout Audio EQ exports.
- Frequency response visualization.
- Individual frequency, gain and Q controls.
- Full filter type names.
- Multiple EQ nodes per channel.
- Copy EQ settings between channels.
- Support for selectable and fixed input channels.
- Automatic Patchd restart when applying changes.
- Configuration backups and restoration.
- Experimental custom Patchd EQ labels.

## Download

Two Windows x64 editions are available:

| Edition | Requirements |
| --- | --- |
| Standalone | No additional .NET installation |
| Lite | .NET 10 Desktop Runtime |

Both editions are single-file executables.

The standalone edition includes the .NET runtime and automatically extracts required native components.

## Installation

1. Download the desired executable from the Releases page.
2. Launch the executable.
3. Select a Patchd channel and EQ node.

No installer is required.

Presets, labels and backups are stored in the Windows local application data directory.

## Importing EQ presets

Export parametric EQ settings from a compatible headphone measurement website or Equalizer APO configuration.

Example:

    Preamp: -3.0 dB
    Filter 1: ON LSC Fc 105 Hz Gain 3.0 dB Q 0.70
    Filter 2: ON PK Fc 2500 Hz Gain -2.0 dB Q 1.00
    Filter 3: ON HSC Fc 10000 Hz Gain -3.0 dB Q 0.70

Use Import from Clipboard or Import Equalizer APO TXT.

## Configuration safety

Patchd EQ Manager modifies Patchd's saved mixer configuration.

Configuration backups are created before modifications.

Patchd may restart when applying an EQ. If Patchd remains running in the system tray, its process may be terminated after configuration stability checks and backups.

This cannot guarantee preservation of unsaved in-memory changes.

Configuration exports and backups may contain private account or device information. Do not share them publicly.

## Known limitations

- Imported preamp values are retained but are not automatically applied to Patchd.
- Positive EQ gain may require manual attenuation to prevent clipping.
- Experimental native EQ labels are not guaranteed to work.
- Patchd output and bus EQ integration is not currently supported.
- Changes to Patchd's internal configuration format may affect compatibility.
- Frequency response visualization is an estimated filter response, not a live spectrum analyzer.

## Building from source

Requires Windows and the .NET 10 SDK.

    dotnet build PatchdEQManager.csproj -c Release

### Standalone executable

    dotnet publish PatchdEQManager.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false

### Lite executable

    dotnet publish PatchdEQManager.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:PublishTrimmed=false

## Disclaimer

Patchd EQ Manager is an independent, unofficial companion application.

It is not affiliated with, endorsed by, or maintained by the developers of Patchd.

## License

MIT License. See LICENSE for details.