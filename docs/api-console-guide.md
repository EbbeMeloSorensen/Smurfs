# API Console technical tutorial

Use `Smurfs.UI.Console.API` to browse and create Smurfs or preview and copy a photo collection. Each command runs once and exits. You can try the first two exercises without an account, a running API or any personal photos.

**What you will see.** Three small images produce two different kinds of match. A renamed copy shares its original's destination. A different image with the same filename needs a suffix. After one test registration, you can also tell which source paths the catalog already knows.

| I want to… | Start here |
| --- | --- |
| Import my own photos with saved folders | [Import photos by name](#import-photos-by-name) |
| Reopen a terminal or recover missing variables | [Session recovery](#session-recovery) |
| Try a read-only scan | [Build the console](#1-build-the-console) |
| Sign in to my existing API | [Use your own environment](#use-your-own-environment) |
| Practice with a private test database | [Start a disposable API](#3-start-a-disposable-api) |
| Understand a report or fix an error | [Read the results](#read-the-results) or [Troubleshooting](#troubleshooting) |

## Import photos by name

For routine use start with [First import](photo-start.md) and [Operations](photo-operations.md). The disposable tutorial begins at [step 1](#1-build-the-console).

Use this workflow for your own collection. The numbered exercise below uses disposable files and shows the underlying IDs separately. Start the updated API with the database you intend to keep. Check the listening address and database as in [step 3](#3-start-a-disposable-api). Use the same address each time.

Open PowerShell in `src\Smurfs.UI.Console.API\bin\Debug\net10.0` after building the console. Adjust the URL and paths. Both folders must exist and neither may contain the other.

```powershell
$env:Api__BaseUrl = 'http://127.0.0.1:52741/'
.\Smurfs.UI.Console.API.exe login
.\Smurfs.UI.Console.API.exe initialize-repository --root 'C:\PhotoTest\Repository'
```

Initialize only an empty directory and an empty photo catalog. You can append `--name "Family"`. To reconnect after a move, use `configure-repository --root PATH` instead. Keep the hidden marker with the originals. For an existing unpaired collection, start with `check-photos --legacy --repository-root PATH`, resolve discrepancies and run `configure-repository --root PATH --adopt`. See [repository pairing and interrupted setup](behavioral/api-console.md#repository-pairing).

**Choose one source setup command.** For a new collection, run this once.

```powershell
.\Smurfs.UI.Console.API.exe add-source --name Inbox --folder 'C:\PhotoTest\Inbox'
```

**Already imported these files using a GUID?** Use the following command instead, supplying the original ID from your saved file or the import provenance in the WebClient. Adjust the file path first. A new ID would record a separate origin for the same files.

```powershell
$oldId = [guid]((Get-Content -LiteralPath 'C:\PhotoTest\source-id.txt' -Raw -ErrorAction Stop).Trim())
.\Smurfs.UI.Console.API.exe add-source --name Inbox --folder 'C:\PhotoTest\Inbox' --source-id $oldId
```

The first local source is the default. **Inventory, import and cleanup now process direct files only.** Add `--recursive` to include subfolders. For a single event, use the same selection throughout. Review the inventory before running import.

```powershell
$selection = @('--source', 'Inbox', '--directory', '1973\Holiday in Italy')
.\Smurfs.UI.Console.API.exe inventory-photos @selection
.\Smurfs.UI.Console.API.exe import-photos @selection
.\Smurfs.UI.Console.API.exe list-removable-photos @selection
```

The event directory must exist beneath Inbox. The full path from Inbox is preserved for provenance. The directory selection does not change the managed destination. To include folders below the event, add `--recursive` to all three commands. Omit `--directory` for direct files in the source root.

Check the folder and preview the proposed destinations before copying anything.

```powershell
.\Smurfs.UI.Console.API.exe inspect-configuration
.\Smurfs.UI.Console.API.exe inventory-photos
```

The default preview is a text summary. Run `inventory-photos --format json` to inspect `localStatus` or see [inventory reports](behavioral/api-console.md#inventory-reports) for Excel export. A free destination shows `available`. After import, preview again to see `verified` for a matching original. When the preview looks right, import and check the originals.

```powershell
.\Smurfs.UI.Console.API.exe import-photos
.\Smurfs.UI.Console.API.exe check-photos
```

Open **Photos** in the WebClient and select a managed photo. Compare its repository path with the file under your repository root. Under **Import provenance**, look for **Inbox** and the source-relative path. Expand **Collection ID** if you need the underlying ID.

To estimate how much space the source copies occupy, run the following command. It leaves every file and provenance record in place.

```powershell
.\Smurfs.UI.Console.API.exe list-removable-photos
```

Review the eligible paths, retained paths and potential savings. Use `--show eligible` for the complete candidate list. Verify an independent backup before manually removing anything. Check [the status definitions](behavioral/api-console.md#assess-source-cleanup) before interpreting the total. The estimate does not check for a separate backup.

In a new shell, set the same API URL and repeat the preview and import. Sign in again if the login expired. For another folder, add a second name and select it with `inventory-photos --source Camera` or `import-photos --source Camera`. Use the following commands individually as needed. Changing a catalog name affects every client. Moving a folder only changes this profile.

```powershell
.\Smurfs.UI.Console.API.exe inspect-configuration --online
.\Smurfs.UI.Console.API.exe set-default-source --name Camera
.\Smurfs.UI.Console.API.exe set-default-source --clear
.\Smurfs.UI.Console.API.exe update-source --name Inbox --folder 'C:\PhotoTest\Moved'
.\Smurfs.UI.Console.API.exe update-source --name Inbox --new-name Family
```

On a second computer, use the same rename command to reconnect Inbox to Family after online inspection reports the changed name. The collection ID stays the same. Keep source folders separate. A folder and its parent cannot both be sources.

Use `remove-source --name Family` to forget one binding, or `reset-configuration` to forget the saved root and all bindings for the current address. Neither command signs you out. Check `inspect-configuration` again because environment variables and application settings still apply. Changing settings does not move files.

See [Named photo sources](behavioral/api-console.md#named-photo-sources) for configuration scope and backup limits.

## 1. Build the console

Use the .NET 10 SDK with Windows PowerShell 5.1 (including Visual Studio Developer PowerShell) or PowerShell 7. Open **Terminal A** at the repository root, the directory containing `Smurfs.sln`. In Visual Studio, open **View → Terminal**, select PowerShell and check the directory. Use `dotnet --version` and `$PSVersionTable.PSVersion` to check your tools.

```powershell
dotnet build src/Smurfs.UI.Console.API
$app = (Resolve-Path 'src/Smurfs.UI.Console.API/bin/Debug/net10.0/Smurfs.UI.Console.API.dll').Path
dotnet $app --help
dotnet $app inventory-photos --help
```

Keep Terminal A open. If you close it, follow [Session recovery](#session-recovery). The variable `$app` points to the built console. Running the DLL directly keeps build messages out of redirected inventory reports. If you rebuild in Release, replace `Debug` with `Release` in the path.

| Command | What it does | Needs the API? |
| --- | --- | --- |
| `dotnet $app --help` | Lists commands. Add `--help` after any verb for its options. | No |
| `dotnet $app list-removable-photos` | Estimates potential savings for the default collection without deleting files. | Yes |
| `dotnet $app inventory-photos --source $source` | Inspects direct files and suggests destinations. Add `--recursive` for descendants. | No |
| `dotnet $app inventory-photos --source $source --repository` | Compares the scan with managed originals. | Yes |
| `dotnet $app login` | Saves a login for the selected API address. | Yes |
| `dotnet $app listsmurfs` | Lists the first 25 Smurfs. Use `--page` and `--page-size` for other pages. The maximum size is 50. | Yes |
| `dotnet $app createsmurf --name "Tutorial Smurf"` | Creates a persistent catalog entry. | Yes |
| `dotnet $app logout` | Removes the locally saved login for this address. | No |

To debug a command in Visual Studio, select **Smurfs.UI.Console.API** as the startup project. Open its debug launch profile and put only the verb and options in **Command line arguments**, for example `inventory-photos --source "D:\Images"`. Use an absolute folder path. PowerShell variables such as `$source` belong to the terminal. Use Ctrl+F5 to run without the debugger. For the exercises below, use the terminals so you can reuse variables and capture output.

## 2. Try an offline inventory

In Terminal A, create a fresh temporary folder with two subfolders. The following block writes three one-pixel GIFs. The first two share the same bytes. The last differs by one color byte.

```powershell
$lab = Join-Path ([IO.Path]::GetTempPath()) ("smurfs-preview-" + [guid]::NewGuid())
[IO.Directory]::CreateDirectory($lab) | Out-Null
$source = Join-Path $lab 'Inbox'
$a = [IO.Directory]::CreateDirectory((Join-Path $source 'A')).FullName
$b = [IO.Directory]::CreateDirectory((Join-Path $source 'B')).FullName
$gif = [Convert]::FromBase64String('R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==')
[IO.File]::WriteAllBytes((Join-Path $a 'Photo.gif'), $gif)
[IO.File]::WriteAllBytes((Join-Path $a 'Renamed.gif'), $gif)
$gif[16] = 0
[IO.File]::WriteAllBytes((Join-Path $b 'Photo.gif'), $gif)
$lab
```

Keep a note of the printed `$lab` path in case you reopen the terminal. Save the report **outside the scanned directory**. Select JSON Lines explicitly and use a fresh filename for each export. Read the exit code immediately after the command. Zero means success.

```powershell
$report = Join-Path $lab 'offline.jsonl'
dotnet $app inventory-photos --source $source --recursive --format json --output $report
$LASTEXITCODE
$rows = @(Get-Content -LiteralPath $report | ForEach-Object { $_ | ConvertFrom-Json })
$rows[0..2] | Format-Table path, duplicateOf, suggestedDestination
$rows[0].metadata | Format-List
$rows[-1] | Format-List
```

Expect the following on Windows. The source paths use Windows separators and the proposed repository paths use forward slashes.

| Source | Duplicate of | Suggested destination |
| --- | --- | --- |
| `A\Photo.gif` | — | `Originals/UnknownYear/Photo.gif` |
| `A\Renamed.gif` | `A\Photo.gif` | `Originals/UnknownYear/Photo.gif` |
| `B\Photo.gif` | — | `Originals/UnknownYear/Photo_3206cfbc.gif` |

**Check your result.** You should see 3 files, 102 bytes, 2 unique hashes, 1 duplicate group, 1 extra file, 34 duplicate bytes and 0 failures. The GIFs have no capture date, so the preview uses `UnknownYear`. The suffix comes from the first eight characters of the third file's SHA-256 digest. No `Originals` folder has been created.

To inspect just the extra copies in a larger report, filter out the summary and select rows with a duplicate reference.

```powershell
$rows | Where-Object { $_.duplicateOf } | Select-Object path, duplicateOf, sizeBytes, sha256
```

You can stop here or run the same read-only command on a small folder of your own. Keep the synthetic `$source` and `$rows` for the remaining exercises. A scan reads every accessible file and may download cloud placeholders. Reports can include filenames, location and camera information. Store them privately.

## 3. Start a disposable API

**Use a separate test database for this exercise.** Starting the API applies migrations automatically. Steps 4 and 6 write sample records. If you are resuming a previous exercise, use [Session recovery](#session-recovery) to reopen its database instead.

Open **Terminal B** at the repository root. Leave Terminal A open. Build the API and choose a new temporary SQLite filename. Copy the full path printed by `$db` somewhere you can find it after closing the terminal.

```powershell
dotnet build src/Smurfs.API
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$db = Join-Path ([IO.Path]::GetTempPath()) ("smurfs-{0}.db" -f [guid]::NewGuid())
$db
```

Once the build succeeds, paste the following command into **Terminal B as one line**. It may wrap visually. Keep the `--` before `--urls` so the API receives the port, database and logging options together. The HTTP address is for this local exercise only. Use trusted HTTPS for a remote API.

```powershell
dotnet run --no-build --no-launch-profile --project src/Smurfs.API -- --urls http://127.0.0.1:52741 --Database:Provider Sqlite --ConnectionStrings:Sqlite "Data Source=$db" --Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Connection Debug
```

### Verify the port and database before signing in

1. **Check the listening address in Terminal B.** Wait for `Now listening on: http://127.0.0.1:52741`. If you see `http://localhost:5000` or another unexpected address, stop this run with Ctrl+C. Check that `$db` still holds your test path and paste the complete launch command again.
2. **Check the database path in Terminal B.** The final logging option prints connection details. Scroll up or search for `Opened connection to database`. Compare the full path after `on server` with the path printed by `$db`. They must match. In SQLite, `main` is the database alias. The path identifies the file. If you see `Smurfs_API.db`, another file or no matching connection message, stop before making any changes.
3. **Check the API from Terminal A.** Leave Terminal B running. Run the read-only request below in Terminal A. It checks that the service on this port advertises the photo registration endpoint. It sends no credentials and creates no records.

```powershell
$base = 'http://127.0.0.1:52741/'
$api = Invoke-RestMethod -Uri "${base}swagger/v1/swagger.json" -TimeoutSec 5 -ErrorAction Stop
$api.paths.PSObject.Properties.Name -contains '/api/photoregistrations'
```

Expect **True**. The following example shows the two messages to look for in Terminal B. Your username and generated filename will differ, and other log lines may appear between them.

```text
Opened connection to database 'main' on server 'C:\Users\Alex\AppData\Local\Temp\smurfs-d307200e-38c1-4188-a7ec-93799b6830f9.db'.
Now listening on: http://127.0.0.1:52741
```

If the request fails or returns False, do not send the login request yet. Check that Terminal B is still running and that both URLs match. If port 52741 is occupied, choose a free port and use it in the launch command, the check above and step 4. A successful request alone cannot tell you which database is open.

## 4. Sign in and try the catalog

Return to **the same Terminal A you used in step 2**. If you opened a new terminal, follow [Session recovery](#session-recovery) first. The following block signs in as the disposable Development user through the API. It sets a temporary token for the console and keeps a header for the registration exercise. It replaces any token override in this terminal and leaves your saved Windows login unchanged. Do not print the token or headers.

Paste the block below together. Keep the entire `Invoke-RestMethod` command on one line, including `-ContentType` and `-Body`. Visual wrapping is fine.

```powershell
$env:Api__BaseUrl = 'http://127.0.0.1:52741/'
$base = $env:Api__BaseUrl
$demo = @{ email = 'bob@test.com'; password = 'Pa$$w0rd' } | ConvertTo-Json
$session = Invoke-RestMethod -Method Post -Uri "${base}api/account/login" -ContentType 'application/json' -Body $demo -ErrorAction Stop
$env:SMURFS_API_TOKEN = $session.token
$headers = @{ Authorization = "Bearer $env:SMURFS_API_TOKEN" }
dotnet $app listsmurfs --page 1 --page-size 5
```

Expect 8 seeded Smurfs on 2 pages, with 5 names on the first page. Try `dotnet $app listsmurfs --page 2 --page-size 5` for the other three.

**Optional write.** Run this once against the disposable server to create a Smurf. The list should now contain 9 entries. If the request times out, check the list before trying again.

```powershell
dotnet $app createsmurf --name "Tutorial Smurf"
dotnet $app listsmurfs
```

## 5. Preview the empty photo catalog

In Terminal A, load the saved source ID or create one on the first run. A source ID names the collection across scans. It is independent of the file hashes and the database IDs. Keep this ID if you move or rename the collection. Use another ID for a different collection.

```powershell
$idFile = Join-Path $lab 'source-id.txt'
if (-not (Test-Path -LiteralPath $source -PathType Container)) {
    throw 'Inbox not found. Follow Session recovery before continuing.'
}
if (Test-Path -LiteralPath $idFile -PathType Leaf) {
    $collection = [guid]((Get-Content -LiteralPath $idFile -Raw).Trim())
} else {
    $previous = Join-Path $lab 'repository.jsonl'
    if (Test-Path -LiteralPath $previous -PathType Leaf) {
        $summary = Get-Content -LiteralPath $previous -Tail 1 | ConvertFrom-Json
        $collection = [guid]$summary.repository.sourceId
        if (-not $collection -or $collection -eq [guid]::Empty) {
            throw 'No source ID in the previous report. Check the original collection ID.'
        }
    } else {
        $collection = [guid]::NewGuid()
    }
    $collection.ToString() | Set-Content -LiteralPath $idFile -ErrorAction Stop
}
$preview = @('inventory-photos', '--format', 'json', '--source', $source, '--recursive', '--repository', '--source-id', $collection.ToString())
$before = @(dotnet $app @preview | ForEach-Object { $_ | ConvertFrom-Json })
$before[-1].repository | Format-List
```

With an empty catalog, the preview should report `registeredAssets = 0`, `proposedAssets = 2` and `destinationCollisions = 1`. The local duplicate still exists even though the catalog is empty.

The `@preview` syntax passes the stored arguments to the console. For your own collection you may omit `--source-id` to skip provenance checks. With `--repository`, the console sends hashes and candidate relative destinations to the configured API. With `--source-id` it also sends matching source-relative paths and IDs. It never uploads image bytes.

## 6. Register one example through the API

Before trying managed import, this exercise uses PowerShell to call the [registration API](behavioral/http-api.md#register-a-managed-original) directly. **Only do this in the disposable database.** The example initializes a disposable repository and copies one verified file before registration.

Use the first offline row and the same source ID as in step 5. Generate a fresh operation ID once for this registration. Note the printed ID so you can check the result after reopening a terminal.

```powershell
$root = Join-Path $lab 'Repository'
[IO.Directory]::CreateDirectory($root) | Out-Null
$env:SMURFS_PHOTO_CONFIG_DIR = Join-Path $lab 'Profile'
if (Test-Path -LiteralPath (Join-Path $root '.smurfs-repository.json')) {
    dotnet $app configure-repository --root $root
} else {
    dotnet $app initialize-repository --root $root --name Tutorial
}
if ($LASTEXITCODE) { throw 'Check repository pairing before continuing.' }
$marker = Get-Content -Raw -LiteralPath (Join-Path $root '.smurfs-repository.json') | ConvertFrom-Json
$headers['X-Smurfs-Repository-Id'] = $marker.repositoryId
$first = $rows[0]
$folder = Join-Path $root 'Originals/UnknownYear'
[IO.Directory]::CreateDirectory($folder) | Out-Null
$target = Join-Path $folder 'Photo.gif'
if (-not (Test-Path -LiteralPath $target)) {
    [IO.File]::Copy((Join-Path $source $first.path), $target)
}
if ((Get-FileHash -LiteralPath $target).Hash -ne $first.sha256) { throw 'Checksum mismatch.' }
$operation = [guid]::NewGuid()
$operation
$body = @{
    operationId = $operation
    sourceId = $collection
    originalRelativePath = $first.path
    filePath = 'Originals/UnknownYear/Photo.gif'
    fileHash = $first.sha256
    fileSize = $first.sizeBytes
    fileType = 'GIF'
    title = 'Tutorial original'
} | ConvertTo-Json
$registrations = "${base}api/photoregistrations"
$receipt = Invoke-RestMethod -Method Post -Uri $registrations -Headers $headers -ContentType 'application/json' -Body $body -ErrorAction Stop
$receipt
```

The response contains the operation, photo, asset and source occurrence IDs. Retrieve the committed result without writing again.

```powershell
Invoke-RestMethod -Uri "$registrations/$operation" -Headers $headers
```

The four IDs should match. If the POST response is lost, check this URL before retrying. A 404 can mean the first request is still in progress. For an identical retry reuse the existing `$body` and operation ID. Rerunning the whole block generates a new operation ID. A changed payload under the old ID causes a conflict.

## 7. Compare the same files again

In Terminal A, run the exact preview from step 5 and inspect the new report. Keep the entire `Format-Table` command on one line. If you already loaded `$after` and only the table failed, rerun just the last two lines.

```powershell
$result = Join-Path $lab 'repository.jsonl'
dotnet $app @preview > $result
$LASTEXITCODE
$after = @(Get-Content -LiteralPath $result | ForEach-Object { $_ | ConvertFrom-Json })
$after[0..2] | Format-Table path, duplicateOf, suggestedDestination, @{n='status';e={$_.repository.status}}, @{n='recorded';e={$_.repository.sourceRecorded}} -AutoSize
$after[-1].repository
```

| File | Status | Source recorded? | Interpretation |
| --- | --- | --- | --- |
| `A\Photo.gif` | `registered` | True | The catalog knows the bytes and this source path. |
| `A\Renamed.gif` | `registered` | False | The same bytes already exist under another name. This source occurrence is new. |
| `B\Photo.gif` | `new` | Blank | These bytes are new. The occupied filename still requires a suffix. |

Expect **1 registered asset, 2 matching files, 1 proposed asset, 1 recorded source, 1 new source and 1 collision**. The preview has added no records. Repeat it to see the same counts. For a useful comparison, run `dotnet $app inventory-photos --source $source --recursive --repository` without the source ID. Matching assets remain visible but the source checks are blank.

### Import the collection into the disposable catalog

Keep the same Terminal A open. Check that the API and repository are the disposable pair from step 6. Use the same source ID from step 5. The console will reuse the verified file and copy the second distinct image.

```powershell
$base
$root
$collection
```

After checking the values, run the import twice and preview again. The first run checks available space for one additional GIF. The repeat should require zero additional image bytes. For a complete [import report](behavioral/api-console.md#import-reports), add `--format csv --output $report` with a fresh path outside both trees. Scripts that parse JSON Lines must specify `--format json`.

```powershell
dotnet $app import-photos --source $source --recursive --repository-root $root --source-id $collection
$LASTEXITCODE
dotnet $app import-photos --source $source --recursive --repository-root $root --source-id $collection
$LASTEXITCODE
dotnet $app @preview --repository-root $root
```

| Run | Copied | Registered | Already recorded | Failures |
| --- | ---: | ---: | ---: | ---: |
| First | 1 | 2 | 1 | 0 |
| Repeat | 0 | 0 | 3 | 0 |

Both exit codes should be 0. The first run records the renamed occurrence and registers the second distinct GIF. Both files now exist on disk. The final preview should show three verified, recorded occurrences for two assets. Keep the same collection ID on retries. See [managed photo import](behavioral/api-console.md#managed-photo-import) for metadata sent to the server and recovery after a failed request.

### Estimate space savings after import

Keep Terminal A open after importing all three sample files. Run this read-only assessment against the same source, catalog and repository.

```powershell
dotnet $app list-removable-photos --format json --source $source --recursive --source-id $collection --repository-root $root
$LASTEXITCODE
(Get-ChildItem -LiteralPath $source -File -Recurse | Measure-Object -Property Length -Sum).Sum
```

Review the directory records and the last JSON line. Expect `eligible = 3`, `eligibleDuplicates = 1` and `failures = 0`. The two identical images occupy separate source paths. Both contribute to `potentialSavingsBytes`, which should equal the sum printed by PowerShell. All three source files remain in place.

To see why provenance matters, make one extra copy **in this disposable inbox only** and repeat the assessment.

```powershell
Copy-Item -LiteralPath (Join-Path $source 'A\Photo.gif') -Destination (Join-Path $source 'Extra.gif') -ErrorAction Stop
dotnet $app list-removable-photos --format json --source $source --recursive --source-id $collection --repository-root $root
```

Expect `Extra.gif` to show `notImported`. Its bytes match a managed photo, but the catalog has no occurrence for that path. The estimate stays the same. The source root is now retained. Each fully examined child containing only eligible photos still qualifies separately. Leave the extra file for disposal with the lab. If you repeat earlier exercises, use a fresh lab to restore the three-file example.

### Inspect the imported records in the WebClient

Leave Terminal B running. Open [the tutorial WebClient](http://127.0.0.1:52741/) using the address from step 3. Sign in with the same demo account as step 4. The browser has its own session. If you run the React development server separately, point it at this disposable API instead of the default development database.

1. Open **Photos**, enter `Tutorial original` in **Title contains** and select **Search**. Open the matching path.
2. In **Managed original**, compare the asset ID with `$receipt.photoAssetId`. The current path should be `Originals/UnknownYear/Photo.gif`. Look for that path under `$root` in File Explorer. The expected folder should match.
3. In **Import provenance**, look for `A/Photo.gif` and `A/Renamed.gif` in the same source collection. The separator may differ. The first occurrence came from step 6 and has no extracted metadata. Expand the renamed occurrence to inspect the GIF metadata.
4. Choose **Back to Photos** and clear the title filter. Open the suffixed GIF. It has a different asset ID and one source occurrence from folder B.

The page shows [database records](behavioral/http-api.md#inspect-a-managed-photo). The next exercise checks the actual files.

### Check the local repository

After the import succeeds, leave the same disposable API running. In Terminal A, save the report alongside the inbox and repository. Writing the report inside the repository would add an unexpected file.

```powershell
$check = Join-Path $lab 'integrity.jsonl'
dotnet $app check-photos --repository-root $root --format json --output $check
$LASTEXITCODE
Get-Content -LiteralPath $check
```

Expect exit 0 and two `verified` files. The final row should have `registered = 2`, `verified = 2` and zero for all other counts. Three source occurrences share two originals.

To practice finding a discrepancy without disturbing the imported files, create a **separate disposable copy** of the repository. Add one duplicate to that copy and check it against the same API.

```powershell
$trial = Join-Path $lab ("IntegrityTrial-" + [guid]::NewGuid())
Copy-Item -LiteralPath $root -Destination $trial -Recurse
Copy-Item -LiteralPath (Join-Path $trial 'Originals/UnknownYear/Photo.gif') -Destination (Join-Path $trial 'Extra.gif')
dotnet $app check-photos --repository-root $trial
$LASTEXITCODE
```

Expect exit 0, two verified originals and one `duplicate` at `Extra.gif`. The console leaves the extra file in place. See [integrity results](behavioral/api-console.md#check-photo-repository-integrity) for the other statuses. Keep using `$root` for the real exercise.

### Simulate a missing original

Only in the disposable trial just created, move the registered copy outside the trial tree. Keep the duplicate. Never run this exercise on your working repository.

```powershell
if ((Split-Path $trial -Parent) -ne $lab -or (Split-Path $trial -Leaf) -notlike 'IntegrityTrial-*') { throw 'Expected a disposable trial.' }
$held = Join-Path $lab ("held-" + [guid]::NewGuid() + ".gif")
[IO.File]::Move((Join-Path $trial 'Originals/UnknownYear/Photo.gif'), $held)
dotnet $app check-photos --repository-root $trial
$LASTEXITCODE
```

Expect exit 1. The registered path no longer verifies. Keep the extra file even if its hash matches. Continue with the unchanged `$root`.

### Relocate the tutorial original

Use the disposable database and `$root` after completing the previous checks. The following exercise records a fictional capture month for the first GIF from step 6. The month establishes a year without assuming a day or time. Keep the same Terminal A open. If necessary, recover `$receipt` from the saved registration operation before continuing.

```powershell
$assetId = $receipt.photoAssetId
```

To try the [WebClient editor](behavioral/http-api.md#edit-capture-dates-in-the-webclient), open the same disposable API in your browser and sign in. In **Photos**, open the first imported GIF and choose **Edit photo**. Select **Month and year**, enter `1973-06`, leave **Approximate** unchecked and enter `June holiday album` under **Dating evidence**. Save changes and skip the next PowerShell block.

Alternatively, save the same correction from Terminal A.

```powershell
$photoUrl = "${base}api/photos/$($receipt.photoId)"
$photo = Invoke-RestMethod -Uri $photoUrl -Headers $headers -ErrorAction Stop
$edit = @{ expectedArchiveId = $photo.archiveId; filePath = $photo.filePath; title = $photo.title; fileHash = $photo.fileHash; fileSize = $photo.fileSize; fileType = $photo.fileType; captureDate = @{ precision = 'Month'; earliestDate = '1973-06-01'; latestDate = '1973-06-30' }; dateTakenEvidence = 'June holiday album' } | ConvertTo-Json -Depth 4
Invoke-RestMethod -Method Post -Uri "$photoUrl/versions" -Headers $headers -ContentType 'application/json' -Body $edit -ErrorAction Stop
```

After either method, preview relocation in Terminal A. Keep the asset filter for this exercise. Omitting it previews every pending asset. See [batch relocation and recovery](behavioral/api-console.md#resume-a-relocation-batch) before processing a collection.

```powershell
dotnet $app relocate-photos --asset-id $assetId --repository-root $root
```

The correction leaves the original in place. To inspect the two locations, run the following command using the same preview arguments from step 5.

```powershell
dotnet $app @preview --repository-root $root | ForEach-Object { $_ | ConvertFrom-Json } | Where-Object { $_.repository.photoAssetId -eq $assetId } | Select-Object path, suggestedDestination, @{n='expected';e={$_.repository.expectedFolder}}, @{n='pending';e={$_.repository.relocationPending}}
```

Look for `Originals/1973` and `True` beside the existing path. An estimate spanning 1972 through 1974 would leave the [expected folder](behavioral/api-console.md#confirmed-capture-year) at `Originals/UnknownYear`.

For the relocation preview expect `pending`, with the current path under `UnknownYear` and the proposed path `Originals/1973/Photo.gif`. Check the paths before applying.

```powershell
dotnet $app relocate-photos --asset-id $assetId --repository-root $root --apply
$LASTEXITCODE
dotnet $app relocate-photos --asset-id $assetId --repository-root $root
dotnet $app check-photos --repository-root $root
```

Expect `relocated`, exit 0 and then `current`. Refresh the tutorial original in the WebClient. The recorded path still shows `UnknownYear` and the current managed path now shows `1973`. The integrity check now warns about the retained copy under `UnknownYear` and exits 0 if all originals verify. Run `check-photos --show duplicates` to compare both paths. See [verified relocation](behavioral/api-console.md#relocate-a-photo-original) for recovery and review.

### Resume an interrupted import

If you cancel with Ctrl+C, lose the API connection or close the terminal, keep the files and database. Restore Terminal A using [session recovery](#session-recovery) if needed. Reconnect to the **same database**. For this tutorial, reselect the existing repository and check for a pending operation.

```powershell
$root = Join-Path $lab 'Repository'
$journal = Join-Path $root '.smurfs\import.json'
dotnet $app inspect-recovery --repository-root $root
dotnet $app inspect-recovery --repository-root $root --online
Test-Path -LiteralPath $journal
$collection
$base
```

A result of `False` is normal after a successful import or a stop between files. Check the original collection ID and API address before resuming. Check [recovery status](behavioral/api-console.md#inspect-recovery) and retain the original options. Only retry after resolving any conflicts.

```powershell
dotnet $app import-photos --source $source --recursive --repository-root $root --source-id $collection
$LASTEXITCODE
Test-Path -LiteralPath $journal
```

Expect exit 0 and `False` after success. A pending occurrence appears as `recovered`. Other completed occurrences appear as `alreadyRecorded`. Leave the journal in place if recovery stops. See [recovery checks](behavioral/api-console.md#recover-an-interrupted-import) before changing files or settings.

## 8. Finish the exercise

Finish or reconcile any pending import before cleanup. Stop the test API in Terminal B with Ctrl+C. Use `$db` there and `$lab` in Terminal A to locate the disposable database and the folder containing the GIFs, reports and source ID. After checking those paths, you can remove the test files in File Explorer. Close the two dedicated terminals to discard the session variables. This exercise did not save a login, so no logout is needed.

## Session recovery

PowerShell variables belong to one terminal. Closing it clears those variables. Your files and SQLite database can still be on disk. **Do not rerun the lines that generate a new lab folder or database when resuming.**

| What happened? | Where to resume |
| --- | --- |
| `dotnet` looks for `dotnet-listsmurfs` | Restore `$app` in Terminal A. If the rest of the session is intact, retry the list command. |
| `Set-Content` cannot find the path to `source-id.txt` | Find the original folder below, then rerun step 5. Creating an empty folder at the wrong path will leave you without the sample files. |
| Terminal A closed but the API is still running | Leave Terminal B alone. Restore Terminal A and sign in again. |
| Terminal B closed or the computer restarted | Restart the original database in Terminal B, then sign in again in Terminal A. |

### Restore Terminal A

Open Developer PowerShell in the folder containing `Smurfs.sln`. Restore the console path and check it without contacting the API. If the DLL is missing, build it as in [step 1](#1-build-the-console).

```powershell
$app = (Resolve-Path 'src/Smurfs.UI.Console.API/bin/Debug/net10.0/Smurfs.UI.Console.API.dll' -ErrorAction Stop).Path
dotnet $app --help
```

Find the original exercise folder. A completed step 2 has an `Inbox` directory and an `offline.jsonl` report. The ID file only appears after step 5 saves it.

```powershell
Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Directory -Filter 'smurfs-preview-*' |
    Select-Object FullName, LastWriteTime,
        @{n='Inbox';e={Test-Path -LiteralPath (Join-Path $_.FullName 'Inbox') -PathType Container}},
        @{n='Report';e={Test-Path -LiteralPath (Join-Path $_.FullName 'offline.jsonl') -PathType Leaf}},
        @{n='SavedID';e={Test-Path -LiteralPath (Join-Path $_.FullName 'source-id.txt') -PathType Leaf}} |
    Format-List
```

If several folders match, use the path you recorded in step 2 or check the timestamps and contents. Paste the chosen **FullName** at the prompt without quotes.

```powershell
$lab = Read-Host 'Full path to your existing smurfs-preview folder'
$source = Join-Path $lab 'Inbox'
$report = Join-Path $lab 'offline.jsonl'
Test-Path -LiteralPath $source -PathType Container
Test-Path -LiteralPath $report -PathType Leaf
```

Expect **True twice**. If only the report is missing, repeat the scan block in [step 2](#2-try-an-offline-inventory) using the existing Inbox. If the Inbox is missing, check your choice of folder. If the temporary files were removed, start a fresh exercise.

```powershell
$rows = @(Get-Content -LiteralPath $report -ErrorAction Stop | ForEach-Object { $_ | ConvertFrom-Json })
$rows.Count
$rows[0].path
$rows[-1].files
```

For the Windows exercise, expect **4**, `A\Photo.gif` and **3**. The fourth row is the summary. If you only lost the lab path and are still signed in, go straight to [step 5](#5-preview-the-empty-photo-catalog).

### Restart Terminal B only if needed

If the original API is still listening, skip this part. Otherwise open a second terminal at the repository root. Find the **existing** disposable database from step 3.

```powershell
Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -File -Filter 'smurfs-*.db' |
    Format-List FullName, LastWriteTime
```

Match the path to the one printed in step 3. Only open a database you recognize as your tutorial database. Startup applies migrations. If you cannot identify it, start a separate exercise instead of guessing.

```powershell
$db = Read-Host 'Full path to your existing tutorial .db file'
if (Test-Path -LiteralPath $db -PathType Leaf) {
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    dotnet run --no-build --no-launch-profile --project src/Smurfs.API -- --urls http://127.0.0.1:52741 --Database:Provider Sqlite --ConnectionStrings:Sqlite "Data Source=$db;Mode=ReadWrite" --Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Connection Debug
} else {
    Write-Error 'Database not found. Check the original path.'
}
```

`Mode=ReadWrite` prevents SQLite from creating a blank database if the file disappears. If you chose a different port, use it here and in step 4. Repeat the [port and database checks](#verify-the-port-and-database-before-signing-in) before signing in.

### Reconnect and resume

1. In Terminal A, repeat only the sign-in and list block in [step 4](#4-sign-in-and-try-the-catalog). This restores the token and request headers. Skip the optional create command.
2. Run [step 5](#5-preview-the-empty-photo-catalog) to reload the saved collection ID and rebuild `$preview`. If saving the ID failed on your first attempt, the block creates one. If the ID file is missing, the block checks the previous `repository.jsonl` report for the ID. If you already registered the sample and both files are missing, locate your original GUID before running step 5. A new ID represents a different collection.
3. If you never submitted a registration, continue with [step 6](#6-register-one-example-through-the-api). If it succeeded, go straight to [step 7](#7-compare-the-same-files-again). The catalog will already contain one managed original.

If step 6 already completed, restore the disposable profile in Terminal A before continuing with local checks.

```powershell
$root = Join-Path $lab 'Repository'
$env:SMURFS_PHOTO_CONFIG_DIR = Join-Path $lab 'Profile'
dotnet $app configure-repository --root $root
if ($LASTEXITCODE) { throw 'Check the API and repository before continuing.' }
```

If you lost the response to a registration, check the operation ID you saved in step 6 before submitting anything else.

```powershell
$operation = [guid](Read-Host 'Original registration operation ID')
$registrations = "${base}api/photoregistrations"
Invoke-RestMethod -Uri "$registrations/$operation" -Headers $headers
```

A receipt confirms the commit. If the ID is unavailable, inspect the preview and reconcile the existing records before attempting another registration. A new operation ID cannot recover an earlier receipt.

## Use your own environment

For everyday use, start the API with the intended database configuration. The normal local launch command is `dotnet run --project src/Smurfs.API --launch-profile https`. Check the configured database first. Startup migrates it. The default client URL is `https://localhost:7231/`.

In a new terminal, set `$app` as in step 1. For a different endpoint set `$env:Api__BaseUrl` to the server root, including the trailing slash and excluding `api/`. Use an existing account and enter the password at the hidden prompt.

```powershell
dotnet $app login
dotnet $app listsmurfs --page 1 --page-size 5
dotnet $app inventory-photos --source "D:\Images" --repository
dotnet $app logout
```

Login persists across processes. Windows uses Credential Manager. On Linux the saved token is in a user-only file. Logout removes the local entry for the current endpoint. It does not revoke the server token. A nonblank `SMURFS_API_TOKEN` overrides saved credentials even after logout. See [saved login and script authentication](behavioral/api-console.md#saved-login-and-script-authentication) and [Linux usage](behavioral/api-console.md#linux-usage).

For a later session, recover a saved collection ID from the file you kept outside the scanned tree. Substitute your actual paths.

```powershell
$collection = [guid]((Get-Content -LiteralPath 'D:\PhotoReports\source-id.txt' -Raw).Trim())
dotnet $app inventory-photos --source "D:\Images" --repository --source-id $collection
```

## Read the results

For `inventory-photos`, choose `--format json` to use these fields. The final JSON line contains totals and a completion flag. Earlier records describe files or additional errors. Only accept an export when `completed` is true and the command exits 0. `duplicateOf` compares files within this scan. `repository.status` compares them with managed assets. `sourceRecorded` answers whether this collection and path have already supplied that asset. Blank means the check was skipped.

| Field or status | How to interpret it |
| --- | --- |
| `repository.expectedFolder` | Folder derived from the accepted catalog date and descriptive folder. Compare it with the current location using `repository.relocationPending`. |
| `metadata.status` | `read` or `partial` can produce a suggested path. Inspect incomplete metadata before accepting the year. |
| `registered` | Digest and size match. Verify the actual managed file before relying on it. |
| `new` | A destination is proposed. No file or registration is created. |
| `unrecognized` | There is no matching asset and insufficient metadata for a proposed destination. |
| `notChecked` | The scanner could not obtain a digest. Check the error stream. |
| `sizeMismatch` | The digest matches but sizes disagree. Investigate before importing. No destination is suggested. |
| `destinationCollision` | Another original occupies the candidate name in the catalog or this scan. A longer suffix may be needed. |

`uniqueFiles` counts distinct local digests. `duplicateGroups` counts repeated digests. `duplicateFiles` and `duplicateBytes` count occurrences beyond the first. `registeredAssets` and `proposedAssets` count distinct originals. `registeredFiles` counts matching local files. `recordedSources` and `newSources` count checked occurrences of known assets only. See [offline output](behavioral/api-console.md#offline-photo-inventory) and [repository output](behavioral/api-console.md#repository-inventory) for the full field descriptions.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| HTTP 415 followed by `-ContentType` being unrecognized | PowerShell sent the request before reading the JSON parameters. For login, paste the complete block from [step 4](#4-sign-in-and-try-the-catalog) again. For registration, check the operation ID before retrying with the existing `$body`. |
| Exit code 4 | Preserve the import journal and verify the original selection, catalog and files before retrying. |
| Exit code 3 | The operator cancelled. Restart an inventory or repeat the original import command. |
| Exit code 2 | Run the verb with `--help`. Check quoting and `inspect-configuration`. In an explicit folder preview, `--source-id` requires `--repository`. |
| Exit code 1 with a report | Read the diagnostics and the summary's `failures` and `sizeMismatches`. Some source files may have been inaccessible. |
| Exit code 1 with no report | Check the API address, availability, login and token. A failed catalog request suppresses the incomplete plan. |
| Connection refused or certificate failure | Repeat the [port and database checks](#verify-the-port-and-database-before-signing-in) and compare the listening URL with `Api__BaseUrl`. For HTTPS, use a trusted development certificate. |
| 401 after restarting the Development API | Sign in again. A new temporary signing key can invalidate earlier tokens. Check whether an environment token overrides your saved login. |
| No matches after registration | Check the API address and database. A new Terminal B setup creates a fresh database. Legacy registrations with only a path or hash are outside managed asset lookup. |
| The scan appears slow | Every readable file is hashed. Repository mode buffers rows until the API checks complete. Start with a small local folder. |

The authenticated preview checks registered destinations. Configure a local root to check for missing or changed originals. Use `import-photos` for paired storage. For the planned workflow see [photo management decisions](decisions/0003-photo-management.md).
