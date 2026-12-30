# First import from a named source

Start with a small event. Use a new empty catalog and an empty repository for this walkthrough. If you have existing managed files or an existing photo database, follow the [upgrade instructions](photo-upgrade.md) first. To practice without personal images, use the [three-GIF tutorial](api-console-guide.md).

## Connect once

Run PowerShell from the published console directory. Replace the example URL with your running API address and adjust both absolute paths. Use HTTPS for remote connections. Create the directories first. Inbox contains `1973\Holiday in Italy` with your source images. Repository is separate and empty.

```powershell
$app = (Resolve-Path .\Smurfs.UI.Console.API.dll).Path
$env:Api__BaseUrl = 'https://localhost:7231/'
dotnet $app login
dotnet $app inspect-configuration
```

Check the endpoint and any root override before continuing. Sign in with an existing account. For automation see [authentication](api-console-reference.md). Stop after a failed command and check `$LASTEXITCODE`.

```powershell
dotnet $app initialize-repository --root 'C:\PhotoTest\Repository' --name Family
dotnet $app add-source --name Inbox --folder 'C:\PhotoTest\Inbox'
dotnet $app inspect-configuration --online
```

Confirm the pairing and Inbox path. Initialization writes a shared ID to the catalog and the root marker. The first binding becomes the default. Keep the same source name and ID for subsequent events.

## Preview one event

```powershell
$selection = @('--source','Inbox','--directory','1973/Holiday in Italy')
$placement = @('--year','1973','--subfolder','Holiday in Italy','--date-evidence','Family album')
dotnet $app inventory-photos @selection @placement --show all
```

Only direct files are included. For nested event folders append `$selection += '--recursive'` in PowerShell and repeat the preview. Check skipped directories, unsupported files, duplicate groups, date conflicts and proposed paths. The selected directory preserves provenance. The supplied year and folder place new originals under `Originals/1973/Holiday in Italy`. Omit `--subfolder` for the year alone. A supplied year wins a disagreement on a new registration without prompting. Resolve unexpected conflicts now.

## Import and verify

```powershell
dotnet $app import-photos @selection @placement
dotnet $app check-photos
dotnet $app inventory-photos @selection @placement --show all
```

Compare new originals with new occurrences. Identical bytes can have several source paths. An unchanged retry should add neither photos nor provenance. In the WebClient open **Photos**, select an image and compare **Current managed path**, **Expected folder** and **Import provenance** with the console. Keep the source files until you have verified an independent backup and completed the [removal review](photo-operations.md).
