# Requirements specification

The [use case model](use-cases.md) organizes functional scope. This specification records proposed product intent separately from observed behavior. **Proposed** items need human review. **Approved** items cite an explicit decision or the baseline request. Implementation and coverage evidence are tracked separately in the [traceability matrix](../_generated/traceability.md).

FURPS++ classifies functionality (including business rules and security), usability, reliability, performance, supportability and additional design, implementation, interface or physical constraints. Engineering-process requirements are listed separately. This baseline sets no performance, availability or resource targets. It establishes no standalone usability targets.

## Functionality

### FR-001 Initialize local storage

The operator can initialize an isolated catalog for use. Repeating initialization on an existing catalog preserves its stored Smurfs.

### FR-002 Create a Smurf

The operator can submit a valid Smurf name and, in the WebClient, health and optional birthday, infection status, and gender and receive confirmation that the Smurf was stored and is available in a later session.

### FR-003 List Smurfs

The operator can request a one-based page of stored Smurfs and see the matching rows and the filtered row count. A positive page beyond the available rows shows an empty result.

### FR-004 Validate a proposed Smurf name

The system rejects whitespace-only names and names longer than 20 characters, identifies the reason, and adds no Smurf for a rejected request. The proposed boundary comes from the current domain policy and needs approval as product intent.

### FR-005 Edit a Smurf

The operator can change an existing Smurf's name, health, birthday, infection status, and gender. Invalid values are reported without committing changes. The identifier, creation timestamp, and relationships are preserved.

### FR-006 Delete a Smurf

The operator can delete a selected Smurf. Deletion preserves other Smurfs and related Pet and Village records. A missing identifier is reported.

### FR-007 Filter the catalog

The operator can filter names by case-insensitive literal substring and choose any combination of infected, not infected, and unknown states. Filters combine before counting and paging. Blank name input and no selected infection states include all values.

### FR-008 Order the catalog by name or creation time

The operator can select name ascending or newest first. Ordering applies before paging, with the identifier resolving ties. Each Smurf has a required UTC creation timestamp assigned by the application and preserved by editing. Historical backfill values are documented implementation data.

### FR-009 Inspect a Smurf

The operator can retrieve a selected Smurf's current details, including unknown optional values, and receives a not-found result for a missing identifier.

### FR-010 Authenticate API access

A user can register or sign in to obtain access to protected Smurf API operations. Missing or invalid authentication is rejected. This describes the current local JWT baseline; production authentication policy remains subject to review.

### FR-011 Create an Encyclopedia person

An authenticated API caller can create a person and its initial version together and receive the new person identifier after the commit. The initial version defaults to today's UTC calendar date when no validity start is supplied. The system rejects an end date before the start date.

**Approved** by the request to support creating a new person from Smurfs.API.

### FR-012 List Encyclopedia people

An authenticated API caller can retrieve one page of people, filter by name, and order by name or creation time. The API returns pagination metadata for the filtered list.

### FR-013 Inspect an Encyclopedia person

An authenticated API caller can retrieve a person's selected Encyclopedia profile by ID and receives a not-found response when no profile is available.

### FR-014 Import Encyclopedia people

An authenticated API caller can preview and import a legacy JSON dataset. Each new source record creates a person and its first version in a single batch commit. Validation failures leave storage unchanged, and reruns identify previously imported records.

### FR-015 Delete an Encyclopedia person

An authenticated API caller can hide an Encyclopedia person from ordinary reads while retaining their versions and import identity. Deletion also hides relations whose current assertions involve that person. Repeated deletion preserves the original deletion timestamp. A missing identity is reported.

### FR-016 Read Encyclopedia people as of two times

An authenticated API caller can supply a valid date and knowledge instant independently, or use the current UTC date and instant as defaults. The API derives lifespan windows from versions visible at the knowledge instant and returns any profiles applicable on the requested date. The default page includes people within their derived lifespan window. Rows use the flat person format. The WebClient person details view lets the caller select the valid date and uses current recorded knowledge.

