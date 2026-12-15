# Wallflower Beta 1.0.4 RC3 — building from source

This directory contains the RC3 source review snapshot with the exact application icon and project setting restored by the Windows repair script. The C# and XAML files are unchanged from that snapshot. The corrected Windows executable was launched and an APF exported on Windows; CH.1/CH.2 Mosaic references and a Crossrunner export were tested on the preceding RC3 build. An independent reproducible build comparison has not been performed.

## Requirements

- Windows 10 or 11 (x64), .NET 8 SDK with Windows desktop support.
- Print Char 21 from Kreative Software. Obtain it separately from the creator: https://www.kreativekorp.com/software/fonts/apple2/ . Place the unmodified `PrintChar21.ttf` in `Fonts/`. The original license and credit are included there. `LocalAssets.sha256` records the exact font used in the tested build.

The project branding PNG files and restored Windows icon are included. Reference artwork is intentionally not included in this source snapshot pending redistribution review. It is not required to compile the project; developer reference comparisons need those files. Historical verification fixtures are also omitted; the verification script is retained for reference and requires its original fixtures.

From PowerShell opened inside this directory:

```powershell
dotnet build Wallflower.csproj -c Release
dotnet run --project Wallflower.csproj -c Release --no-build
```

To publish a standalone Windows x64 executable:

```powershell
dotnet publish Wallflower.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

For maintainers who already have the original private Preview 33 source archive, `Restore-LocalAssets.ps1 -SourceZip <path-to-original-archive>` restores the original font, reference artwork and historical fixtures with SHA-256 checks. Alternatively, if the corresponding release artwork is authorized for your use, copy its `StyleReferences` directory beside the project. Do not redistribute third-party materials without permission. The included core threshold-map resource also requires provenance confirmation before release.

## RC3 changes

- CH.1 uses `StyleReferences/ChannelOne`, and CH.2 uses `StyleReferences/ChannelTwo`. Channels 3–5 are unchanged; CH.5 No Filter uses the original image.
- RC3 version metadata and original application icon are present; Developer Tools are hidden by default.
- No conversion engine or creative filter code changes relative to the reviewed RC3 source.

## License

See `LICENSE.txt` for the MIT terms applicable to the Wallflower code and documentation. Third-party resources retain their respective terms. The presence of project branding does not imply permission to impersonate MarchalSoftWorks. Confirm rights and asset provenance before public distribution.
