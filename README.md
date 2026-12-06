# Patchd EQ Manager

A Windows .NET 10 WPF companion app for managing named parametric EQ presets and applying/copying EQ nodes in Patchd's local `store.json`.

## Features in this starter build

- Import Equalizer APO / Peace-style `.txt` files, including the single-line format exported by many headphone EQ databases.
- Import EQ text from the clipboard.
- Parse preamp plus `ON`/`OFF` filters.
- Edit filter type, frequency, gain, Q and enabled state.
- Save, Save As, duplicate and delete named presets.
- Export presets back to Equalizer APO text.
- Read Patchd `selectableInputs` and their EQ bands.
- Load an input channel's EQ into the editor.
- Apply the current preset to an input channel (with confirmation and a Patchd-running check).
- Copy an EQ node from one input channel to another.
- Preserve non-EQ DSP nodes and unrelated top-level store fields.
- Create a timestamped backup before every Patchd write.

Presets are stored separately at:
`%LOCALAPPDATA%\PatchdEQManager\presets.json`

## Build

Requires Windows and the .NET 10 SDK.

```powershell
dotnet build .\PatchdEQManager.csproj -c Release
dotnet run --project .\PatchdEQManager.csproj
```

## Patchd integration safety

1. Close Patchd before using **Apply preset** or **Copy channel EQ**.
2. Select the actual `store.json` in `%APPDATA%\com.patchd.app`.
3. The app creates `store.json.backup-YYYYMMDD-HHMMSS` before replacing the store.
4. Reopen Patchd and verify the result on one test input before applying broadly.

The app refuses to write if a process whose name contains `patchd` is running.

## Known limitations / items requiring validation

- The supplied store shows EQ as DSP `nodeType: 3`, with `bands` containing `id`, `type`, `frequency`, `gainDb`, `Q`, and `enabled`.
- The numeric band type mapping `0=PK`, `1=LS`, `2=HS` is inferred from the supplied configuration and common EQ semantics. Validate on a disposable/test channel before relying on shelf types.
- The supplied snapshot does not show a preamp field in the EQ node. Preamp is retained in the app's preset and Equalizer APO export, but is not applied to Patchd.
- Current integration targets `selectableInputs`, because the supplied snapshot shows `dspRack` on those channels. Output and bus strip DSP layouts were not established by the supplied file.
- Import parsing recognizes `PK`, `LS`, `HS`, `LP`, `HP`, `NO`, and `AP`; Patchd apply is enabled only for the three currently mapped types (`PK`, `LS`, `HS`). Unsupported filter types remain editable/exportable but cannot be applied.
- The app edits the first EQ node (preferring the first non-empty EQ node) and leaves other DSP nodes untouched.

## Example supported input

```text
Preamp: -13.7 dB Filter 1: ON PK Fc 20 Hz Gain 7.6 dB Q 1.700 Filter 2: ON PK Fc 44 Hz Gain 12.0 dB Q 0.500
```

## v0.2 editor
- Read-only response preview (48 kHz estimate; excludes preamp).
- Color-coded cards with frequency, gain and Q sliders and numeric fields. Tab and Shift+Tab cycle numeric fields separately from mouse-focused sliders.
- The experimental label checkbox is off by default. Export creates a separate store copy with an unverified `title` field on one EQ node; it does not modify the active store or establish whether Patchd displays the title. Treat exported store copies as private because they contain account/configuration metadata.
- Imported or loaded EQ opens as a new unsaved preset; Save As assigns a distinct ID.
- This source has not been compiled on Windows in the authoring environment.

## v0.5
Apply/copy/rack edits restart Patchd if running. Tray process may be terminated after a stability check and backups; unsaved memory state is not guaranteed. Label testing uses an unverified title property and saves label-original and label-test JSON separately. Restore replaces the entire store and backs up the current one. Backups: %LOCALAPPDATA%\PatchdEQManager\Backups.
