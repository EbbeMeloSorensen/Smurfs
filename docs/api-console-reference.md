# API Console command reference

Run `dotnet Smurfs.UI.Console.API.dll COMMAND`. Use `--help` alone or after any command. `--version` prints the build version. Each invocation exits after one operation. Brackets below mean optional. Omitted switches are off.

## Authentication and configuration

`Api__BaseUrl` overrides `Api:BaseUrl` beside the executable (default `https://localhost:7231/`). Use a server root ending in `/`. Saved profiles and logins are scoped by endpoint. `SMURFS_PHOTO_CONFIG_DIR` selects a separate settings directory. A nonblank `SMURFS_API_TOKEN` overrides a saved token for authenticated operations. A rejected override stops the request. Clear the variable after use. Never put tokens or passwords in command arguments or reports.

| Command and options | Result |
| --- | --- |
| `login [-e EMAIL] [--password-stdin]` | Prompts for missing email and hidden password. Standard input password requires `--email` (`-e`). Saves the token in Windows Credential Manager or a user-only Linux file. |
| `logout` | Removes the endpoint's saved credential. Environment overrides remain. |
| `listsmurfs [-p PAGE] [-s SIZE]` | Names and totals. `--page` defaults to 1 and `--page-size` to 25, capped at 50. |
| `createsmurf -n NAME` | Creates a Smurf. Long form `--name`. |
| `inspect-configuration [--online]` | Effective root and origin, API, source IDs, paths and default. Online adds catalog checks. |
| `reset-configuration` | Forgets endpoint root and bindings. Credentials, catalog and files survive. |
| `initialize-repository --root PATH [--name LABEL]` | Pairs an empty directory and empty photo catalog, saves the root. |
| `configure-repository --root PATH [--adopt]` | Reconnects a matching pair. Adoption verifies an unpaired legacy collection first. |
| `add-source --name NAME --folder PATH [--source-id GUID]` | Binds a collection. Supply an existing ID to preserve unnamed provenance. First binding becomes default. |
| `update-source --name NAME [--folder PATH] [--new-name NAME]` | Change local location or shared name. Supply a change. |
| `set-default-source --name NAME` or `set-default-source --clear` | Select or clear the implicit source. |
| `remove-source --name NAME` | Removes a local binding. Historical occurrences remain. |

Root and source paths are absolute local directories. Never overlap sources with each other or the repository. Root precedence is `--repository-root`, `PhotoRepository__Root`, saved endpoint root, then `PhotoRepository:Root` in appsettings.json. Initialization and configuration take their own explicit `--root`.

## Photo commands

| Command | Options in addition to the root override |
| --- | --- |
| `inventory-photos` | Selection, placement, reporting and `--repository`. An explicit folder alone scans offline. Named and default sources imply catalog comparison. |
| `import-photos` | Selection, placement and reporting. Authenticated write. Requires a stable source ID and a paired root. |
| `list-removable-photos` | Selection and reporting. Read-only source and directory assessment. |
| `check-photos` | Reporting and `--legacy` for unpaired verification. Scans the managed tree. |
| `relocate-photos` | Reporting, optional `--asset-id GUID` or batch filters `--from-year YEAR`, `--to-year YEAR`, `--from-directory Photos/YYYY[/Folder]`. Years accept YYYY or UnknownYear. Exact current directory. Defaults to previewing pending work. `--apply` writes. |
| `inspect-recovery` | `--online` adds authenticated reconciliation to local inspection. Shows batch and operation state, counts and retry advice where available. |

**Selection.** `-s` or `--source` chooses a name or absolute folder. Omission uses the local default. Named sources supply their own ID. For an explicit path use `--source-id GUID` for provenance (on inventory also specify `--repository`). `--directory REL` narrows to a child without changing the source-relative identity. Default is direct files at the selected level. `--recursive` includes descendants.

**Placement.** `--year YYYY` takes precedence over conflicting embedded years for new photos. Otherwise use the confirmed year or UnknownYear. `--subfolder NAME` adds one safe component below the year. `--date-evidence TEXT` is independent. Omission adds no folder or operator evidence. Existing catalog decisions survive reimport.

**Reporting.** `--format text` is the default. `--format csv` and `--format json` export full rows with a summary (JSON Lines, one object per line). `--output PATH` selects a new local report outside the trees instead of stdout. Keep stderr separate for progress and diagnostics. `--show all` or `--show errors` changes text detail. Inventory and import support `--show warnings` for interpretation and placement warnings and `--show metadata` for extraction details. CSV and JSON include `metadata.diagnostics`, `metadata.severity` and `metadata.captureDateStatus`. Inventory `diagnosticTotals` groups date status, highest severity per file and individual finding counts. Informational limitations do not prevent import. Extraction evidence is retained with the source occurrence. Inventory and import also accept `duplicates` and `conflicts`, integrity accepts `duplicates` and removal accepts `eligible`, `retained`, `directories` or `removable-directories`. Directory totals include descendants. Only highest qualifying subtrees are recommended. Keep the registered root. A failed or interrupted scan cannot authorize removal. Omit for summary and selected findings.

## Report fields

Use `recordType` to distinguish detail from totals. Dots denote nested properties. Blank cells can be inapplicable or unchecked. CSV protects spreadsheet-sensitive strings. Use JSON for exact text. Sizes and disk estimates are bytes. IDs identify catalog assets, source collections, versions or operations. `completed` describes processing and `exitCode` reports the outcome.