### FR-017 Clear Encyclopedia

An authenticated API caller can permanently remove People, Glossary, Places, Photos or all four in one operation, including archived versions and soft-deleted identities. Photos includes receipts, source definitions and repository identity. Files and machine settings survive. A failed clear preserves all rows. Other AppData models, Identity, and migration history remain available.

### FR-018 Create a person relation

An authenticated API caller can record a directional relation between two active Encyclopedia people with optional validity dates. The API saves a stable identity and its first recorded assertion in one transaction.

### FR-019 Read a person's relations

An authenticated API caller can retrieve relations for a person as either participant at independent valid and knowledge times. The result preserves direction and known validity boundaries and includes each matching relation once.

### FR-020 Schedule a prospective person update

An authenticated API caller can record a replacement profile strictly inside the person's latest non-superseded validity interval with an effective date on or before today in UTC. Historical knowledge snapshots and unaffected validity intervals are preserved. A stale archive ID cannot overwrite a more recent assertion.

### FR-021 Correct a person profile retroactively

An authenticated API caller can replace a person's profile over a validity interval without introducing a gap. A caller can also replace a selected version and change the outer dates, provided the resulting timeline is continuous. Lifespan bounds apply to every current version, and earlier recording snapshots remain queryable.

### FR-022 List current person versions

An authenticated API caller can retrieve the non-superseded timeline for an active person in ascending validity-start order, including each version's profile, archive ID and recording timestamp.

### FR-023 Export the Encyclopedia dataset

The authenticated HTTP API shall download one versioned JSON snapshot containing people and relations, glossary terms, places, Photos (registrations, assets and import sources) or all four collections, with all selected versions, including deleted identities and superseded versions. The export shall preserve original keys, field values, and temporal bounds.

### FR-024 Restore a native Encyclopedia export

