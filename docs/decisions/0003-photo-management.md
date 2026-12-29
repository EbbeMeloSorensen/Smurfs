# ADR 0003: Local photo ingestion and a portable family archive

Status: Proposed for review. The owner selected the client, local repository and filename policy. Detailed design and acceptance remain open.

Date: 2026-12-22

## Context

The family needs to preserve original photographs and their meaning even after Smurfs is retired. The existing Images tree and its synchronized copy may contain duplicates, misfiled photographs and useful event names. Neither copy is a migration target.

**Implemented today.** A stable `Photo` has transaction-time `PhotoVersion` records. The API accepts a required file path and optional metadata including a hash, local camera time, offset and coordinates. The WebClient edits registrations and plots coordinates. Native format 9 preserves source definitions, receipts, repository identity, desired folders, registrations, historical capture dates and evidence, managed asset links and import provenance. It contains no image bytes. Check data validates registrations. Deleting a registration or clearing Photos leaves files alone. The API console now also supports [offline inventory](../behavioral/api-console.md#offline-photo-inventory). Verified copying and managed import are available through separate commands.

## Options

| Approach | Trade-off |
| --- | --- |
| Browser upload for the first migration | Requires transferring originals to a server and provisioning storage before the family can organize the local collection. |
| Direct database access from the local console | Couples the importer to the deployed database and bypasses API authorization and business rules. |
| Local API console and hosted catalog | Keeps bulk file work local and reuses authenticated API access. Requires explicit recovery when a local operation and an API request finish separately. |

## Storage and client responsibilities

![Proposed photo deployment and data flows](../_generated/diagrams/structural/diagrams/photo-management-proposal.svg)

[Editable deployment diagram](../structural/diagrams/photo-management-proposal.puml)

- The owner chose `Smurfs.UI.Console.API` for local ingestion. It reads the source tree or inbox, coordinates local file operations and uses `Smurfs.Persistence.API` to communicate with `Smurfs.API`. Offline inventory needs neither login nor server initialization. Authenticated changes use the existing API credential flow. No direct database access from the importer.
- The API enforces authorization, registration identity, uniqueness and history. The relational database holds metadata, provenance, references and associations. Local file inspection and reusable metadata extraction belong behind infrastructure interfaces. The [inventory implementation](../structural/index.md#offline-photo-inventory) uses application-owned interfaces. Smurfs.Infrastructure.Photos implements filesystem access and isolates MetadataExtractor from the use case and command.
- The WebClient may run on Heroku and manage remote registrations. Neither it nor a hosted API can resolve a path on the owner's PC. Until an authorized delivery mechanism exists, the hosted UI can show metadata and map positions only. No local file server, public share or persistent dyno storage is assumed.
- The local repository is authoritative for original bytes. Configure its root locally. Only the importer writes managed originals. Family members contribute through an inbox. Keep the migration source separate and exclude managed output from scans. Validate that resolved destinations stay under the configured root, including through filesystem links.
- A future storage adapter can serve private previews or originals. Decide authority, synchronization direction and recovery before enabling another writer. Authorize each retrieval, keep provider credentials out of clients and treat any signed link as temporary. Review family names, GPS and source paths before sharing exports.

## Identity and placement

**Implemented in increment 4a.** The [asset and source occurrence classes](../structural/index.md#photo-assets-and-import-provenance) represent original files and their provenance in memory. Increment 4b adds an optional link from a photo version to an asset in memory. Increment 4c adds [EF Core storage](../structural/index.md#photo-asset-storage) for assets, occurrences and optional version links. Increment 4d adds the [asset and provenance repository](../structural/index.md#photo-asset-repository). Increment 4f adds [authenticated read-only asset and source queries](../behavioral/http-api.md#look-up-managed-photo-assets) through the API client. Managed import remains a separate step.

**Proposed model.** Keep `Photo.Id` stable. A photo version records accepted knowledge and refers to a stable asset. The asset identifies immutable bytes by their full SHA-256 and holds a current repository-relative location. A move changes location without replacing bytes or invalidating historical views. Store the original extracted values separately from corrections. Capture time is descriptive metadata, independent of transaction time. No valid-time intervals are proposed.

One asset can have many source occurrences. A candidate occurrence key combines source identity, normalized relative path and checksum. Repeating an unchanged source adds nothing. Different bytes at the same path constitute a new occurrence. A moved or renamed source can contribute additional provenance. Detect equal bytes across the repository. Never merge existing photo identities solely on a hash supplied in an old registration. Re-encoded or edited files remain separate assets.

**Owner decision.** Keep the original filename and extension. Under `Originals/2024/`, the first `IMG_1234.jpg` keeps its name. For different bytes with the same destination name, try `IMG_1234_a7f3b812.jpg` and extend the checksum suffix if necessary. Check the actual destination without overwriting it. Record both original names. Do not rename an existing file to accommodate an arrival.

Use the accepted local capture year. A known year with no month still qualifies. Conflicting evidence or a range spanning years goes to `Originals/UnknownYear/` until resolved. A scan made in 2024 of a 1965 print has two distinct dates. Folder names, scan dates and file timestamps are evidence only. A 1975 to 1973 correction changes the desired directory while the current location remains usable pending local reconciliation.

## Consistency and recovery

Increment 4g implements the [registration and outcome lookup](../behavioral/http-api.md#register-a-managed-original) in step 3. The server persists an operation receipt with the registration. The caller owns the operation ID and retains the command until it resolves the result. Receipts are operational data outside the portable and native JSON formats. Clearing the photo scope ends the retry window.

Managed import coordinates local publication and API registration. Only managed import can publish originals from a source collection.

1. Inventory, check for existing bytes and plan the destination. Verify that an existing registered asset is present before declaring success. Report missing or mismatched content for reconciliation.
2. Keep recoverable progress locally. Stage a copy, verify its full checksum against the inventoried bytes and publish without overwriting another file. Stop and report if the source changed.
3. Register the asset, photo and provenance together through the API. Enforce uniqueness server-side even if two clients checked simultaneously. On timeout, resolve the prior outcome by stable operation identity before retrying. Never blindly replay a create request.
4. Increment 5f implements [verified relocation](../behavioral/api-console.md#relocate-a-photo-original). For relocation, verify the destination before switching the registered path. Retain the previous copy until the switch is confirmed. Report leftovers for review. No automatic purge. A failure at any boundary must leave a verified copy or the untouched source and a recoverable discrepancy.

Existing **Check data** remains a database check. Increment 5g exposes [managed details and provenance](../behavioral/http-api.md#inspect-a-managed-photo) in the WebClient using database records only. Increment 5e adds a [read-only integrity check](../behavioral/api-console.md#check-photo-repository-integrity) against the full asset manifest. It flags missing, changed, misplaced, duplicate and unregistered files. Existing **Clear Photos** must never purge managed files. Decide how to retain or recover the asset inventory and handle cross-scope references before extending clear operations.

## Consequences and validation

The [requirements](../requirements/index.md#managed-family-photos), [use cases](../requirements/use-cases.md#uc-044-inventory-a-photo-collection) and [planned checks](../testing/acceptance.md#at-014-inventory-without-writes) describe intended behavior. Phase 1 changes no runtime contracts, commands, projects, database tables or export formats.

| Small increment | Observable result and stopping point |
| --- | --- |
| 1. Offline inventory | Enumerate a disposable nested tree and report relative paths, sizes and read failures. No parsing, hashing, API calls or writes to the tree. |
| 2. Metadata | Add the reader and report available fields, uncertainty and unsupported files. Keep unreadable metadata distinct from unreadable bytes. |
| 3. Duplicate preview | Add streaming SHA-256, duplicate groups and suggested paths. Review a dry run before introducing any persistent state. |
| 4. Registration design | Review identity, existing registration migration and restore compatibility. Then implement domain, persistence and API changes separately with tests. |
| 5. Verified local import | Exercise copying, registration, interruption and retries on fixtures. Add integrity checking before relocation. |
| Later increments | Add associations, portable family export and private delivery independently. Defer visual similarity review and optional cloud originals. |

Review each increment with its own tests and client-specific behavior diagrams before expanding scope. The default inventory implements increments 1 through 3 against an empty destination. Increment 4h adds an opt-in [repository preview](../behavioral/api-console.md#repository-inventory) using authenticated lookups. Increment 5a adds [read-only local checks](../behavioral/api-console.md#local-photo-repository) for configured destinations and registered originals. Increment 5b introduced verified copying. P09 retired the standalone verb and retained verified staging within managed import. Increment 5c adds [managed photo import](../behavioral/api-console.md#managed-photo-import) with receipt checks and verified retries. Increment 5d adds [durable recovery](../behavioral/api-console.md#recover-an-interrupted-import) with one pending occurrence per repository, verified restart and receipt resolution.

## Review

Owner direction recorded on 2026-12-22 in the photo planning conversation. The owner requested small steps, original filenames, a local repository, API console ingestion and deferred storage provider integration. This records direction without claiming formal acceptance of the full proposal.

Before schema work, decide how to represent date precision, source identity, case and path normalization, edited variants, existing registrations with no accessible file, and re-import after soft deletion. Increment 4e keeps both the historical registration path and optional asset ID in native format 7. Photos and Entire each contain the full asset and source collections. Prefer cross-scope links in Entire Encyclopedia and resolved names in the portable family export. CSV, sidecars and offline HTML are candidates. Provider, preview sizes and repository identifiers remain open. Managed imports take an exclusive local repository lock. The journal binds recovery to the configured endpoint and local directories.

## Named photo sources

Keep collection identity stable across folder moves. The catalog owns case-insensitive names. Each importing computer chooses its own paths. Verify the saved name and ID before named preview or import so switching catalogs cannot silently change provenance. Naming an existing ID leaves all occurrences intact.

## Source cleanup assessment

Preserve import provenance independently of current source availability. Increment 5i estimates savings only for recorded source occurrences with verified managed originals. No disposition is inferred from absence. No deletion command or cleanup history is introduced.

## Calendar uncertainty

Increment 6a introduces [UncertainDate](../structural/index.md#uncertain-calendar-dates) for calendar evidence. A supplied period and an estimate with the same possible days remain distinguishable. Operators may specify plausible limits without a system-defined tolerance. Increment 6b [persists the calendar value](../structural/index.md#photo-capture-date-storage) with each photo version and preserves local time, offset, evidence and history in format 8. Increment 6c exposes the [calendar value and evidence](../behavioral/http-api.md#record-and-correct-uncertain-capture-dates) on photo writes and historical reads. Increment 6d uses the [confirmed year](../behavioral/api-console.md#confirmed-capture-year) from source evidence for new originals and accepted catalog dates for relocation. The WebClient records the accepted precision, limits and dating evidence on the photo version.
