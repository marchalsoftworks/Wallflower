# Wallflower Beta 1.0.4 RC4 — building from source

## Requirements

- Windows 10 or 11 (x64) and .NET 8 SDK.
- Obtain Print Char 21 from Kreative Software: https://www.kreativekorp.com/software/fonts/apple2/ . Put the unmodified `PrintChar21.ttf` in `Fonts/`. Keep its original license and credit. The exact tested font hash is in `LocalAssets.sha256`.

From PowerShell inside `src`:

```powershell
dotnet build Wallflower.csproj -c Release
dotnet run --project Wallflower.csproj -c Release --no-build
dotnet publish Wallflower.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ..\publish
```

The original icon and logos are included. The new Blue Noise table is included, along with its deterministic standard-library generator (`python Core/GenerateBlueNoise32.py`). Its 1,024 unique UInt16 ranks are stored little-endian. SHA-256: `02e93d314cf8c97f7c2ff6b69526a1f052458c28b315b01c73ab22f1fb580ef2`.

Private reference artwork and historical image fixtures are excluded from public builds. They are not needed for filters, conversion, preview or export. Developer reference comparisons require separately authorized local reference files; developers may copy them into `StyleReferences` beside a local executable for private use. `Restore-LocalAssets.ps1` and `LocalAssets.sha256` are retained for maintainers who have the original private archive; they are optional and not necessary for public builds. Never redistribute artwork without permission. Historical verification fixtures are not shipped.

## RC4 changes

- Public builds no longer include private reference artwork or historical verification fixtures.
- Replaced the old Blue Noise table of unconfirmed provenance with a newly generated deterministic void-and-cluster threshold map. Only Blue Noise dithering output may differ; the conversion and filter algorithms are unchanged.
- Preserved the original Windows icon, RC3 reference path corrections and hidden Developer Tools.
- Updated RC version metadata. This candidate requires a fresh Windows build and smoke test.

## License

See `LICENSE.txt` for MIT terms. Third-party materials retain their respective terms.
