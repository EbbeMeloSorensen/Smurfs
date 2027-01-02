# Operating a photo collection

## Repeat a batch

In each new PowerShell session set `$app` and the same API address as in [First import](photo-start.md). Check `inspect-configuration --online` and sign in again if required. Recreate the selection and placement arrays for this event. Export to fresh filenames outside both trees.

```powershell
$selection = @('--source','Inbox','--directory','1973/Holiday in Italy','--recursive')
$placement = @('--year','1973','--subfolder','Holiday in Italy','--date-evidence','Family album')
$report = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
dotnet $app inventory-photos @selection @placement --format csv --output "$report.csv"
dotnet $app inventory-photos @selection @placement --show conflicts
```

Import the CSV into Excel as UTF-8 with a comma delimiter. Filter on `recordType` and review every exception. If the selection or dates change, preview again. Without a supplied year, uncertain dates can lead to `Photos/UnknownYear`. Evidence alone adds context. Existing registrations retain accepted dates and folders.

```powershell
dotnet $app import-photos @selection @placement --format json --output "$report.jsonl"
$LASTEXITCODE
Get-Content "$report.jsonl" -Tail 1 | ConvertFrom-Json
dotnet $app check-photos
```

Compare processed files, published copies, registrations, failures and pending work. If space is insufficient, make space outside the managed originals and repeat the preview. For a second collection add a distinct name and disjoint folder. Preserve IDs on moves with `update-source --name Inbox --folder PATH`. A rename affects other clients. Reconnect using the same ID after online inspection.

## Review manual removal

```powershell
dotnet $app list-removable-photos @selection --show retained
dotnet $app list-removable-photos @selection --show eligible
dotnet $app check-photos --show duplicates
```

The first two reports concern source paths. The last concerns extra files inside the repository. Treat savings as an estimate. A hidden sidecar, skipped child, link, unreadable file or changed original can prevent clearance of the whole directory even when individual files qualify. Inspect retained reasons and recheck immediately before acting. Verify an independent backup of both files and catalog. Remove only reviewed source files manually. Their provenance remains. Never infer permission to remove a registered original from a duplicate match.

## Correct placement

In **Photos**, open **Edit photo**, correct the capture date or descriptive folder and save a new version. Refresh and review competing changes if the edit is stale. Use **Pending relocations only** to compare current and expected locations. Changing a day within the same year usually requires no move.

```powershell
$filter = @('--from-year','1975','--to-year','1973')
dotnet $app relocate-photos @filter --show all
```

Review paths, exclusions and available space. Use `--asset-id` with the displayed asset GUID instead for just one original. After approving the preview run the following separately.

```powershell
dotnet $app relocate-photos @filter --apply
dotnet $app relocate-photos @filter
dotnet $app check-photos --show duplicates
```

Application verifies the destination and switches the registered path. The console rechecks both locations and ownership, retires the superseded registered file and prunes empty parents below Photos. A failed directory cleanup warns. For an interrupted retirement preserve staging files and retry the original filters after inspection. A failed asset can be excluded while others finish. Investigate exit 1 even if the pass completed.

## Recover after interruption

Stop other writers. Preserve both copies, the root marker, `.smurfs` and any older journals. Do not edit checkpoints.

```powershell
dotnet $app inspect-recovery
dotnet $app inspect-recovery --online
```

Local inspection works without a running API. Online inspection checks pairing and available server evidence. Restore access to the original endpoint and root before retrying. Restart read-only scans. For import rerun the original command with identical selection, placement and evidence. Use a new report filename. If a legacy checkpoint lacks options, recover them from your own records.

For relocation repeat the filtered preview and review fresh eligibility before another explicit `--apply`. Original counts describe the interrupted pass. New corrections can change today's list. On exit 4 preserve evidence and resolve the reported incompatibility before writing. See [recovery details](behavioral/api-console.md#inspect-recovery).

## Reviewing trial results

Use `inventory-photos --show metadata` to inspect extraction evidence or `--show warnings` to focus on warnings. A partial read can still yield an accepted date. Two known Apple Makernote format-16 reports for tags 0x0017 and 0x0025 are informational. Other interpretation findings remain warnings. Keep the raw evidence for investigation.

For duplicates, **KEEP** identifies the registered path. Only an independently verified additional copy can become a **REMOVAL CANDIDATE**. Check an independent backup first. For source cleanup, `list-removable-photos --recursive --show directories` shows subtree assessments. Use `--show removable-directories` for recommendations or `--show all` to examine files and directories together. A parent recommendation covers its children. Retain registered roots, unregistered occurrences and incomplete selections. Source removal is manual.

Use [bulk edits and folder management](behavioral/http-api.md#bulk-photo-operations) before previewing `relocate-photos`. Inspect the proposed destinations before adding `--apply`. If interrupted, inspect recovery and resume the same selection. Keep the repository offline to other writers until retirement completes.