### Inventory

Compare embedded metadata, supplied values and accepted values. Repository fields separate catalog matches from recorded occurrences. Local status checks bytes. Suggested paths reserve no space.

`recordType`, `path`, `fileName`, `sizeBytes`, `sha256`, `duplicateOf`, `metadata.status`, `metadata.format`, `metadata.dateTaken`, `metadata.originalDateText`, `metadata.captureDate`, `metadata.captureYear`, `metadata.utcOffset`, `metadata.width`, `metadata.height`, `metadata.cameraMake`, `metadata.cameraModel`, `metadata.orientation`, `metadata.dateDigitized`, `metadata.latitude`, `metadata.longitude`, `metadata.altitude`, `suppliedYear`, `suppliedFolder`, `dateEvidence`, `accepted.year`, `accepted.dateTaken`, `accepted.captureDate`, `accepted.utcOffset`, `accepted.evidence`, `expectedFolder`, `registeredPath`, `suggestedDestination`, `action`, `embeddedYearConflict`, `catalogYearConflict`, `catalogFolderConflict`, `invalidEmbeddedDate`, `collision`, `localStatus`, `repository.status`, `repository.photoAssetId`, `repository.sourceRecorded`, `repository.relocationPending`, `repository.expectedFolder`, `repository.destinationCollision`, `message`, `source`, `collectionName`, `directory`, `recursive`, `scannedDirectories`, `skippedDirectories`, `catalogChecked`, `physicalChecked`, `provenanceChecked`, `files`, `totalBytes`, `uniqueFiles`, `recognized`, `unsupported`, `metadataProblems`, `duplicateGroups`, `duplicateFiles`, `duplicateBytes`, `repository.sourceId`, `repository.registeredAssets`, `repository.registeredFiles`, `repository.recordedSources`, `repository.newSources`, `repository.proposedAssets`, `repository.destinationCollisions`, `newOccurrences`, `repository.sizeMismatches`, `proposedAssets`, `additionalBytes`, `collisions`, `missing`, `changed`, `embeddedConflicts`, `catalogConflicts`, `failures`, `completed`, `exitCode`.

### Import

Compare copies and reuse with new photos and new provenance. Recovery counts overlap the totals. A pending operation needs inspection.

`recordType`, `path`, `destination`, `status`, `operationId`, `photoAssetId`, `copiedOriginal`, `newPhoto`, `sizeBytes`, `sha256`, `duplicateOf`, `embeddedYearConflict`, `catalogYearConflict`, `catalogFolderConflict`, `invalidEmbeddedDate`, `accepted.year`, `accepted.dateTaken`, `accepted.captureDate`, `accepted.evidence`, `expectedFolder`, `message`, `source`, `sourceId`, `repositoryRoot`, `directory`, `recursive`, `suppliedYear`, `suppliedFolder`, `dateEvidence`, `scannedDirectories`, `skippedDirectories`, `files`, `processed`, `requiredBytes`, `availableBytes`, `copied`, `reused`, `registered`, `newPhotos`, `newProvenance`, `alreadyRecorded`, `skipped`, `overrides`, `recovered`, `failures`, `pending`, `completed`, `exitCode`.

### Integrity

Compare the observed path with the registered location. Severity distinguishes warnings from failures. A removal candidate still needs manual review.

`recordType`, `checkedAt`, `severity`, `status`, `path`, `expectedPath`, `removalCandidate`, `photoAssetId`, `sizeBytes`, `sha256`, `error`, `registered`, `verified`, `missing`, `changed`, `misplaced`, `duplicates`, `unregistered`, `recoveryArtifacts`, `failures`, `errors`, `warnings`, `completed`, `exitCode`.

### Removal

Read status and reason for each file and directory. Savings count eligible source bytes. Check skipped directories before considering an entire tree.

`recordType`, `checkedAt`, `sourceId`, `directory`, `recursive`, `path`, `sourcePath`, `destination`, `managedPath`, `sizeBytes`, `status`, `reason`, `error`, `files`, `eligible`, `retained`, `eligibleDuplicates`, `potentialSavingsBytes`, `changed`, `notImported`, `scannedDirectories`, `skippedDirectories`, `eligibleDirectories`, `emptyDirectories`, `failures`, `backupReminder`, `completed`, `exitCode`.

### Relocation

Selection describes the filters. Starting and confirmed counts refer to earlier progress. Current eligibility is recomputed. A successful retirement clears the retained path. Review the removal, empty directory and cleanup warning counts.

`recordType`, `assetId`, `archiveId`, `status`, `currentPath`, `destination`, `retainedPath`, `copied`, `bytes`, `error`, `apply`, `selection.assetId`, `selection.fromYear`, `selection.toYear`, `selection.fromDirectory`, `startingCount`, `lastConfirmed`, `lastPassCount`, `currentCount`, `requiredBytes`, `availableBytes`, `relocated`, `copiedBytes`, `remaining`, `excluded`, `completed`, `exitCode`.


## Exit codes

| Code | Operator action |
| --- | --- |
| 0 | Success, including preview. Review warnings before acting. |
| 1 | Operational, authentication or verification failure. Inspect partial results and exclusions. |
| 2 | Correct syntax, retired command or missing configuration. |
| 3 | Cancelled. Check recovery before another write. |
| 4 | Blocked recovery. Preserve evidence and resolve the conflict. |

See [status definitions and workflows](behavioral/api-console.md) and [command changes](photo-upgrade.md).
