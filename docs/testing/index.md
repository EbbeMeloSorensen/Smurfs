# Verification and validation

See [operational improvement acceptance](operational-improvements.md) for I01–I10.

See the [photo release acceptance checklist](photo-release.md) for T01–T30.

The plan covers console and desktop workflows, JWT API access, WebClient create/detail/edit/delete flows, filtering/sorting, domain rules, and the PostgreSQL/SQLite database providers and JSON file adapter. The [traceability matrix](../_generated/traceability.md) records evidence links and limitations.

| Level | Scope and current evidence |
| --- | --- |
| Unit | Isolated rule and handler checks are appropriate. There is no separate C# unit-test project; React component/store tests are listed below. |
| Integration | The existing xUnit project exercises EF Core with real, in-memory SQLite and isolated temporary JSON files. Its historical project name contains `UnitTest`. |
| Component/client | The Jest/React Testing Library suite tests forms, detail rendering, store filtering/sorting, stale requests, and canonical/legacy routes. API requests are mocked. |
| System | Run clients and the API against disposable stores. Live browser-to-API and desktop interaction remain manual. |
| Acceptance | A human runs the [manual procedures](acceptance.md) against the approved baseline. Proposed cases may be run for review and marked provisional. |

## Execution plan

- **Entry** — Identify the commit and requirement status, build the solution with the selected SDK, and prepare isolated data. Confirm the acceptance scope with the human reviewer.
- **Environments and data** — Run `dotnet test Smurfs.sln` for integration. Tests open and dispose their own in-memory SQLite connections. For the built clients use a disposable PostgreSQL instance and a fresh working directory and [the acceptance setup](acceptance.md#isolated-setup).
- **Techniques** — Use automated assertions for persisted state and schema, document/model inspection for engineering controls, and client boundary and error scenarios for system and acceptance evidence.
- **Responsibilities** — The contributor maintains links and runs automated checks. The tester records actual outcomes. The human engineer approves requirements, dispositions deviations and decides acceptance.
- **Exit** — Record build and automated test results, traceability diagnostics and the status of each applicable manual case. Review all failures, blocks and uncovered requirements before acceptance. Explicitly record any agreed deferral.
- **Defects and deviations** — Record the requirement and case IDs, version, environment, expected and observed results, and reproduction steps. Link the defect or approval for a deviation. Rerun the affected checks after a fix.
- **Reporting** — Use the [execution record template](execution-record.md) for manual runs. Automated results are separate evidence. No manual result is implied by the build.

## Local photo repository

`LocalPhotoRepositoryTests` runs the console with temporary sibling folders and exercises configuration precedence, suffix selection, source separation, unsafe paths, blocked directories and junctions or symbolic links. `InventoryChecksPhysicalOriginals` combines the SQLite API fixture with local files to distinguish missing, verified, truncated and same-length altered originals.

The managed import tests run twice against disposable originals to check collision handling, duplicate suppression, sidecar exclusion and reuse. They also exercise blocked paths, junctions, changed source bytes, staged corruption, interruption and a competing writer.

`PhotoAssetApiTests.Import` exercises the console with temporary folders, loopback HTTP, authentication and migrated SQLite. It checks catalog and disk collisions, duplicate provenance, reruns, missing and damaged originals, failed authentication and changed source bytes. HTTP handlers simulate failures before submission and after commit. The three-GIF exercise starts empty and yields two publications and three registrations. Repeating it adds neither.

IT-112 and IT-113 check the retired copy verb, low and unknown capacity, duplicate paths and reuse across collections. IT-189 and IT-190 compare preview CSV and [import reports](../behavioral/api-console.md#import-reports) with the catalog for year-only, evidence-only, matching, conflicting and invalid dates, and simulate login expiry after one registration.

IT-185 through IT-188 exercise [recovery inspection](../behavioral/api-console.md#inspect-recovery) against isolated temporary repositories, including interrupted requests, rejected login, pairing mismatches, active locks, interrupted staging, batch-only progress and version 1 compatibility.

`PhotoAssetApiTests.Recovery` interrupts both durable checkpoints, cancels after verification, changes scan order and restarts the console after request or acknowledgement loss. It checks writer exclusion, scope changes, damaged journals, missing published bytes and source changes against temporary local storage and SQLite.

`PhotoAssetApiTests.Integrity` covers the authenticated manifest, an original without an active version, a clean repository, damaged and swapped content, moves, duplicates, unknown files, pending journal protection and invalid manifests. The console process runs against SQLite over loopback HTTP. `LocalPhotoRepositoryTests` checks that linked directories are skipped.

`PhotoAssetApiTests.Relocation` exercises preview and apply, local and catalog collisions, history after capture year correction, stale edits, damaged bytes, authorization and connection loss before and after the switch.

## Batch relocation

IT-193 through IT-197 cover [interrupted relocation](../behavioral/api-console.md#resume-a-relocation-batch). Authenticated SQLite and console tests stop before publication, after verification, before the request and after commit without saving confirmation. They check a later folder and date correction, preserved surplus files, collision reservation and ownership exclusions. A deterministic catalog with real temporary storage interrupts a 450-asset pass after 275 confirmations. Ten additional eligible assets and five resolved ones yield 180 on the next preview. Inject capacity, checkpoint and switch failures independently and confirm that inspection makes no writes.

## Managed photo inspection

`PhotoAssetApiTests.Inspection` checks the authenticated detail, asset and occurrence responses against migrated SQLite, including two source collections and a legacy path matching an asset. `Photos.test.tsx` exercises current and historical details, placement, missing metadata, literal text rendering, independent retries, protected fields and legacy editing. The [tutorial](../api-console-guide.md#inspect-the-imported-records-in-the-webclient) uses the imported GIFs.

## Existing automated suite

The tests in `tests/Smurf.Persistence.EFCore.AppData.UnitTest` exercise repository predicates, tracking, staged writes, disposal, cancellation, fresh-schema migration, snapshot agreement, Village and Pet round trips, and tracked and untracked Pet deletion. Relevant methods are indexed in the matrix. The SQLite tests use `SqliteDataContext` and its matching migration set. Provider migration tests check isolated discovery and snapshot agreement for both SQLite and PostgreSQL without opening a PostgreSQL connection. Identity provider tests verify its migration discovery and snapshots, account creation and password checks through the shared context registration, and repeatable migration of Identity and AppData in one SQLite database. Live PostgreSQL migration application remains a separate integration check. Initializer reruns are covered on SQLite. These tests do not exercise console parsing, WPF dialogs/navigation, live PostgreSQL migration application, or formal user acceptance. The create-handler integration test checks catalog rejection at name boundaries, an additional draft rule, and a successful SQLite write. A referenced integration test can establish only part of a product requirement.


## WebClient tests

Run npm ci in src/Smurfs.WebClient when dependencies need restoring, then npm test -- --watchAll=false --runInBand. The client uses mocked API responses for create/edit payloads and failures, nullable detail display, filter resets, stale-response suppression, server ordering, and route redirects. These checks do not establish that a deployed browser and API interoperate; AT-009 and AT-010 cover that manual review.

Application integration tests also cover Details, Edit, Delete, filtered totals and paging, creation-time ordering with ties, fixed UTC seed times, and field projection. The traceability matrix links these tests to the corresponding proposed requirements. The complete backend suite should pass against the checked-in migrations. Migration-file presence and snapshot agreement do not prove live PostgreSQL upgrade success.

## File persistence tests

`FilePersistenceTests` uses unique temporary directories and independent factories/sessions. It verifies repeatable/concurrent initialization, restart round trips of IDs and scalar/null values, tracked and detached edits, disposal without commit, shared pets and preserved village membership, existing Create/Edit/Delete handlers and DI registration, AND predicates, filtered/sorted paging, stale-write rejection, cancellation, failed serialization cleanup, and malformed/unsupported file preservation. These checks use the local filesystem; they do not certify network filesystems or power-loss durability. Console smoke checks should run separate `initdb`, `createsmurf`, and `listsmurfs` processes with `Database__Provider=File` and a disposable absolute `FileStore__Path`. Formal human acceptance remains separate.

## API client and command tests

ApiClientTests verifies HTTP login, bearer headers, creation, reads, metadata, failures, cancellation, and no automatic replay. ApiConsoleTests verifies saved login reused by independent command instances, one operation per invocation, original create/list options and output, missing/rejected credentials without prompts, environment override precedence, explicit stdin login, endpoint-scoped logout, and uncertain-create failure without list reload. A Windows-only native test creates a unique credential entry, reads it through another store instance, replaces it, and always removes it. Portable command tests use an in-memory ITokenStore. Automated checks do not constitute formal human acceptance.

Live-process smoke checks should run a disposable API/database, authenticate once, invoke list/create as separate processes, verify credential reuse/logout and environment overrides, and check failure exit codes. Use a unique API port and remove its test credential in a finally block. [AT-011](acceptance.md#at-011-api-console-login-and-paging) and [AT-012](acceptance.md#at-012-api-console-name-only-creation) cover human review. Dataset import remains outside this milestone.

## Linux credential verification

LinuxTokenStoreTests exercises owner-only directory/file creation, saved tokens across instances, endpoint-scoped replacement/deletion, missing-store behavior, rejection of shared permissions/symlinks, preservation on invalid replacement, temporary-file cleanup, and XDG path selection. LinuxFact/WindowsFact mark native tests as skipped on the other platform rather than claiming execution. Run `bash scripts/test-api-console-linux.sh` on Linux with the .NET 10 SDK; no running API or keyring is required for those tests. [AT-013](acceptance.md#at-013-linux-saved-login-and-permissions) covers real process-level acceptance. On Windows, the common regression suite and Linux-target publish can be verified, but native Linux filesystem execution must be reported separately.

## Planned photo management verification

[ADR 0003](../decisions/0003-photo-management.md) defines the sequence. [AT-014 through AT-020](acceptance.md#at-014-inventory-without-writes) are planned scenarios. Use synthetic images and isolated directories only. Record fixture manifests, before and after counts and checksums, build revision, injected faults and actual outcomes in a separate execution record. Do not mark unimplemented portions as passed.

- Start with enumeration tests for nested folders, missing entries, access errors and unchanged input. Run AT-014 with a stable disposable tree and independently calculated hashes. Automated fixtures include EXIF and GPS, partial dates, undated PNG, malformed JPEG and unsupported text.
- Add unit fixtures for missing metadata, local year boundaries, scans, checksum groups and collisions. Test providers against temporary repositories.
- Exercise authenticated API registration with isolated persistence, retries and failure injection. Compare re-exported history after recovery. Keep existing format 6 and older restore fixtures as regression checks.
- Repository inventory tests compare disposable TIFF trees with the authenticated catalog, including renamed copies, already recorded and new occurrences, extended collision suffixes, size discrepancies and rejected requests. Check local bytes and database counts before and after the preview.
- Registration tests discard the first response, replay requests, check changed payloads, race two clients, reuse provenance and force receipt insertion to fail after earlier writes. SQLite migration tests downgrade and upgrade with existing source rows. PostgreSQL tests generate both migration directions offline.
- `PhotoAssetApiTests` hosts the API on a loopback port with a temporary JWT key and migrated in-memory SQLite. It exercises six read-only routes, client batching, authentication failures and malformed requests without touching image files.
- `ScopedDataTests.RoundTripsManagedOriginals` exercises Photos and Entire on migrated SQLite. It compares format 8 JSON before and after restore and verifies format 7 compatibility, covers shared and unlinked assets, checks duplicate keys and broken references, and forces a source insert failure to verify rollback.
- Verify offline handover on a separate machine and access control against private test storage when those features exist. Human acceptance is pending.

Managed photo repository tests use migrated in-memory SQLite sessions to verify atomic registration, detached reuse, uniqueness failures, hash batching, provenance lookups and conditional path changes. These tests do not move images or exercise a live PostgreSQL server.

## Named photo sources

`PhotoAssetApiTests.Collections.cs` exercises source naming, previous IDs, separate console processes, defaults and catalog replacement. `PhotoCollectionsMigrationPreservesOccurrences` checks SQLite migration and rollback. `Photos.test.tsx` covers named and unnamed provenance.

## Source cleanup assessment

IT-191 exercises [duplicate review](../behavioral/api-console.md#check-photo-repository-integrity) with a verified, absent, changed or locked original, multiple extra paths, an unknown file, an unexpected administrative directory and an abandoned stage. The CSV export retains all rows. IT-192 checks [directory assessment](../behavioral/api-console.md#assess-source-cleanup) with skipped children, hidden files, an empty child, incomplete reads, a new checkpoint during traversal and manual source removal without loss of provenance.

`PhotoAssetApiTests.Cleanup.cs` tests authenticated collection isolation, logical savings across duplicates, unchanged provenance, changed files, missing and corrupt originals, writer markers, hard links and rejection of `--apply`.

## Confirmed capture year

`PhotoAssetApiTests.ConfirmedYear.cs` compares offline preview, authenticated inventory, physical copies, source provenance and [verified relocation](../behavioral/api-console.md#confirmed-capture-year) on temporary TIFFs and migrated SQLite. It tests partial and impossible EXIF dates, local time across a UTC year boundary, bounded estimates, historical views and rejection of an unconfirmed target. `Photos.test.tsx` checks the expected folder for an accepted year without a timestamp.

## Photo date API

`PhotoAssetApiTests.CaptureDates.cs` uses authenticated HTTP requests and migrated SQLite storage to check [dated registrations and corrections](../behavioral/http-api.md#record-and-correct-uncertain-capture-dates). Coverage includes list and detail versions at the exact correction instant, stale requests, unknown clock time, evidence-only changes, legacy omissions, explicit clearing, invalid input, managed retries and unchanged source metadata.

## Photo date persistence

`PhotoCaptureDateTests` checks the [calendar schema](../structural/index.md#photo-capture-date-storage), timestamp and offset compatibility, metadata edits, SQLite upgrade and rollback, PostgreSQL migration SQL and [format 8](../behavioral/http-api.md#calendar-dates-in-native-backups) validation. Both Photos and Entire pass through JSON serialization, a dry run, failed restores, successful restore and re-export.

## Calendar uncertainty

Run `dotnet test tests/Smurf.Persistence.EFCore.AppData.UnitTest --filter FullyQualifiedName~UncertainDateTests` to check partial dates, leap years, open and exclusive bounds, estimates, confirmed years, structural equality and [interval comparisons](../behavioral/index.md#comparing-uncertain-dates). These unit tests use no database or system clock.

## Photo capture dates

The [capture date editor](../behavioral/http-api.md#edit-capture-dates-in-the-webclient) tests cover historical display, estimates, inclusive bounds, evidence-only updates, clearing a managed date, timestamp conversion and conflict recovery.

The [capture search](../behavioral/http-api.md#search-photos-by-capture-date) tests check partial calendar input, validation, page navigation and clearing filters. HTTP tests use SQLite to verify overlap, containment, unbounded estimates, unknown dates, local timestamps and paging.

## P04 shared placement

IT-183 and IT-184 exercise [inventory reports](../behavioral/api-console.md#inventory-reports) for empty, mixed and 1,001-file selections, including Unicode, CSV escaping, formula safety, progress separation and cancellation.

IT-182 checks [pending relocations](../behavioral/http-api.md#review-pending-relocations) before pagination, same-year refinement, uncertain spans, folder changes, historical reads and stale saves. WT-100 through WT-102 cover folder validation, drafts after conflicts, explicit clearing and returning to filtered results.

IT-181 exercises [photo catalog recovery](../behavioral/http-api.md#photo-catalog-recovery) on isolated SQLite for Photos and Entire. Verify both restore purposes, omitted and cleared folders, invalid references, receipt lookup and physical file preservation. Repeat migration against disposable PostgreSQL before release.

IT-176 through IT-179 verify year conflicts, retained precision, evidence without a year, known registrations, path validation and collision order. IT-180 verifies relocation across years with an existing folder. WebClient tests cover folder display after a date correction.

## P03 source selection

IT-174 compares direct and recursive inventories, imports a selected child and checks the same occurrence through the parent. It verifies cleanup scope and rejects absolute and traversing child paths on all three commands. IT-175 exercises ambiguous paths and both separator styles. The original P01 multi-folder exercise now requests recursion explicitly.

## P02b configuration and authentication

IT-170 checks endpoint isolation, overrides and pending recovery. IT-171 covers cross-client rename and reconnect, clearing the default and retaining historical IDs. IT-172 checks equal and nested paths in both directions, siblings and correcting a legacy overlap. IT-173 uses an in-memory credential store and a handler that rejects network access.

## P02a repository identity

IT-167 exercises authenticated pairing, a directory move, a wrong override, corrupt metadata and catalog replacement after preview. IT-168 simulates a lost response after commit. IT-169 checks read-only assessment and explicit adoption. These tests use disposable SQLite databases and local directories. The P01 workflow now seeds an associated repository alongside the unchanged legacy profile.

## P01 photo console compatibility baseline

The operator approved the target design on 28 December 2026. P01 characterizes revision 7464024. The table contrasts observed behavior with later increments. It does not announce new commands or a schema upgrade.

Run the following from the solution root with the .NET 10 SDK.

~~~powershell
dotnet test tests/Smurf.Persistence.EFCore.AppData.UnitTest -c Release --filter "FullyQualifiedName~BaselinePhotoConsole"
~~~

The tests use temporary directories, an isolated SQLite catalog and a loopback API. The console receives a test token and a private configuration directory. No personal collection or saved credential is required. Keep the samples in `Fixtures/P01` fixed when changing the writers.

| Evidence | Input and expected result |
|---|---|
| IT-163 | Substitute temporary absolute paths in the unversioned profile template. Scan the tutorial's three GIFs in two child folders. The 102 bytes yield two unique images, 34 duplicate bytes and one filename collision. A read-only preview leaves the empty repository intact. Import copies two originals and registers three occurrences. Retry copies and registers zero and recognizes all three. Integrity verifies two. Assessment reports three eligible files and 102 potential bytes. |
| IT-164 | Restore the frozen Photos format 8 snapshot after a read-only validation. Check the original version ID, local year and offset, two assets and source identity. The export contains one photo with an associated asset and one asset without a photo. Collection names and receipts are absent. |
| IT-165 | Open a real version 1 checkpoint captured after verified publication in an isolated test. A different scope must be refused without changing the journal. The separate ManagedImportRecoversAcrossProcesses tests cover same-scope retries on either side of commit. |
| IT-166 | Check the current command set, including configuration verbs and the removal of list-sources. Missing source selection and unsupported cleanup apply return 2. A missing input directory returns 1. No working files are created. |

### Compatibility gates for later increments

| Current behavior | Intentional transition and verification |
|---|---|
| 13 application verbs. JSON Lines output and recursive source traversal are the defaults. | Move to 18 verbs. Update scripts and the replay invocation to select JSON and recursion explicitly. Preserve the counts above and source-root-relative provenance. |
| list-sources, copy-photos, cleanup-photos and relocate-photo are public commands. | Replace listing with inspect-configuration, remove standalone copying, rename assessment to list-removable-photos and support batch relocate-photos. Preserve the verified copy mechanism. |
| Local profiles bind names and IDs to folders. A saved root affects offline folder previews too. | Read prior profiles, flag overlaps and require verified adoption for existing unpaired repositories. Never generate an identity automatically on an existing collection. |
| Managed paths contain a year and filename. Imports use extracted capture evidence. | Accept the existing flat layout alongside one optional descriptive folder. Preserve operator evidence and corrected dates across reimport. Validate readers before enabling writes. |
| Format 8 omits the repository GUID, named source definitions and receipts. | Continue reading format 8 without fabricating these fields. Exercise format 9 separately for disaster recovery and independent copies. |
| A root-level journal protects one occurrence. Copying that journal into another scope is unsafe. | Inspect legacy state before using the new administrative directory. Preserve unresolved checkpoints and block conflicting writes. Test cancellation (3) and unresolved recovery (4). |
| An extra verified copy alone causes check-photos to return 1, including after relocation. | Report it as a warning with exit 0 only when the registered original verifies and no errors remain. Keep missing or damaged originals as errors. |

A test asserting an intentionally changed interface must be updated with the responsible increment. Retain the old fixture inputs and underlying preservation checks. Automated results are separate from operator acceptance.