The authenticated HTTP API shall validate native export files in a dry run by default. An explicit restore shall preserve all exported catalog data and version history subject to the selected pairing policy in one transaction and shall require an empty selected scope and a matching backup. Photos and Entire require a [restore purpose](../behavioral/http-api.md#photo-catalog-recovery). Only disaster recovery can reinstate the original pairing.

### FR-025 Check current Encyclopedia data

An authenticated operator can check current People, Glossary, Places or Photos data separately or together against business rules without changing any rows. The report identifies affected records and intervals and links to the relevant WebClient views when available.


### FR-026 Create a glossary term

An authenticated operator can create a term with a nonblank name and optional description, category and source. The system records the identity and initial version together at the same UTC instant and returns the term ID.

### FR-027 List glossary terms

An authenticated operator can page through glossary terms visible at a chosen knowledge instant, filter by name and order by name or creation time. The page metadata describes the filtered result.

### FR-028 Read a glossary term

An authenticated operator can retrieve a term by its stable identifier at the current or a specified knowledge instant. The result matches the version visible in the glossary at that instant.

### FR-029 Update a glossary term

An authenticated operator can s’s name and description using the current archive ID. The update preserves the term ID and previous knowledge snapshots. Stale or unchanged submissions create no versions. For a managed original, the operator can add, rename or explicitly clear one descriptive folder without moving files. Changing the date alone retains the folder.

### FR-030 Delete a glossary term

An authenticated operator can soft-delete a term by ID. The system hides the term from current reads and preserves its recorded history. Repeated deletion preserves the original deletion instant.

### FR-031 Create a place

An authenticated operator can create a place with a nonblank name and optional latitude and longitude. The system commits the place and its first recorded version together and returns the stable place ID.

### FR-032 List places

An authenticated operator can page through places visible at a chosen knowledge instant, filter by name and order by name or creation time. The page metadata describes the filtered result.

### FR-033 Read a place

An authenticated operator can retrieve a place by its stable identifier at the current or a specified knowledge instant. The result matches the version visible in the places list at that instant.

### FR-034 Update a place

An authenticated operator can replace a place’s name and coordinates using the current archive ID. The update preserves the place ID and previous knowledge snapshots. Stale or unchanged submissions create no versions. For a managed original, the operator can add, rename or explicitly clear one descriptive folder without moving files. Changing the date alone retains the folder.

### FR-035 Delete a place

An authenticated operator can soft-delete a place by ID. The system hides the place from current reads and preserves its recorded history. Repeated deletion preserves the original deletion instant.

### FR-036 Create a term relation

An authenticated operator can record a directed relationship between two distinct active terms. The system commits the relationship and its first assertion together and returns both identifiers.

### FR-037 Read term relations

An authenticated operator can page through incoming and outgoing relations of a term. Each result preserves direction and shows the assertion and both names at the same knowledge instant.

### FR-038 Revise a term relation

An authenticated operator can revise the description of a term relation using its current archive ID. The system preserves the relation ID, participants, direction and prior assertions and rejects stale revisions.

### FR-039 Delete a term relation

An authenticated operator can soft-delete a term relation by ID. The system preserves both terms and all recorded assertions. Repeated deletion preserves the first deletion instant.

### FR-040 Import a legacy glossary

An authenticated operator can preview and atomically import legacy terms and directed associations. The API reports invalid references and preserves existing versions and deletions on repeat imports from the same source.

### FR-041 Create a photo

An authenticated operator can register a photo by file path with optional metadata. The system commits the photo and its first recorded version together and returns the stable photo identifier.

### FR-042 List photos

An authenticated operator can page through photos at a selected knowledge instant, filter by file path, title, capture category and possible or definite capture period, and order by path or creation time. Page counts reflect the filtered result. Current knowledge can be restricted to managed photos whose registered directory differs from the accepted year and optional descriptive folder.

### FR-043 Read a photo

An authenticated operator can retrieve one photo by its stable identifier at the current or a specified knowledge instant. The result matches the version visible in the photo list at that instant.

### FR-044 Update a photo

An authenticated operator can replace a photo file path and metadata using the current archive ID. The system preserves the stable photo ID and earlier knowledge snapshots. Stale or unchanged submissions create no versions. For a managed original, the operator can add, rename or explicitly clear one descriptive folder without moving files. Changing the date alone retains the folder.

### FR-045 Delete a photo

An authenticated operator can soft-delete a photo by its stable ID. The system preserves the image file, earlier versions and the first deletion instant.

### FR-046 Explore places and photos on a map

An authenticated operator can independently show places and photos with coordinates, filter by name, apply a shared knowledge instant and open details without losing the map view.

## Managed family photos

Phase 1 records intended behavior only. See [ADR 0003](../decisions/0003-photo-management.md) for owner decisions and open design questions. The existing registration features remain unchanged. The [offline inventory](../behavioral/api-console.md#offline-photo-inventory) implements FR-047, metadata reading from FR-048, exact duplicate detection from FR-049 and destination previews from FR-050. Further capabilities are planned in small increments.

### FR-047 Inventory a local photo collection

Offline inventory, managed import and source cleanup assessment process direct files by default. Allow an optional relative child directory and explicit recursion. Reject traversal, rooted child paths and linked escapes. Keep occurrence paths relative to the original source root for every selection. Report relative paths, sizes and failures without changing input files, managed storage or registrations. Continue past inaccessible entries. Provide a concise text preview and complete Excel-compatible CSV and JSON Lines reports. Separate progress and diagnostics from data. Preserve registered placements and distinguish supplied, embedded and catalog evidence.

### FR-048 Extract metadata and estimate capture year

Report available original name, format, size, dimensions, camera, orientation, local capture time, offset and coordinates. Preserve raw evidence separately from corrections. Allow missing metadata and partial dates. Distinguish digitization from capture. Never invent precision or treat folder names as confirmed facts.

The [uncertain date value](../structural/index.md#uncertain-calendar-dates) supports partial dates and explicit uncertainty bounds in the domain. [Photo API operations](../behavioral/http-api.md#record-and-correct-uncertain-capture-dates), photo versions and [native backups](../behavioral/http-api.md#calendar-dates-in-native-backups) preserve the accepted calendar value separately from import metadata.

### FR-049 Detect duplicates and retain provenance

Keep catalog source IDs stable through local folder changes, renames and reconnection. Reject equal or nested source folders in either direction. Report existing conflicts without discarding bindings. Block affected imports and cleanup until corrected. Allow no default. Show effective configuration and credential presence without secrets. Local reset affects only the selected endpoint and preserves login, files, catalog and history.

Group identical original bytes by full SHA-256 across paths. Store one verified copy and retain each distinct source occurrence with source identity, original relative path, filename and import time. Repeating the same occurrence adds nothing. Preserve distinct edited files. Assess removal only for visible, single-link files with matching provenance and independently verified managed bytes. Report per-directory retained and eligible counts and logical savings. Require complete traversal and eligible contents for whole-directory assessment. Report empty directories separately. Preserve registered roots, suppress recommendations on incomplete assessment and count covered children once. Never delete or infer deletion from absence. Future similarity suggestions require manual review.

### FR-050 Import originals with their filenames

Require one shared repository GUID per database and managed root. Authenticate initialization of an empty pair. Resume incomplete setup with its original GUID. Verify the marker on reconnect and before managed operations, including root overrides. Reject mismatches without replacing either identity. Allow explicit adoption only after complete verification of legacy originals.

For new originals accept an optional year from 0001 through 9999, one descriptive folder and independent free-text dating evidence. Keep matching precision. For conflicting dates warn and use the supplied year alone while preserving the original evidence. Do not change an existing registration when adding provenance.

Preview destinations and import by verified copy through authenticated managed import. Check capacity for distinct missing originals before publication. Block known shortages and warn if capacity is unavailable. Report physical copies, new photos, provenance and recovered work separately. Use the accepted capture year or UnknownYear. Preserve original names and extensions. On a collision with different bytes, suffix the incoming stem with checksum characters and extend as needed. Never overwrite another image. Report successes, duplicates, uncertain metadata and failures.

### FR-051 Correct metadata and reconcile locations

Keep a stable photo identity through corrections. Preserve earlier knowledge and original bytes. Preview all pending moves by default. Allow selection by asset or by current year, target year and exact current managed directory. Apply only on explicit request. Verify both locations and guard each switch by the live version. Isolate preflight exclusions, stop after uncertain writes and reconcile the checkpoint before rebuilding the selection. After confirming the switch, recheck ownership and bytes before retiring the superseded registered file. Checkpoint retirement. Remove only empty previous year and descriptive directories and warn on failure. Show pending placement separately from actual location. Historical views must continue to resolve the asset.

Preview bulk edits against the selected archives. Apply an approved review atomically, preserve protected metadata and replay identical operations without duplicate versions. Group managed photos by expected placement. Recheck whole-folder membership and require confirmation for a merge. See [bulk operations](../behavioral/http-api.md#bulk-photo-operations).

### FR-052 Associate photographs with the family catalog

Associate a photograph with multiple people, places and eventually events without copying files. Preserve changes to associations over time. Changes to a single scope must not silently break links to another scope.

### FR-053 Deliver private photographs

When hosted image delivery is introduced, authorize access to originals and derivatives. Allow the WebClient to display previews without changing originals. Keep credentials private. Deny unauthorized requests and avoid permanent public URLs.

### FR-054 Export a portable family archive

Produce a copyable year-based tree of original files with documented relative links, identifiers, descriptive metadata and named associations. Family members can browse it offline without Smurfs, a database or specialist tools. Preserve the context of earlier corrections in the archival metadata.

## Non-functional requirements

### Reliability

#### RR-001 Reject invalid paging inputs

The system reports an input error for nonpositive page numbers or page sizes and lets the operator retry with valid values.

#### RR-002 Recover interrupted photo operations

Allow [read-only recovery inspection](../behavioral/api-console.md#inspect-recovery) between files and during an interrupted registration. Preserve original options without credentials. Verify receipts on request, protect legacy checkpoints and exclude concurrent writers across versions. Leave migration sources intact. Verify copies before success. Support cancellation, restart and reconciliation after local or remote failure without losing bytes, duplicating registrations or silently breaking references. Deletion and clearing never purge files automatically.

#### RR-003 Verify and recover the family archive

Report missing, misplaced, changed and inaccessible originals as errors. Warn about duplicates and unknown files without modifying them. A duplicate requires independent verification of the registered path and a complete scan before manual removal can be considered. Identify administrative and temporary artifacts separately. Recover a matched database and repository from independent backups and verify hashes and references. Retain a separately browsable family copy. Synchronization alone is insufficient.

### Supportability

#### Diagnosability

##### SR-001 Diagnose failures after exit

After a startup failure or an unexpected application request failure in the console or WPF frontend, a maintainer must be able to read a local diagnostic record after the process exits. The record must identify the frontend, the time of the failure, and the failed startup or application operation, and include exception details when available.

**Approved** by the request to add Diagnosability to the requirements baseline. See the [logging design](../structural/index.md#application-logging) and [manual acceptance case](../testing/acceptance.md#at-007-diagnose-frontend-failures-after-exit).

#### Scriptability

##### SR-002 Run CLI operations from scripts

The console clients execute one requested catalog operation per process with consistent create/list names and options. Catalog commands take arguments and an existing login or explicit token without interactive prompts. They report success/failure through exit codes, results through stdout, and diagnostics through stderr. A user can authenticate once and run several API-console processes without repeating login while the saved token remains valid.

**Approved** by the request to align both console UXs, retain login between processes, and support repeated script calls. No execution-time threshold is specified. See [API command behavior](../behavioral/api-console.md#saved-login-and-script-authentication).

## Additional constraints

### CR-001 Optional Village membership

A Smurf belongs to at most one Village and may belong to none. Domain navigation goes from Village to Smurfs. The approved relationship is recorded in [ADR 0001](../decisions/0001-village-membership.md). The current CLR collection can represent conflicting membership before persistence, so review enforcement separately.

### CR-002 Restrict deletion of a referenced Pet

The app-data database rejects deletion while stored Smurf references to the Pet remain. EF can clear optional references on tracked Smurfs before deletion. See the approved mapping and scope in [ADR 0002](../decisions/0002-pet-configuration.md).

### CR-003 Separate local ingestion from hosted registration

Use Smurfs.UI.Console.API for local ingestion and the authenticated API for registration changes. The WebClient manages metadata. Keep original bytes outside the database and hosted application filesystem. Use configurable storage and relative references. Local originals are authoritative initially. Defer external storage.

## Engineering process

### ER-001 Validate traceability on documentation builds

The supported documentation build entry points validate requirement and evidence references and generate a reviewable traceability matrix. Incomplete implementation or test coverage is reported as a gap.

## Decisions for review

Confirm the three console goals, whether explicit initialization is an operator responsibility, the name limit and whitespace policy, and the intended paging contract. Current defaults, ordering, health zero and demo seeding are implementation observations. Decide separately whether those details should become requirements. Village membership and shared Pet relationships exist in the domain and persistence model. The console exposes no Village, Pet or association management workflow, and no user-facing requirement for one has been approved.

FR-005 through FR-010 capture implemented behavior for review and remain Proposed in the traceability matrix. Their addition does not record a formal acceptance decision. Client-specific behavior and current test coverage are linked separately.
