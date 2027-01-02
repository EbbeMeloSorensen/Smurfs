# API console workflows

Start with the [API Console user guide](../api-console-guide.md) for a hands-on session with sample files and an isolated API.

`Smurfs.UI.Console.API` realizes [UC-007 authentication](../requirements/use-cases.md#uc-007-authenticate-api-access), [UC-002 creation](../requirements/use-cases.md#uc-002-create-a-smurf), and [UC-003 listing](../requirements/use-cases.md#uc-003-list-smurfs). Like the direct-persistence console, it executes one command and exits. Login is retained between separate processes, rather than by a menu. Catalog commands never request credentials or other input. The server owns Identity, validation, and persistence.

## Repository pairing

Sign in first. Run `initialize-repository --root PATH [--name NAME]` once for an existing empty local directory and an unpaired catalog with no managed assets. Use `configure-repository --root PATH` after moving the whole directory or changing workstation. The console verifies the GUID with the API before saving the profile. `inspect-configuration` reads local state only and labels the ID unchecked.

Keep the version 1 `.smurfs-repository.json` with the originals. It contains repositoryId, name and createdAt in UTC alongside formatVersion. A missing or malformed marker requires investigation. Never copy a marker alone to bind unrelated files. A complete clone carries the same identity, so use only one writable copy.

For an unmarked legacy repository and unpaired database, run `check-photos --legacy --repository-root PATH`. Resolve missing, changed, duplicate or unregistered files. Then run `configure-repository --root PATH --adopt`. Adoption rechecks every original and requires a nonempty manifest. It preserves paths and source IDs.

Setup records the intended association in `.smurfs-pairing.json` before contacting the registration endpoint. If interrupted, repeat the same command against the same directory and endpoint. If the marker was completed but the profile was not saved, use configure-repository. Preserve conflicting files and investigate before continuing. A root override still requires agreement. Absolute folder inventory can run offline.

![Repository setup](../_generated/diagrams/behavioral/diagrams/api-console-pairing.svg)

[Diagram source](diagrams/api-console-pairing.puml)

## Named photo sources

Run `inspect-configuration` offline to see the API and repository origins, configuration directory, saved root, source IDs, folders and default. It shows saved-login and token-override presence without revealing credentials. Add `--online` to authenticate, compare repository identity and check each source against the catalog. Review pending work before changing settings.

| Command | Effect |
| --- | --- |
| `add-source --name Inbox --folder PATH` | Bind an existing absolute local folder. Supply `--source-id GUID` to name an older collection. The initial binding becomes the default. |
| `update-source --name Inbox --folder PATH` | Rebind a moved folder locally without moving originals. |
| `update-source --name Inbox --new-name Family` | Rename the catalog collection, or reconnect a stale binding if the same ID already has that name. Combine with `--folder` when needed. |
| `set-default-source --name Family` | Select a local default. Use `--clear` instead to require explicit selection. |
| `remove-source --name Family` | Forget only the local binding. Removing the default leaves no default. |
| `reset-configuration` | Forget this endpoint's saved root, bindings and default. Login, overrides, other profiles, original files and catalog history remain intact. |

Add and update require login and a verified repository. Default selection, removal and reset work offline. The console guards removal, rebinding and reset when it detects pending work. Resolve an interrupted import with its original settings first. Sign out separately with `logout`.

Source trees must be disjoint from one another and the repository. Siblings such as Images and ImagesBackup are valid. Existing overlaps appear in inspection and block affected imports and cleanup assessments. Correct them by moving a binding to a separate folder or removing a redundant binding. No override is available. Folder mode requires absolute paths. Unknown names never fall back to relative folders.

`inventory-photos` and `import-photos` use the default or accept `--source NAME`. Both check the name and ID with the authenticated catalog. Named inventory includes repository and provenance checks automatically. If the database changed, check the API URL and restore the correct catalog before retrying. An explicit folder still supports offline inventory and the explicit ID workflow below.

The console stores paths, names and IDs per API URL under `%LOCALAPPDATA%\Smurfs\Photos` on Windows. Set `SMURFS_PHOTO_CONFIG_DIR` to isolate a practice session. Credentials are stored separately. Format 9 includes source names and IDs but omits these machine settings. See [photo catalog recovery](http-api.md#photo-catalog-recovery). Keep a record of source names and IDs for restoring bindings on another catalog.

![Configure a source](../_generated/diagrams/behavioral/diagrams/api-console-photo-sources.svg)

[Diagram source](diagrams/api-console-photo-sources.puml)

## Placement policy

The shared policy supports an optional four-digit year, one descriptive folder and an independent dating explanation. Use `--year YYYY`, `--subfolder NAME` and `--date-evidence TEXT` independently on `inventory-photos` and `import-photos`. Repeat the options explicitly during import. Without a descriptive folder, new files go directly into the year folder. Selecting a source directory never sets the destination folder.

| Input for a new original | Accepted capture information |
| --- | --- |
| No year | Keep usable original evidence. An explanation can stand alone. |
| Matching year | Keep finer calendar or timestamp precision and applicable offset. |
| Missing or invalid original date with supplied year | Accept year precision only. Record the supplied year and identify invalid original text. |
| Conflicting embedded year | Warn and accept the supplied year alone. Record the original value and append any explanation. |

The policy retains raw metadata separately. A registered original keeps its accepted date, evidence, descriptive folder and current physical path. Differences in the incoming year or folder are reported separately. Collision suffixes apply to filenames within the chosen folder.

## Source selection

`inventory-photos`, `import-photos` and `list-removable-photos` use the same selection. Choose the default, a named source or an absolute folder with its required options. Only files directly inside the selected directory are included by default. Add `--recursive` to include descendants. Use `--directory "1973/Holiday in Italy"` to start within the source. Both slash styles work. Omit the option for the source root. Absolute child paths, empty components, dot segments, parent traversal and linked escapes are rejected.

The selected directory limits which files are examined. It does not choose a destination. For a selected child, `1973/Holiday in Italy/Beach.jpg` remains the occurrence path relative to the collection root. A recursive scan from the parent recognizes the same occurrence. Cleanup eligibility applies only to examined files. Unexamined child directories have no clearance. Repository integrity checks always examine the whole repository.

## Offline photo inventory

The [inventory use case](../structural/index.md#offline-photo-inventory) implements the offline portion of [UC-044](../requirements/use-cases.md#uc-044-inventory-a-photo-collection) and enumerates the selected local files. Run it from the repository root without starting the API or signing in.

```powershell
dotnet run --project src/Smurfs.UI.Console.API -- inventory-photos --source "D:\Images"
```

Use `-s` or `--source` to select an existing folder. The command opens files for reading and detects formats from their contents with MetadataExtractor. It lists sidecars and unknown formats too. It streams the entire contents of each readable file for SHA-256. It never copies, renames or registers files. Reading a cloud placeholder may trigger a download by the local sync client. Save redirected output outside the scanned tree. Treat reports as private because they can include GPS coordinates and filenames.

### Inventory reports

The default text preview shows the selected folder, recursion, checks performed, scanned and skipped directories, up to 12 findings and totals. `--show all` prints each file. Use `--show conflicts`, `--show duplicates` or `--show errors` for a focused review. Import and the other photo commands retain their existing report formats. Filters affect text details only.

```powershell
dotnet $app inventory-photos --source Inbox --directory "1973\Holiday in Italy" --year 1973 --subfolder "Holiday in Italy" --date-evidence "Album page 4" --show conflicts
dotnet $app inventory-photos --source Inbox --format csv --output "D:\Reports\inbox.csv"
dotnet $app inventory-photos --source Inbox --format json --output "D:\Reports\inbox.jsonl"
```

**Protect the report.** Use a new filename in an existing local directory outside the source and managed repository. The command stages output in that directory and publishes the file after the summary. Existing reports are never replaced. Avoid shell redirection into either tree. Reports can include names, location coordinates, absolute source paths and dating notes. Keep them private.

**Excel.** Choose `--format csv` and open the UTF-8 file using a comma delimiter. Fields containing quotes and commas are quoted. Text beginning with a spreadsheet formula marker receives an apostrophe. Prefer JSON Lines for exact strings. Both exports include every file, regardless of `--show`. Filter `recordType` for `file`, `error` (additional diagnostics) or `summary`. Nested CSV columns use dotted names. Calendar bounds are JSON inside a cell.

**Interpretation.** Compare `metadata.originalDateText` and `metadata.captureYear` with `suppliedYear` and `accepted`. Review `embeddedYearConflict`, `catalogYearConflict` and `catalogFolderConflict` separately. A conflicting source date is a warning. A catalog match retains its registered path and accepted evidence. When active ownership is unavailable, the accepted placement remains unknown. Review `action`, `registeredPath`, `expectedFolder`, `suggestedDestination` and `message`. The proposal reflects scan time only. Preview settings are not saved as import defaults.

**Counts.** `recognized` includes readable and partial images. `metadataProblems` can overlap that count. `proposedAssets` and `additionalBytes` count proposed distinct originals once. Unchecked comparisons are identified by `catalogChecked`, `physicalChecked` and `provenanceChecked`. Only use `repository.recordedSources` and `newOccurrences` when provenance was checked. The latter includes proposed originals. `repository.newSources` counts new occurrences of registered assets only. `missing` and `changed` count affected occurrences when comparing registered originals on disk.

**Automation.** Scan progress every 100 files, comparison progress on large selections and diagnostics go to standard error. Require a final summary with `completed=true` and exit 0. Exit 1 indicates an operational or integrity failure, 2 invalid usage and 3 operator cancellation. Restart a cancelled inventory from the beginning. A running hash may finish first. Import also returns 4 for corrupt or incompatible recovery state. Preserve the journal and reconcile the original selection before retrying.

With `--format json`, standard output contains one JSON object per line, followed by a summary unless `--output` selects a file. Paths are relative to the source with native separators. With recursion enabled, each folder lists its files first, followed by its subfolders depth-first. Both use ordinal name order. Selected fields for a single file on Windows follow.

```json
{"path":"2024\\IMG_1234.jpg","fileName":"IMG_1234.jpg","sizeBytes":3145728,"metadata":{"status":"read","format":"JPEG","width":2048,"height":1536,"cameraMake":"Sample","cameraModel":"Example","orientation":1,"dateTaken":"2024-07-18T14:23:05","originalDateText":"2024:07:18 14:23:05","captureYear":2024,"utcOffset":"+02:00","dateDigitized":null,"latitude":null,"longitude":null,"altitude":null},"sha256":"a7f3b812c904bf5ad09a76a9bf26ca20c70f03d876de5297eaa2043aef12fbbd","duplicateOf":null,"suggestedDestination":"Photos/2024/IMG_1234.jpg"}
{"files":1,"totalBytes":3145728,"failures":0,"uniqueFiles":1,"duplicateGroups":0,"duplicateFiles":0,"duplicateBytes":0}
```

**Duplicate detection.** The full lowercase `sha256` groups exact content within this run, including sidecars and files with malformed metadata. Later occurrences reference the first source-relative path in `duplicateOf` and share its proposed destination. A failed file read or detected size change leaves the hash and suggestion null. Scan a stable tree because a live scan cannot guarantee a consistent snapshot.

**Summary.** `uniqueFiles` counts distinct successful hashes. `duplicateGroups` counts hashes seen at least twice. `duplicateFiles` and `duplicateBytes` count only occurrences after the first. Three identical 10-byte files contribute one unique file, one group, two extra files and 20 duplicate bytes. No files are removed.

**Path preview.** For `read` and `partial` images, `suggestedDestination` uses forward slashes and starts with `Photos/`, followed by the candidate capture year or `UnknownYear`. The first image retains its filename. For different bytes at the same case-insensitive path, append an underscore and eight checksum characters before the extension. Extend by four characters on further conflicts, then use a numeric suffix if necessary. Unrecognized or unreadable files receive no suggestion. Without repository options or configuration, the preview assumes an empty destination. It neither probes a managed repository nor checks existing API registrations. Import must recheck actual destinations and accepted dates.

Dimensions describe stored pixels before applying EXIF orientation. GPS uses signed decimal degrees and altitude in metres. EXIF capture and digitization timestamps remain local with the original capture offset separate. A [partial original date](#confirmed-capture-year) can supply a confirmed year while `dateTaken` remains null. Neither the digitization date, folder nor file timestamp substitutes for capture evidence. The report does not determine final placement.

| Metadata status | Meaning |
| --- | --- |
| `read` | Metadata read. Missing fields are null. This does not verify the pixel data. |
| `partial` | The reader reported metadata issues or the original date could not be fully parsed. Review the available values. |
| `unsupported` | Unrecognized or excluded file type. |
| `unreadable` | The file opened but the metadata read failed. |
| `readError` | Opening or accessing the file failed. |

A complete scan exits 0, including an empty folder. Missing tags, partial results and unsupported formats are nonfatal. Unreadable inputs, filesystem errors and skipped links or junctions produce diagnostics on standard error and exit 1. Files with known sizes remain in the totals even when metadata reading fails. Invalid syntax exits 2. Online setup below applies only to API operations.

![Offline photo inventory](../_generated/diagrams/behavioral/diagrams/api-console-inventory.svg)

[Diagram source](diagrams/api-console-inventory.puml) and [AT-014](../testing/acceptance.md#at-014-inventory-without-writes).

## Confirmed capture year

A photo belongs in `Photos/YYYY` when its earliest and latest possible local capture dates fall in the same year. Otherwise its expected folder is `Photos/UnknownYear`. A precise timestamp uses the camera's local year even if conversion to UTC would cross New Year.

| Accepted date | Expected folder |
| --- | --- |
| 1965, July 1965 or 14 July 1965 | `Photos/1965` |
| An estimate bounded by 1 July and 31 July 1965 | `Photos/1965` |
| 31 December 1965 through 1 January 1966 | `Photos/UnknownYear` |
| Circa 1965 with no bounds, before 1966 or unknown | `Photos/UnknownYear` |

**New files.** Inventory, local copy and managed import use the original EXIF capture field. A valid year, month or day with missing finer components appears as `metadata.captureDate` with inclusive bounds. Spaces and zero month or day components can represent missing information. Invalid dates such as 29 February 1975 supply no year. The original text remains available. A missing clock stays unknown. Digitization time, directory names and file timestamps never establish the capture year.

Managed import preserves calendar-only information and the EXIF text on the first version. A complete timestamp still uses `dateTaken`. Raw source metadata remains separate. Previously imported versions are unchanged. Use a [date correction](http-api.md#correct-the-interpretation) to revise an earlier import.

**Registered files.** `metadata.captureYear` describes the source. When exactly one active photo owns a registered original, `repository.expectedFolder` describes the accepted year and desired folder and `repository.relocationPending` indicates a folder difference. Both fields are null when no unique comparison is available. The preview keeps the existing verified location in `suggestedDestination`. Re-import preserves the catalog interpretation and current location even when EXIF disagrees.

Preview [verified relocation](#relocate-a-photo-original) after a correction. Only an explicit `--apply` can switch locations. The server rechecks the active archive ID and permitted year. An applied move retires the previous verified file after confirming registration.

## Repository inventory

Use `--repository` to compare a scan with the signed-in API's [managed photo catalog](http-api.md#look-up-managed-photo-assets). An explicit absolute folder stays offline unless you add this flag. A named or default collection automatically compares against the authenticated catalog. Both modes are read-only.

```powershell
dotnet run --project src/Smurfs.UI.Console.API -- inventory-photos --source "D:\Images" --repository
```

To distinguish a new source occurrence from an earlier import, append `--source-id` with the stable GUID for this collection. The following example uses an illustrative ID. Reuse the same collection ID across scans.

```powershell
dotnet run --project src/Smurfs.UI.Console.API -- inventory-photos --source "D:\Images" --repository --source-id 11223344-5566-7788-9900-aabbccddeeff
```

The client uses the saved login or `SMURFS_API_TOKEN`. It sends distinct SHA-256 digests in batches of up to 500, then checks candidate relative destinations. Providing a source ID also sends the source-relative path and asset ID for each matching file. No image bytes, absolute source root, camera metadata or GPS fields are uploaded. Treat digests and filenames as private.

Each JSON line retains the offline fields. `duplicateOf` always refers to the first local match. The additional `repository` object reports the comparison.

| Status | Meaning |
| --- | --- |
| `registered` | Matching digest and size. Use the existing asset ID and registered path, even for renamed files. |
| `new` | An eligible image with no catalog match. Local copies share one proposed destination. |
| `sizeMismatch` | The digest matches but sizes disagree. Reconcile before import. No path is suggested. |
| `unrecognized` | No catalog match and insufficient image metadata for placement. |
| `notChecked` | No digest was available. |

`sourceRecorded` is true or false for checked occurrences and null otherwise. A new source for a registered original does not require another copy. `destinationCollision` indicates a checksum suffix was needed because of a registered or locally reserved path.

The final `repository` totals distinguish distinct matched originals (`registeredAssets`) from their local occurrences (`registeredFiles`). `proposedAssets` and `destinationCollisions` count distinct new originals. `recordedSources` and `newSources` count only checked occurrences of known assets. Size mismatches also count as failures.

The command buffers scan records in memory until all catalog reads succeed. A failed request exits 1 without emitting a partial plan. Local read failures and size mismatches produce a report and exit 1. An empty source ID or a source ID without `--repository` exits 2. A successful preview exits 0. No destination is reserved on the server. Recheck the catalog and physical files before copying. The API cannot verify local originals.

![Repository inventory](../_generated/diagrams/behavioral/diagrams/api-console-repository-inventory.svg)

[Diagram source](diagrams/api-console-repository-inventory.puml)

## Local photo repository

Use an existing absolute local directory outside the source tree. The console reads the first configured value from `--repository-root`, the `PhotoRepository__Root` environment variable, the saved repository root for the selected API, or `PhotoRepository:Root` in `appsettings.json` beside the console executable. For example, add `"PhotoRepository": { "Root": "D:/Photos" }` at the top level. Offline preview can use the saved root.

```powershell
dotnet run --project src/Smurfs.UI.Console.API -- inventory-photos --source "D:\Inbox" --repository-root "D:\Photos"
```

The root alone works offline. Add `--repository` for authenticated catalog checks. Source and repository must be separate in both directions. The console rejects links and junctions in the configured paths and destination components, unsafe filenames and unexpected layouts. It accepts `Photos/<year or UnknownYear>/<filename>` and `Photos/<year or UnknownYear>/<one descriptive folder>/<filename>`. A year correction preserves the descriptive folder. Occupied filenames trigger the same checksum suffix rules as scan collisions, even when the file is absent from the catalog.

| Entry field `localStatus` | Meaning |
| --- | --- |
| `available` | The proposed name was free during preview. |
| `verified` | A registered original matched the expected size and SHA-256. |
| `missing` or `mismatch` | The registered file was absent or its contents differed. Investigate before importing. |

Entries without a physical check omit this field. Missing or mismatched originals lose their suggestion and count as failures per occurrence, with exit code 1. Unsafe paths or failed filesystem access can stop the preview before output. The preview creates no folders, reserves no filenames and does not test write permissions. Managed import revalidates before copying.

## Managed photo import

**This command writes to disk and the signed-in catalog.** Select the API that owns the repository. Use a separate, existing [local root](#local-photo-repository) and a persistent GUID per inbox or source collection. Preview is recommended and optional. Keep both trees stable while importing.

```powershell
dotnet $app inventory-photos --source $source --repository-root $root --repository --source-id $collection
dotnet $app import-photos --source $source --repository-root $root --source-id $collection
```

The importer scans again and checks the authenticated catalog for matching digests, occupied paths and recorded occurrences. Any scan failure or missing or mismatched registered original stops the plan before copying. The importer can reuse verified files at eligible candidate paths, including files left by an interrupted import. A preview treats those unregistered paths as occupied, so its suggestions can differ.

New originals use verified staging and publication without overwrite. Before registering each eligible occurrence the importer checks the destination and source against the scan. Duplicate bytes share one original. Each distinct source path can contribute provenance to the same asset. Unsupported sidecars are skipped. The [atomic registration endpoint](http-api.md#register-a-managed-original) receives relative paths, the source ID, hash, size, format and extracted metadata, which can include GPS coordinates, camera details and timestamps. Image bytes and the absolute repository root stay local.

**Capacity check.** Under the writer lock the importer totals the logical sizes of missing originals once per distinct digest. Registered originals and verified reusable candidates require no new image bytes. Insufficient available space stops the run before publication. Unknown capacity produces a warning and the import continues. The estimate excludes filesystem allocation overhead, reports and journals. Free space can change during the run. Keep independent backups and use [recovery inspection](#inspect-recovery) after a failure.

**Retry after interruption.** Keep the same collection ID, source paths, bytes, repository and API. The operation ID is derived from the collection ID, normalized relative source path, digest and selected destination. The importer looks up the receipt before posting and again after an uncertain response. A recovered receipt must match the current asset and occurrence. If the result remains unresolved, the command stops and reports the operation ID. Keep the verified file and rerun after correcting the problem. Earlier registrations remain committed. Local publication and the API transaction are separate. A changed layout or a different catalog requires manual review.

![Managed photo import](../_generated/diagrams/behavioral/diagrams/api-console-import-photos.svg)

[Diagram source](diagrams/api-console-import-photos.puml)

### Import reports

The default text summary includes the selection, directories examined and omitted, file counts, estimated and available bytes, publication and registration outcomes and up to ten exceptional file details. Use `--show all`, `conflicts`, `duplicates` or `errors` for text detail. These filters never limit an export. Progress and diagnostics go to standard error.

```powershell
dotnet $app import-photos --source FamilyArchive --directory '1973/Holiday in Italy' --year 1973 --subfolder 'Holiday in Italy' --date-evidence 'Album label' --format csv --output 'D:/Reports/Italy.csv'
```

This example writes to the paired repository and catalog. Choose an existing report directory outside both trees and a fresh filename. Treat paths and evidence as private. Use `--format json` for JSON Lines. Both formats include file outcomes with accepted dates, evidence and conflict flags, error records when applicable and a final summary. `copy-photos` has been retired. Review scripts before switching to authenticated import.

- `copied` counts newly published originals. `reused` counts successful occurrences using an existing verified file, including duplicates in this run.
- `registered` counts confirmed registrations, including the `recovered` subset. `newProvenance` counts confirmations absent from the initial catalog scan. A recovered receipt already present in the scan adds no new provenance. `alreadyRecorded` counts paths needing no registration.
- `newPhotos` counts distinct newly registered originals relative to the scan. `overrides` counts these photos where a supplied year conflicted with embedded evidence. A known asset keeps its accepted date, evidence and folder.
- Require exit 0 and `completed=true` for success. Check `pending` for an outstanding item checkpoint. A batch can also stop between files. Inspect recovery before retrying. Exit 1 indicates an operational failure, 2 invalid usage, 3 cancellation and 4 blocked recovery. Setup failures or cancellation can leave no final report. A report failure cannot undo confirmed imports.

## Inspect recovery

Run `inspect-recovery` before retrying an interrupted operation. The local check needs no login or running API. It reads the repository marker, writer state, batch and pending registration or relocation. For relocation it displays both physical paths and recommends a preview using the original filters. Online verification reads the registered placement without switching it. When enough information is available it verifies the source and destination against the saved size and SHA-256. It never acquires the writer lease or confirms a pending item.

```powershell
dotnet $app inspect-recovery --repository-root $root
dotnet $app inspect-recovery --repository-root $root --online
```

Omit `--repository-root` to use the configured root. The online check uses the current API and credentials. It verifies pairing, checks the original collection where available and reconciles the receipt with the catalog asset, occurrence and placement through read requests. No image bytes leave the machine.

| Finding | Next action |
| --- | --- |
| Clear | No unfinished checkpoint was found. Restart interrupted read-only scans from the beginning. |
| Active writer | Treat the result as provisional. Wait for the writer to finish and inspect again. |
| Resumable | Review the displayed API, paths, collection and options. Repeat the quoted PowerShell command after confirming the original selection. Replace the executable prefix with `dotnet $app` when using a DLL. |
| Unconfirmed | Offline inspection cannot establish a server commit. An online lookup with no receipt also leaves the checkpoint in place. Retry the original import to reconcile. |
| Committed | The receipt, asset and occurrence agree. Repeat the original import to complete local reconciliation. |
| Blocked or corrupt | Preserve all evidence. Reconcile the original scope or restore verified bytes before trying again. Do not remove the journal to force a retry. |

Exit 0 includes active, resumable and confirmed work. A requested online check that cannot authenticate or connect returns 1 and leaves local findings visible. Invalid usage returns 2. A known conflict or corrupt record takes precedence and returns 4. A legacy checkpoint lacking the original options supplies no retry command.

![Read-only recovery inspection](../_generated/diagrams/behavioral/diagrams/api-console-inspect-recovery.svg)

[Diagram source](diagrams/api-console-inspect-recovery.puml)

## Recover an interrupted import

Run the same `import-photos` command again, including the original `--directory`, `--recursive`, `--year`, `--subfolder` and `--date-evidence` choices. For a checkpoint created before source selection was introduced, specify `--recursive` at the source root. The console takes an exclusive repository lock for managed imports. It rescans the collection and resumes the pending occurrence first, even if a new arrival sorts before it. Other occurrences are planned from current files. Completed work is recognized from the catalog. Keep the original API database, endpoint, repository, source directory and collection GUID.

The identity marker stays at the repository root. The operational directory `.smurfs` contains the shared `repository.lock`, `batch.json` and at most one `import.json`. A relocation batch excludes import, including between assets. Its single `relocation.json` records the [pending path switch](#resume-a-relocation-batch). Older clients use `.smurfs-import.lock` at the root. The new writer holds that gate too. Stop older clients before upgrading and keep them stopped until pending work is resolved.

The batch records the original count, last pass size and confirmed progress, even between files. Counts are advisory. Each retry scans again. A root `.smurfs-import.json` remains in place until the original request is confirmed. Never combine legacy and new checkpoints. Use [inspect-recovery](#inspect-recovery) to review incomplete work.

| Durable state in `.smurfs/import.json` | Action on restart |
| --- | --- |
| Absent | Plan a normal import. A previous run may already have registered some files. |
| Prepared (`Published = false`) | Reserve the saved destination. Verify an existing copy or publish missing bytes from the unchanged source. |
| Verified (`Published = true`) | Require the saved file to match. Resolve the operation receipt before sending the saved request. |

The journal holds one versioned registration request, including relative paths and potentially sensitive metadata. The batch binds the repository ID, local paths, collection, API endpoint and supplied options to a batch ID. Treat the records and inspection output as private. No access token is stored. The checksum detects accidental corruption. Protect the repository from untrusted writers. A matching endpoint alone cannot establish identity. Verify the pairing and the corresponding database backup.

After confirmation the journal is removed. A resumed result has status `recovered` and contributes to `registered`. A confirmed earlier commit can therefore count as recovered without a second POST. Press Ctrl+C to request cancellation. An active synchronous copy or hash can finish before cancellation takes effect. The next run checks any pending work.

If the command reports another writer, wait for that process to exit. If a scope, digest, path or receipt disagrees, keep the journal, source and destination intact. Restore the original settings or verified files and inspect the operation ID in the [registration API](http-api.md#register-a-managed-original). Preserve a corrupt journal for manual reconciliation. Never clear a database or remove a journal just to force a retry. Abrupt termination can leave temporary staging files. They are excluded from registration and require manual review.

## Assess source cleanup

Run `list-removable-photos` after import with the saved default, `--source Inbox`, or an explicit folder, source ID and repository root. Authentication and a configured repository are required. The console checks the named binding and reads the [collection manifest](http-api.md#source-cleanup-manifest). It scans existing source paths only. This replaces `cleanup-photos`. No option performs deletion. A missing source folder cannot establish whether a collection was removed.

| Finding | Interpretation |
| --- | --- |
| `eligible` | Exact collection and relative path, source size and SHA-256 match a recorded occurrence. The current repository original independently passed size and checksum verification. |
| `notImported` | No occurrence at this path, even if another file has identical bytes. |
| `changed` | The path is known but its current bytes or size do not match any recorded version. |
| `missingOriginal` or `mismatchedOriginal` | Investigate the registered location and run `check-photos`. |
| `unsafeLink` or `unreadable` | Multiple hard links, unverifiable link count, skipped links or a filesystem error prevent assessment. |

Run `list-removable-photos --recursive --show eligible` for a complete text list of candidates. Use `--show retained`, `errors` or `all` for other details. The default groups eligible subtrees and retained reasons. Use `--show directories` or `--show removable-directories`. To export every result, use `--format csv --output D:/Reports/removal.csv` or `--format json` for JSON Lines. Choose a new report file outside the source and repository. Full local paths can be private.

A directory record covers files in the examined subtree. Skipped children, hidden files or directories, sidecars without provenance, links and retained descendants block whole-directory eligibility. Empty directories are separate. A nonrecursive selection with any child directory is incomplete for whole-directory removal. A verification failure anywhere suppresses every directory recommendation. Use only a finished report with exit 0, recheck the files and confirm independent backup coverage. Never sum nested directory totals.

Machine reports include the UTC scan start, full source paths, known managed locations, reasons and a final summary. `files` counts file findings. `eligibleDuplicates` is the subset of eligible paths beyond the first per managed destination. `potentialSavingsBytes` sums each eligible path once. Compression, shared blocks and allocation units can change actual disk savings. Single-link checks use Windows file handles or Linux statx. Unverified link counts contribute zero bytes.

Exit 0 means assessment completed, including any changed or new files. Exit 1 indicates verification or operational failures. Inspect stderr and `failures` before using a partial estimate. A detected writer lock or pending import checkpoint blocks the report. Exit 2 indicates invalid arguments, including `--apply`. Cancellation returns 3. Discard partial output and restart.

This command never deletes files, creates a writer lock or records a disposition. A scan is a point-in-time estimate. Keep the repository idle during assessment and verify an independent backup before considering removal. The report cannot establish backup coverage or authorize later deletion.

![Assess source cleanup](../_generated/diagrams/behavioral/diagrams/api-console-cleanup.svg)

[Diagram source](diagrams/api-console-cleanup.puml)

## Check photo repository integrity

Run `check-photos` against a quiet, dedicated repository and its matching API. Sign in first. Select an existing [local root](#local-photo-repository) through configuration or pass it explicitly.

```powershell
dotnet $app check-photos --repository-root $root
```

The command fetches the complete [asset manifest](http-api.md#look-up-managed-photo-assets), including originals without an active photo version. It checks paths and sizes and computes SHA-256 locally over each accessible file anywhere under the root. No inbox or source ID is required. No image bytes or local results go to the server. Keep reports outside the tree. The check never copies, repairs, registers or deletes files and never resumes an import.

| Status | Meaning |
| --- | --- |
| `verified` | Path, byte count and hash match. |
| `missing` | No file was found at the registered path and no matching copy was found among the extra files. |
| `changed` | The registered path contains different bytes or has the wrong length. If the bytes belong to another asset, `expectedPath` identifies where they belong. |
| `misplaced` | An extra path contains a matching original whose registered path is absent or changed. |
| `duplicate` | Another matching copy has already been located. Only an independently verified registered original can make this extra path a manual removal candidate. |
| `unregistered` | An extra file matches no registered original. This can include sidecars or unrelated files. |
| `error` | Part of the check was incomplete. Review permissions, links or ambiguous paths. |
| `recovery` | Administrative files, locks, staging artifacts or unexpected administrative contents require review. Use `inspect-recovery`. |

The text summary shows up to ten exceptions. Use `--show duplicates` to review duplicate and misplaced files alongside registered paths. Use `--show errors` or `--show all` for other details. Filters affect text only. `--format csv` and `--format json` include all findings. Use `--output PATH` for a new file outside the repository. Diagnostics and progress go to standard error.

Every finding includes `severity` and `removalCandidate`. A duplicate requires verified bytes at the registered path and a complete scan. Several misplaced copies cannot substitute for that verification. Never remove unknown files on the strength of this report. Confirm an independent backup before reviewing any candidate manually.

The final JSON line contains `registered`, `verified`, `missing`, `changed`, `misplaced`, `duplicates`, `unregistered` and `failures`. Counts describe findings. One damaged location and a matching copy elsewhere can produce two findings. Path comparisons ignore case and accept either separator. Unsafe or ambiguous manifests stop the command before scanning. The console reports links and skips their targets. Checkpoint, lock and staging files require review.

Exit 0 means all registered originals verified. Duplicate and unregistered files alone produce warnings. Adoption still requires a clean repository without extras. Missing, changed or misplaced originals, incomplete access and operational failures return 1. `completed` describes scan completion. Check `errors`, `warnings` and `exitCode` for the outcome. Cancellation returns 3. Exit 2 indicates invalid arguments or missing configuration. The manifest and local scan are separate reads. Rerun after concurrent changes. This check covers original bytes and locations. Use the existing database checks for reference integrity.

![Local repository integrity check](../_generated/diagrams/behavioral/diagrams/api-console-check-photos.svg)

[Diagram source](diagrams/api-console-check-photos.puml)

## Relocate a photo original

Sign in to the API paired with the local repository. Use `relocate-photos` after correcting a capture date or desired folder in the WebClient. The command replaces `relocate-photo`. Running it without arguments **previews all pending placements**. The source inbox is unnecessary. The latest accepted [capture year](#confirmed-capture-year) and desired folder determine the destination. An open or multi-year interval resolves to `UnknownYear`.

```powershell
dotnet $app relocate-photos
dotnet $app relocate-photos --asset-id $assetId --repository-root $root
dotnet $app relocate-photos --from-year 1975 --to-year 1973
dotnet $app relocate-photos --from-directory 'Photos/1975/Holiday in Italy'
```

Choose one asset ID or combine the other filters. Year filters accept four digits or `UnknownYear`. The current directory is an exact managed directory relative to the repository. Include `Photos` and the year. A year filter alone includes its descriptive folders. Both slash styles work. Filters never override dates or folder names. A current single asset reports `current` while a batch skips current placements. Missing or ambiguous active ownership is an explicit exclusion even when the target year cannot be determined.

For a complete preview, use `--show all`. Use `--show errors` for problems or export all rows with `--format csv` or `--format json` (JSON Lines). Use `--output PATH` for a new file outside the repository. Progress and diagnostics go to standard error. Review both paths, additional bytes and exclusions before applying.

```powershell
dotnet $app relocate-photos --from-year 1975 --to-year 1973 --format csv --output 'D:/Reports/preview.csv'
dotnet $app relocate-photos --from-year 1975 --to-year 1973 --apply
dotnet $app check-photos --show duplicates
```

**Only `--apply` authorizes writes.** Apply rereads the selection under the repository writer lock. It refuses pending imports. It reserves distinct destinations across the pass using checksum suffixes, reuses verified matching files and checks available space for additional copies. Unknown capacity produces a warning. A known shortage stops the pass. Each eligible move verifies the registered original and the destination, requests a [conditional path switch](http-api.md#switch-a-managed-photo-location), reads the live placement again and verifies the registered bytes. After rechecking ownership, the repository marker and both files, the console stages and removes the superseded registered file. It removes empty descriptive and year directories, including UnknownYear. Directory cleanup failures produce warnings. Unrelated extra copies remain untouched.

| Report field | Meaning |
| --- | --- |
| `assetId`, `archiveId` | Managed asset and current photo version when known. |
| `status` | `pending`, `current`, `relocated`, `excluded`, `unconfirmed` or `notStarted`. Recovery rows describe the prior switch separately. |
| `currentPath`, `destination`, `retainedPath` | Last known placement, proposed destination and any retained previous copy. Recheck unconfirmed results online. |
| `copied`, `bytes` | Verified new copy and logical bytes, or estimated additional bytes in a plan. |
| `startingCount`, `lastConfirmed`, `lastPassCount`, `currentCount` | Original eligible count, last pass confirmations and size, and freshly eligible count. Counts cannot identify membership changes. |
| `requiredBytes`, `availableBytes`, `copiedBytes` | Estimated demand, measured capacity when known and verified new bytes this pass. |
| `relocated`, `remaining`, `excluded` | Confirmed moves, eligible work still unconfirmed this pass, and separate preflight exclusions. |
| `completed`, `exitCode` | A finished pass can still have exclusions and return 1. Discard incomplete output. |

### Resume a relocation batch

After interruption, keep both paths and every checkpoint. Use [inspect-recovery](#inspect-recovery), optionally with `--online`. The suggested command **previews** the original filters. Check the new selection before explicitly adding `--apply`. A changed filter set cannot replace an unfinished batch. No source collection, import receipt or separate resume command is needed.

`.smurfs/batch.json` retains the selection, repository, API, timestamps and counts. `.smurfs/relocation.json` holds a single asset, owner, expected version, old and intended paths, size, SHA-256 and stage. The recorded stage can lag the actual switch. The registered path and verified bytes establish the outcome.

- `committed` means the intended location now governs. The next apply can retire the checkpoint without copying again.
- `uncommitted` means the previous location still governs. A suitable verified destination can be reused.
- `superseded` means newer catalog knowledge replaced the old intention. Replan from that version and review surplus files separately.
- A missing or changed registered original, unresolved owner, conflicting state or unexpected third location requires investigation. A matching extra copy alone cannot authorize recovery.

Exit 0 includes read-only previews. Missing or damaged originals and ownership exclusions allow unaffected moves to finish with exit 1. Authentication loss, API outages, write failures and uncertain switches stop further writes. Keep the evidence and inspect before retrying. Invalid options return 2, cancellation returns 3 and blocked recovery returns 4.

![Verified relocation](../_generated/diagrams/behavioral/diagrams/api-console-relocate-photo.svg)

[Diagram source](diagrams/api-console-relocate-photo.puml)

## Setup and lifetime

Start `dotnet run --project src/Smurfs.API --launch-profile https` with a trusted development certificate, then `dotnet run --project src/Smurfs.UI.Console.API -- login` in another terminal. Development accounts include `bob@test.com` / `Pa$$w0rd`. Only the server initializes databases.

The client reads appsettings.json beside its executable. Api:BaseUrl defaults to `https://localhost:7231/`; Api__BaseUrl overrides it. An absolute HTTP(S) base URL must end in `/`, without embedded credentials, query, or fragment. Routes include `api/account/login`, `api/smurfs` and `api/photoassets`. Configure the server root. Use HTTPS remotely. Normal certificate checks remain enabled; redirects and cookies are disabled. Requests time out after 30 seconds.

Parsing precedes configuration/credential access. Help/version exit 0, invalid syntax exits 2, successes exit 0, and operation/authentication/credential-store failures exit 1. Login with --password-stdin but no --email is an option error (2). Results go to stdout; diagnostics and login prompts go to stderr. A process owns one HttpClient. There is no banner, menu, implicit login, automatic list reload, or retry loop. No rolling file logger is registered.

## Saved login and script authentication

Windows Credential Manager stores a generic credential under Smurfs.API/ plus the SHA-256 hash of the canonical API base URL. Scheme, host, port, and base path isolate entries; Uri normalizes equivalent host casing and default ports. Credentials belong to the current Windows user on this machine and persist across processes/logon sessions. The UTF-8 token is the secret blob. Passwords are never saved; Windows uses no plaintext token file. One account is saved per endpoint; successful login replaces it. Native-store failures are reported without plaintext fallback.

Linux uses `LinuxTokenStore` under an absolute `$XDG_CONFIG_HOME/smurfs-api`, or `~/.config/smurfs-api` when XDG_CONFIG_HOME is missing/relative. It uses the same canonical-address hash as the Windows key, with one `.token` file per endpoint. Files contain **unencrypted bearer tokens**, protected by owner-only Unix permissions: the directory is created as `0700` and files as `0600`. This is an intentional headless-compatible storage policy, not an encrypted keyring or a fallback after Windows credential failure. No desktop service or extra package is needed. The credential directory must be on a filesystem that honors Unix permissions. The application user and root can read these files; keep them out of shared directories and backups that should not contain credentials.

Reads, writes, and deletion reject symbolic links at the credential directory or entry, and reject group/other-accessible modes rather than silently repairing them. If modes were changed, restore `700` on the directory and `600` on the affected file before retrying. New files are created privately from the outset, flushed, and atomically renamed over the old entry; failed writes do not truncate the saved token. Missing reads/logout do not create a directory. Concurrent login/logout is last-writer-wins, not a server transaction. Windows credential names and existing saved logins are preserved.

SMURFS_API_TOKEN takes precedence over saved credentials for authenticated commands. A blank override is ignored; an override is never persisted. This is the portable/unattended path: saved login/logout support Windows and Linux. Ordinary override-authenticated commands bypass credential storage. Obtain secrets from an existing protected source, avoid logging them, and unset the override when finished. A rejected override never falls back to another saved account.

Rejected/expired tokens exit 1 without prompting, refreshing, or replaying. The adapter clears its in-memory rejected token. The CLI leaves the saved entry untouched, avoiding interference with a concurrent login; login replaces it and logout explicitly deletes it. Development API restarts can invalidate tokens without a stable TokenKey. Local logout does not revoke the server JWT.

For repeated calls, build/publish once and run the executable or DLL directly:

```powershell
$app = (Resolve-Path 'src/Smurfs.UI.Console.API/bin/Debug/net10.0/Smurfs.UI.Console.API.dll').Path
dotnet $app login
dotnet $app createsmurf --name "Kylling"
if ($LASTEXITCODE -ne 0) { throw 'Creation failed or was not confirmed.' }
dotnet $app listsmurfs --page 1 --page-size 25
dotnet $app logout
```

These are separate processes sharing a saved token. List/create each perform one operation request, without an extra login or session-validation round trip. No execution-time threshold is claimed. See [SR-002](../requirements/index.md#sr-002-run-cli-operations-from-scripts).

## Linux usage

Install the .NET 10 SDK to build, or publish a self-contained executable for the target Linux architecture. From the solution root:

```bash
dotnet publish src/Smurfs.UI.Console.API -c Release -r linux-x64 --self-contained true -o ./artifacts/api-console-linux
export Api__BaseUrl='https://your-server/'
./artifacts/api-console-linux/Smurfs.UI.Console.API login
./artifacts/api-console-linux/Smurfs.UI.Console.API listsmurfs --page 1 --page-size 5
./artifacts/api-console-linux/Smurfs.UI.Console.API createsmurf --name Kylling
./artifacts/api-console-linux/Smurfs.UI.Console.API logout
```

Use `linux-arm64` for an ARM64 Linux machine. When copying a publish made on Windows, preserve/set executable permission on Linux with `chmod +x Smurfs.UI.Console.API`. A framework-dependent DLL can instead run with `dotnet Smurfs.UI.Console.API.dll` and the .NET 10 runtime. Publishing targets a Linux build; successful cross-publishing does not establish execution on Linux. Use HTTPS with a trusted certificate and a reachable API address; localhost refers to the Linux machine itself.

Login and `--email ... --password-stdin` work identically on both supported systems. For isolated Linux-native verification without a running API or keyring, use the .NET 10 SDK:

```bash
bash scripts/test-api-console-linux.sh
```

This runs the Linux file-permission/symlink tests plus shared HTTP/command tests. Linux-native cases are explicitly skipped on Windows; Windows-native cases are skipped on Linux. [AT-013](../testing/acceptance.md#at-013-linux-saved-login-and-permissions) describes cross-process acceptance. Never claim native Linux execution merely from a Windows build.

## Login

`login` prompts once for email and a hidden password, POSTs to api/account/login, saves the returned token, prints an account confirmation, and exits. `login --email bob@test.com` prompts only for password. Invalid credentials exit 1 without reprompting. Failed authentication preserves an earlier saved login; token-storage failure does not print success.

`login --email bob@test.com --password-stdin` reads one password line without prompting. There is no --password argument. Login without this flag fails immediately on redirected stdin. The adapter exports a token explicitly for secure storage; ApiUser retains display information only. Passwords/tokens are never printed. If the override is set, login still saves the new token and explains that commands currently prefer the override.

![API console login](../_generated/diagrams/behavioral/diagrams/api-console-login.svg)

Source: [api-console-login.puml](diagrams/api-console-login.puml).

## Logout

`logout` removes only the configured endpoint's saved token, without contacting the server. It succeeds when no entry exists. If SMURFS_API_TOKEN is set, it explains that the override remains active until unset in the caller's shell/script. It cannot alter the parent process environment or revoke a JWT remotely.

![API console logout](../_generated/diagrams/behavioral/diagrams/api-console-logout.svg)

Source: [api-console-logout.puml](diagrams/api-console-logout.puml).

## Browse pages

`listsmurfs --page 2 --page-size 5` prints names and page/totals, then exits. Defaults match the original console: page 1, size 25, capped at 50 by the application. Select another page through another invocation. Missing login fails without a request or prompt.

The existing List.Handler uses the HTTP ISmurfReadService. The adapter reads JSON items and the Pagination header, preserving server ordering and effective page size. Invalid metadata/JSON fails instead of inventing totals. The read contract supports filters/sorting, but the CLI does not expose those controls. HTTP status failures do not expose raw error bodies.

![API console listing](../_generated/diagrams/behavioral/diagrams/api-console-list.svg)

Source: [api-console-list.puml](diagrams/api-console-list.puml).

## Create a Smurf

`createsmurf --name "Kylling"` sends one authenticated POST containing only name, prints the original console's confirmation, and exits. There is no form, list reload, or client-generated ID. The server Create handler validates/commits: health defaults to zero, optional values to null, and ID/UTC timestamp are generated on the server.

A 400 prints a validation string or first structured problem-details error and exits 1. Correct the arguments and explicitly invoke again. Unexpected validation bodies use generic feedback. Authentication/forbidden errors also exit 1. Timeouts, interrupted responses, or unexpected HTTP failures may occur after commit: the CLI reports uncertainty, advises checking the list, and never retries automatically. No false success is printed. There are no idempotency keys or exactly-once guarantees.

![API console creation](../_generated/diagrams/behavioral/diagrams/api-console-create.svg)

Source: [api-console-create.puml](diagrams/api-console-create.puml). See [AT-012](../testing/acceptance.md#at-012-api-console-name-only-creation).

## Milestone boundary

The console can list and create Smurfs, manage a login, preview photos, import verified originals, inspect recovery, check integrity and relocate originals. The [photo registration API](http-api.md#register-a-managed-original) and [native restore API](http-api.md#restore-a-native-encyclopedia-export) are available separately. The console has no dataset upload, edit or delete verb. The server owns migration and commit boundaries. See [architecture](../structural/index.md#http-api-client) and [AT-011](../testing/acceptance.md#at-011-api-console-login-and-paging).
