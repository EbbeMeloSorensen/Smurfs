# Use case model

![Smurfs operator use cases](../_generated/diagrams/requirements/diagrams/use-cases.svg)

[PlantUML source](diagrams/use-cases.puml) · [Use case to requirement mapping](../_generated/traceability.md#use-case-to-requirement)

The catalog operator is the external actor. These specifications describe the current catalog goals for requirements review. Console initialization is explicit; desktop and API startup also initialize their configured stores. Console and WPF create named Smurfs, while the WebClient supplies the richer create fields. The HTTP API and WebClient implement detail, edit, and delete workflows. Existing approval states remain in the [traceability matrix](../_generated/traceability.md).

## UC-001 Initialize local storage

- **Purpose and actor** — The catalog operator prepares local storage for use.
- **Preconditions** — The operator can write to the chosen storage location.
- **Trigger** — The operator requests initialization.
- **Main success scenario** — The operator requests setup. The system prepares storage and confirms readiness.
- **Alternatives and exceptions** — Existing storage is brought into a usable state while preserving saved Smurfs. If setup fails, the system reports the error and the operator can retry after correcting the cause.
- **Postconditions** — On success the catalog can accept later create and list requests.
- **Requirements** — See the [UC-001 mapping](../_generated/traceability.md#uc-001).

## UC-002 Create a Smurf

- **Purpose and actor** — The catalog operator records a named Smurf.
- **Preconditions** — Storage can accept writes locally or through an authenticated HTTP connection.
- **Trigger** — The operator supplies a proposed name and requests creation.
- **Main success scenario** — The system checks the name, saves the Smurf and confirms creation.
- **Alternatives and exceptions** — The system explains why an invalid name was rejected and does not add a Smurf. A storage failure is reported without confirming creation.
- **Postconditions** — A successfully created Smurf is available to a later request.
- **Requirements** — See the [UC-002 mapping](../_generated/traceability.md#uc-002).

## UC-003 List Smurfs

- **Purpose and actor** — The catalog operator reviews stored Smurfs.
- **Preconditions** — Storage is readable locally or through an authenticated HTTP connection.
- **Trigger** — The operator requests a page.
- **Main success scenario** — The system applies selected name/infection filters and ordering, then presents the requested page and matching row count where the client exposes it.
- **Alternatives and exceptions** — A page past the available rows is empty. Nonpositive paging inputs produce an input error and can be corrected. A storage failure is reported.
- **Postconditions** — The request does not change stored Smurfs.
- **Requirements** — See the [UC-003 mapping](../_generated/traceability.md#uc-003).

The console accepts explicit page numbers and sizes and reports the total row count. WPF starts at page 1 and lets the operator step through adjacent pages of 25 rows. WPF displays the current page and number of pages. Direct page entry, page-size selection and the total row count are available in the console. WPF prevents out-of-bound navigation through its controls. These are current client behaviors. The proposed requirements above retain their existing scope and status.

Avalonia and WinForms use the shared desktop paging view model. The [HTTP API](../behavioral/http-api.md#list-smurfs) realizes UC-003 through an authenticated GET and returns totals in the pagination header.

## UC-004 Inspect a Smurf

- **Actor and goal** — The operator opens a selected Smurf's details.
- **Preconditions** — Storage is readable; HTTP access is authenticated.
- **Scenario** — Select a Smurf or open its detail URL. The system returns its current scalar values and represents unknown values explicitly.
- **Exceptions** — A missing identifier is reported as not found. Retrieval failures are reported.
- **Postconditions** — Stored data is unchanged.
- **Requirements** — See the [UC-004 mapping](../_generated/traceability.md#uc-004).

## UC-005 Edit a Smurf

- **Actor and goal** — The operator corrects an existing Smurf's details.
- **Preconditions** — The Smurf exists and the HTTP caller is authenticated.
- **Scenario** — Open Edit, change values, and save. The system validates and commits them, then shows updated details.
- **Exceptions** — Cancel leaves storage unchanged. Invalid input or a save failure keeps the draft available for correction or retry. A missing Smurf is reported.
- **Postconditions** — A successful edit persists the editable values while preserving creation time and relationships.
- **Requirements** — See the [UC-005 mapping](../_generated/traceability.md#uc-005).

## UC-006 Delete a Smurf

- **Actor and goal** — The operator removes a selected Smurf.
- **Preconditions** — The HTTP caller is authenticated.
- **Scenario** — Select Delete and confirm. The system removes the Smurf and returns to the overview.
- **Exceptions** — Declining confirmation leaves it unchanged. A missing identifier or storage failure is reported.
- **Postconditions** — Successful deletion removes only the selected Smurf.
- **Requirements** — See the [UC-006 mapping](../_generated/traceability.md#uc-006).

## UC-007 Authenticate API access

- **Actor and goal** — The user obtains access to the protected API.
- **Scenario** — Register an account or submit valid email/password credentials. The system returns account information and a bearer token. The client attaches that token to protected requests.
- **Exceptions** — Invalid credentials return 401. Registration errors are reported. Missing or invalid tokens prevent protected requests.
- **Postconditions** — Valid authentication permits access according to the current API policy.
- **Requirements** — See the [UC-007 mapping](../_generated/traceability.md#uc-007).

The client-side logout removes its stored token; API-console logout removes only the configured endpoint entry. Neither this action nor clearing a browser session revokes an already issued server JWT. Production token lifecycle, authorization roles, and account policies are review items rather than new acceptance claims.

The separate API console realizes UC-007 through login/logout with endpoint-scoped saved tokens, UC-003 through explicit page/size options, and UC-002 through a name option. Each invocation executes one operation and exits. Catalog commands never prompt; scripts can supply a token override. It does not expose registration, edit/delete, filters, or sorting controls. The API validates and commits creation; the client does not automatically retry an unconfirmed create.

## UC-008 Create an Encyclopedia person

- **Actor and goal** — An authenticated operator creates an Encyclopedia person through the API or **Create person** in the WebClient.
- **Scenario** — Enter the initial profile. The WebClient starts with the basic fields and offers additional details and validity dates. A blank start uses today's UTC date and a blank end is open-ended. The API saves the person and initial version together. After creating a profile with a finite end, the WebClient returns to the previous People list date and filters.
- **Exceptions** — An invalid interval or lifespan bound prevents creation. Either bound may be unknown. A supplied birth bound must fall within the initial interval. A supplied death bound must also fall within the interval and may equal its end.
- **Requirements** — See the [UC-008 mapping](../_generated/traceability.md#uc-008).

## UC-009 List Encyclopedia people

- **Actor and goal** — An authenticated operator browses and searches the People list.
- **Scenario** — Search by a substring of the full name and sort by full name or newest first. The WebClient applies the selected settings together, restarts at the first page, and loads additional pages while scrolling. **Include dead** adds deceased people, displays a deceased indicator, and uses their last recorded profile for name matching and sorting.
- **Exceptions** — Invalid paging or sorting is rejected. A page beyond the available rows is empty.
- **Requirements** — See the [UC-009 mapping](../_generated/traceability.md#uc-009).

## UC-010 Inspect an Encyclopedia person

- **Actor and goal** — An authenticated operator inspects an Encyclopedia person's profile.
- **Scenario** — Open a person from the People list to inspect their profile on its applied **Valid on** date. Details can change the valid date while retaining the selected knowledge instant. **Back to People** restores the list's dates and filters.
- **Deceased person** — If the person had already died by **Valid on**, details shows their last recorded profile with an explanation and retains the selected date. It shows the exact **Date of death** when known and omits **Age**.
- **Lifespan display** — A birth bound matching the first visible interval's start is shown as **Date of birth**. A death bound matching the last visible interval's finite end is shown as **Date of death** on or after that date. Other supplied bounds retain their approximate labels. An exact birth date supports **Age** in completed years when **Valid on** falls within the person's lifespan.
- **Exceptions** — An unknown person or unavailable profile returns not found from the API. The WebClient displays that no profile is available when it cannot show one on the selected date.
- **Requirements** — See the [UC-010 mapping](../_generated/traceability.md#uc-010).

## UC-011 Import Encyclopedia people

- **Actor and goal** — An authenticated operator imports a legacy dataset of people and their directed associations.
- **Scenario** — Preview a JSON object with people and associations, or a people-only JSON array, using a stable source name. Review the report and submit the same file with commit enabled. Association participant IDs resolve to the people in the supplied dataset.
- **Exceptions** — Invalid input prevents all writes. Reruns skip previously imported identities and report changed person records. A concurrent identity conflict rolls back the competing commit.
- **Requirements** — See the [UC-011 mapping](../_generated/traceability.md#uc-011).

## UC-012 Delete an Encyclopedia person

- **Actor and goal** — An authenticated API caller removes a person from ordinary reads.
- **Scenario** — Submit the local person ID. The API records one deletion timestamp for the person and their active relations, then returns confirmation. It preserves versions and import identity.
- **Exceptions** — A repeated request succeeds without changing the timestamp. An unknown ID returns not found.
- **Requirements** — See the [UC-012 mapping](../_generated/traceability.md#uc-012).

## UC-013 Read Encyclopedia people as of two times

- **Actor and goal** — An authenticated operator browses the Encyclopedia at a selected valid date and knowledge instant.
- **Scenario** — Use **Bitemporal view** to select **Valid on** and **Known at**. The defaults are today's UTC date and current knowledge. **Today** resets the valid-date picker. **Historical snapshot** accepts a local date and time. **Search** applies both settings with the list filters. Person details, relations, and lifelines use the selected knowledge instant. Historical WebClient views are read-only.
- **Exceptions** — Invalid parameters are rejected. People before their derived lifespan start are excluded. People on or after their finite lifespan end are included only with **Include dead**. A person inside the derived lifespan may have no profile for a date where the recorded timeline has a gap.
- **Requirements** — See the [UC-013 mapping](../_generated/traceability.md#uc-013).

## UC-014 Clear Encyclopedia

- **Actor and goal** — An authenticated operator permanently clears a selected scope.
- **Scenario** — In **Data tools**, choose People, Glossary, Places, Photos or Entire Encyclopedia. Type the displayed scope-specific phrase and confirm. Clearing removes the selected identities and all history in one transaction, including legacy references for People. Clearing Photos removes receipts, source definitions and pairing while retaining files and local bindings. The selected file remains available for fresh validation.
- **Exceptions** — A database failure rolls back the operation. Clearing an empty dataset succeeds with zero counts.
- **Requirements** — See the [UC-014 mapping](../_generated/traceability.md#uc-014).

## UC-015 Create a person relation

- **Actor and goal** — An authenticated operator records or maintains a relation between two people.
- **Scenario** — Submit the subject, object, description, and any known valid dates. A relation represents one relationship interval. Separate occurrences use separate relations. The API saves the identity and its first version together.
- **Revise** — Use **Edit** to correct the description or validity dates. The replacement keeps the relation ID and becomes its single non-superseded version. Earlier assertions remain available to historical **Known at** queries.
- **Delete** — Use **Delete** and confirm to soft-delete the relation. It disappears from current reads. Historical snapshots before deletion can still show it. Repeating the deletion preserves the original deletion timestamp.
- **Exceptions** — Invalid participants, a blank description, or an invalid date range prevent saving. A stale version prevents revision. An unknown relation cannot be revised or deleted.
- **Requirements** — See the [UC-015 mapping](../_generated/traceability.md#uc-015).

## UC-016 Read a person's relations

- **Actor and goal** — An authenticated operator views a person's relations at a selected valid date and knowledge instant.
- **Scenario** — Open **Relations** in person details to see directional assertions involving that person. **Known at** determines which assertion and participants are visible. **Valid on** includes active and ended relations. It excludes relations whose known start is later and relations where the other person's first visible profile starts later. For a participant who has died by **Valid on**, the list uses the last profile visible at **Known at** for their name. The WebClient labels an ended relation **Ended** from its finite end date and shows that date. The list loads more results as you scroll.
- **Exceptions** — An unknown or hidden person returns not found. A visible person with no matching relations returns an empty list.
- **Requirements** — See the [UC-016 mapping](../_generated/traceability.md#uc-016).

## UC-017 Schedule a prospective person update

- **Actor and goal** — An authenticated operator records a profile change with **Record a change**.
- **Scenario** — Edit at least one profile field and choose an effective date on or before today in UTC, strictly inside the latest version's valid interval. The date must be after a known latest possible birth date and on or before a known earliest possible death date. The new version inherits the lifespan bounds and the previous interval's end. This also allows recording a change for a deceased person when the effective date is eligible.
- **Exceptions** — An invalid date, a date-only update, a missing person, or a stale version prevents the change.
- **Requirements** — See the [UC-017 mapping](../_generated/traceability.md#uc-017).

## UC-018 Correct a person profile retroactively

- **Actor and goal** — An authenticated operator corrects a person's recorded lifeline.
- **Scenario** — Use **Correct history** to replace a selected version, including changes to either outer date. Use **Add version** to add an interval and optionally copy another profile's details. Review the resulting intervals before saving. A blank **Valid to** opens the interval. The API retains coverage outside an added interval and keeps earlier recording history.
- **Lifespan bounds** — A supplied birth bound belongs in the first resulting interval. A supplied death bound belongs in the last resulting interval and may equal its end. Either may be unknown. A changed bound applies across the resulting lifeline.
- **Exceptions** — The WebClient prevents gaps and consecutive versions with identical profile values. The API applies these checks to the reviewed timeline and rejects a save if that timeline changed. A detached addition, invalid bound, or missing person prevents the correction.
- **Requirements** — See the [UC-018 mapping](../_generated/traceability.md#uc-018).

## UC-019 List current person versions

- **Actor and goal** — An authenticated operator reviews a person's lifeline.
- **Scenario** — Open **View lifeline** to see versions in valid-time order. The current view shows non-superseded versions. A historical view shows versions visible at **Known at**, including those superseded later, and is read-only. A row can open its profile at the start of its interval.
- **Exceptions** — A missing person, or one unavailable at the requested knowledge instant, returns not found.
- **Requirements** — See the [UC-019 mapping](../_generated/traceability.md#uc-019).

## UC-020 Export the Encyclopedia dataset

- **Actor and goal** — An authenticated operator downloads the native Encyclopedia dataset.
- **Scenario** — Select **Export JSON** in **Data tools**. The API reads the selected collections in one snapshot and returns versioned, indented JSON with original IDs and temporal fields. It includes soft-deleted identities and superseded versions. Photo backups include managed assets, source occurrences and version links, including original paths and metadata. Format 9 includes source definitions, unnamed IDs, registration receipts, optional pairing and desired folder history. [Choose a restore purpose](../behavioral/http-api.md#photo-catalog-recovery) before executing a photo restore. It preserves calendar precision, bounds, estimates and dating evidence for every photo version. Image files require a separate backup. Identities are ordered by creation time and versions by recording time, oldest first, with IDs resolving ties.
- **Requirements** — See the [UC-020 mapping](../_generated/traceability.md#uc-020).

## UC-021 Restore a native Encyclopedia export

- **Actor and goal** — An authenticated operator restores a native snapshot into an empty target scope.
- **Scenario** — Select a file and run **Validate file** to preview counts and issues. The preview warns when an older combined backup lacks Photos or Places, or when a photo backup predates managed assets and source occurrences. Validate [calendar dates](../behavioral/http-api.md#calendar-dates-in-native-backups) before writing any rows. After a successful dry run, restore the selected collections atomically, preserving IDs and history.
- **Exceptions** — An invalid file or a nonempty target prevents all writes. Changing the selected file or scope, or clearing data, requires validation again. The restore rechecks emptiness and rejects the operation if data was added after validation.
- **Requirements** — See the [UC-021 mapping](../_generated/traceability.md#uc-021).

## UC-022 Check current Encyclopedia data

- **Actor and goal** — An authenticated operator checks the active dataset against current business rules.
- **Scenario** — In **Data tools**, select **Check data** to review counts and findings from a read-only snapshot. The selected scope determines whether the check covers terms and term relations, places, photo registrations, people and person relations, or all four collections. It checks non-superseded versions on active records, including deceased people and past valid-time intervals. Findings identify issues such as lifespan bounds, gaps, overlaps, identical neighboring profiles, and inactive relation participants. Follow available links to inspect affected records.
- **Requirements** — See the [UC-022 mapping](../_generated/traceability.md#uc-022).

## UC-023 Create a glossary term

- **Actor and goal** — An authenticated operator adds a term to the glossary.
- **Scenario** — Submit a name and optional description, category and source. The API commits the term and its first recorded version together and returns the term ID.
- **Exceptions** — Missing, null or blank names and unsupported fields prevent creation.
- **Requirements** — See the [UC-023 mapping](../_generated/traceability.md#uc-023).

## UC-024 List glossary terms

- **Actor and goal** — An authenticated operator browses or searches the glossary.
- **Scenario** — Request a page with optional name, sort order and knowledge instant. The API returns the versions known at that instant and the filtered page counts.
- **Exceptions** — Invalid page or sort parameters prevent the query. No matches or a page beyond the results returns an empty list.
- **Requirements** — See the [UC-024 mapping](../_generated/traceability.md#uc-024).

## UC-025 Read a glossary term

- **Actor and goal** — An authenticated operator inspects a term by ID.
- **Scenario** — Follow the creation response location or use a term ID from the glossary. Supply the same knowledge instant as the list to inspect a historical version.
- **Exceptions** — An unknown term or one outside its recorded lifetime returns not found. An invalid knowledge instant prevents the lookup.
- **Requirements** — See the [UC-025 mapping](../_generated/traceability.md#uc-025).

## UC-026 Update a glossary term

- **Actor and goal** — An authenticated operator changes a glossary entry.
- **Scenario** — Read the term, edit its name, description, category or source and submit the updated content with the archive ID just read. The API records a new version and returns its archive ID.
- **Exceptions** — A stale edit requires reloading the term. Invalid or unchanged data, unknown IDs and deleted terms prevent the update.
- **Requirements** — See the [UC-026 mapping](../_generated/traceability.md#uc-026).

## UC-027 Delete a glossary term

- **Actor and goal** — An authenticated operator removes a term from the current glossary.
- **Scenario** — Submit the stable term ID. The term disappears from current reads and remains available in snapshots from before deletion.
- **Exceptions** — An unknown ID returns not found. Repeating a successful deletion leaves the original timestamp unchanged.
- **Requirements** — See the [UC-027 mapping](../_generated/traceability.md#uc-027).

## UC-028 Create a place

- **Actor and goal** — An authenticated operator adds a place to the Encyclopedia.
- **Scenario** — Submit a name and optional coordinates. The API commits the place and its initial version together and returns the place ID.
- **Exceptions** — Missing or blank names, invalid coordinates and unsupported fields prevent creation.
- **Requirements** — See the [UC-028 mapping](../_generated/traceability.md#uc-028).

## UC-029 List places

- **Actor and goal** — An authenticated operator browses or searches places.
- **Scenario** — Request a page with optional name, sort order and knowledge instant. The API returns the versions known at that instant and the filtered page counts.
- **Exceptions** — Invalid page or sort parameters prevent the query. No matches or a page beyond the results returns an empty list.
- **Requirements** — See the [UC-029 mapping](../_generated/traceability.md#uc-029).

## UC-030 Read a place

- **Actor and goal** — An authenticated operator inspects a place by ID.
- **Scenario** — Follow the creation response location or use a place ID from the places list. Supply the same knowledge instant as the list to inspect a historical version.
- **Exceptions** — An unknown place or one outside its recorded lifetime returns not found. An invalid knowledge instant prevents the lookup.
- **Requirements** — See the [UC-030 mapping](../_generated/traceability.md#uc-030).

## UC-031 Update a place

- **Actor and goal** — An authenticated operator changes a place.
- **Scenario** — Read the place, edit its name or coordinates and submit the full replacement with the archive ID just read. The API records a new version and returns its archive ID.
- **Exceptions** — A stale edit requires reloading the place. Invalid or unchanged data, unknown IDs and deleted places prevent the update.
- **Requirements** — See the [UC-031 mapping](../_generated/traceability.md#uc-031).

## UC-032 Delete a place

- **Actor and goal** — An authenticated operator removes a place from the current places list.
- **Scenario** — Submit the stable place ID. The place disappears from current reads and remains available in snapshots from before deletion.
- **Exceptions** — An unknown ID returns not found. Repeating a successful deletion leaves the original timestamp unchanged.
- **Requirements** — See the [UC-032 mapping](../_generated/traceability.md#uc-032).

## UC-033 Create a term relation

- **Actor and goal** — An authenticated operator connects two glossary terms.
- **Scenario** — Submit the subject and object term IDs and a description read from subject to object. The API returns the relationship ID and archive ID.
- **Exceptions** — Missing, identical or inactive participants, a blank description or unsupported fields prevent creation.
- **Requirements** — See the [UC-033 mapping](../_generated/traceability.md#uc-033).

## UC-034 Read term relations

- **Actor and goal** — An authenticated operator inspects how a glossary term relates to other terms.
- **Scenario** — Supply the stable term ID and optionally a knowledge instant and paging parameters. The API returns a page of directed relations with participant IDs and names, wording and version identifiers.
- **Exceptions** — A term absent at that instant returns not found. A visible term without relations returns an empty page. Invalid paging or timestamps prevent the lookup.
- **Requirements** — See the [UC-034 mapping](../_generated/traceability.md#uc-034).

## UC-035 Revise a term relation

- **Actor and goal** — An authenticated operator corrects the wording of an existing term relation.
- **Scenario** — Read the current relation, then submit its archive ID and replacement description. The API returns the original relation ID and a new archive ID. Earlier snapshots retain the original wording.
- **Exceptions** — Invalid input, missing or deleted relations and stale archive IDs prevent the update.
- **Requirements** — See the [UC-035 mapping](../_generated/traceability.md#uc-035).

## UC-036 Delete a term relation

- **Actor and goal** — An authenticated operator removes a relationship between two terms.
- **Scenario** — Submit the stable relation ID. The relation disappears from both current lists and remains visible in snapshots from before deletion.
- **Exceptions** — An unknown ID returns not found. Repeating the request preserves the first deletion instant.
- **Requirements** — See the [UC-036 mapping](../_generated/traceability.md#uc-036).

## UC-037 Import a legacy glossary

- **Actor and goal** — An authenticated operator transfers a legacy glossary and its directed associations.
- **Scenario** — Preview the records, review the counts and submit the same file and source name with dry run disabled. The API adds only unseen identities.
- **Exceptions** — Invalid rows, unresolved participants and concurrent conflicts prevent partial writes.
- **Requirements** — See the [UC-037 mapping](../_generated/traceability.md#uc-037).

## UC-038 Create a photo

- **Actor and goal** — An authenticated operator registers a photograph.
- **Scenario** — Submit a file path and optional metadata, including a [calendar date and evidence](../behavioral/http-api.md#record-and-correct-uncertain-capture-dates). The API saves the photo and first version together and returns its stable ID.
- **Exceptions** — A missing or blank path, invalid metadata or unsupported fields prevent creation.
- **Requirements** — See the [UC-038 mapping](../_generated/traceability.md#uc-038).

## UC-039 List photos

- **Actor and goal** — An authenticated operator browses registered photographs.
- **Scenario** — Select a page, optional file path, title and [capture date filters](../behavioral/http-api.md#search-photos-by-capture-date), order and knowledge instant. The API returns matching photo versions, their capture interpretations and pagination metadata. In current knowledge select [pending relocations](../behavioral/http-api.md#review-pending-relocations) to compare registered paths with proposed folders.
- **Exceptions** — Invalid paging, ordering, capture filters or timestamps prevent the query.
- **Requirements** — See the [UC-039 mapping](../_generated/traceability.md#uc-039).

## UC-040 Read a photo

- **Actor and goal** — An authenticated operator inspects a registered photo.
- **Scenario** — Supply the photo ID and optional knowledge instant. The API returns the file path, capture interpretation, dating evidence and metadata for the visible version. For linked originals, [inspect the current managed location and import occurrences](../behavioral/http-api.md#inspect-a-managed-photo) in the WebClient.
- **Exceptions** — An unknown or unavailable photo returns 404. An invalid instant returns 400.
- Inspect a named collection or the ID of an unnamed import in photo provenance.
- **Requirements** — See the [UC-040 mapping](../_generated/traceability.md#uc-040).

## UC-041 Update a photo

The user can [correct the capture date or its evidence](../behavioral/http-api.md#edit-capture-dates-in-the-webclient) without moving the original.

- **Actor and goal** — An authenticated operator corrects a photo registration.
- **Scenario** — Submit the current archive ID, file path and replacement metadata. For a managed original, preview the proposed folder and enter or clear its descriptive name. A [dating correction](../behavioral/http-api.md#correct-the-interpretation) can change the evidence alone. The API saves a new version and returns its archive ID.
- **Exceptions** — Invalid or unchanged content, missing or deleted photos and stale edits prevent the update.
- **Requirements** — See the [UC-041 mapping](../_generated/traceability.md#uc-041).

## UC-042 Delete a photo

- **Actor and goal** — An authenticated operator removes a photo from current views.
- **Scenario** — Submit the stable photo ID. The API records the deletion once and retains the image file and historical versions.
- **Exceptions** — An unknown ID returns 404. Repeating a successful deletion returns 204.
- **Requirements** — See the [UC-042 mapping](../_generated/traceability.md#uc-042).

## UC-043 Explore the map

- **Actor and goal** — An authenticated operator explores locations and photos together.
- **Scenario** — Open Map, select layers, optionally apply a name or Known at filter and zoom to fit. Select a marker, follow a details link and return to the same view.
- **Exceptions** — Records without complete coordinates are omitted. Retry a failed layer independently.
- **Requirements** — See the [UC-043 mapping](../_generated/traceability.md#uc-043).

## UC-044 Inventory a photo collection

- **Actor and goal** — Catalog operator. Preview a collection before migration.
- **Scenario** — Run [inventory-photos](../behavioral/api-console.md#offline-photo-inventory) on the inbox or a [selected child directory](../behavioral/api-console.md#source-selection). Include descendants only with `--recursive`. Review relative paths, file sizes and failures. Supply optional placement and dating evidence, inspect conflicts and export [inventory reports](../behavioral/api-console.md#inventory-reports) outside both trees. Review available image dimensions, camera, capture and GPS evidence. Compare SHA-256 values, duplicate references and provisional paths within this scan. Configure a [local repository](../behavioral/api-console.md#local-photo-repository) to check disk collisions and verify matched originals. Optionally compare [registered assets and source occurrences](../behavioral/api-console.md#repository-inventory) before deciding which originals need copying.
- **Exceptions** — Report inaccessible or unsupported inputs and unresolved dates separately. Leave the source untouched.
- [Inspect configuration](../behavioral/api-console.md#named-photo-sources) locally or verify it online. Select a named source or accept the saved default to include repository checks. If another client renamed the collection, reconnect using its current name and original ID. Resolve overlaps by correcting or removing a local binding.
- **Requirements** — See the [UC-044 mapping](../_generated/traceability.md#uc-044).

## UC-045 Import local originals

- **Actor and goal** — Catalog operator. Bring existing files or new contributions into managed storage.
- **Scenario** — Review a dry run and run [managed photo import](../behavioral/api-console.md#managed-photo-import) with a stable source ID. Use the same directory and recursion options as the preview. Apply the [shared placement policy](../behavioral/api-console.md#placement-policy) to new originals. The console verifies local copies before registering each occurrence. Check available capacity before publishing new originals. Review the [import report](../behavioral/api-console.md#import-reports) and distinguish confirmed registrations from reused files. The API registration step now accepts a stable operation ID and lets the caller recover a committed result after an interruption.
- **Exceptions** — Resolve collisions without overwrite. Inspect [local or online recovery evidence](../behavioral/api-console.md#inspect-recovery). Rerun the same command to [resume interrupted imports](../behavioral/api-console.md#recover-an-interrupted-import). Preserve unresolved checkpoints for reconciliation.
- [Pair the repository](../behavioral/api-console.md#repository-pairing) before import. Retry incomplete setup with the same arguments. Assess legacy originals before explicit adoption.
- Reuse the saved repository and collection ID across imports and folder moves.
- After import, [assess source copies](../behavioral/api-console.md#assess-source-cleanup) and review each directory and its descendants. Retain unexamined or incomplete directories. Verify an independent backup before manual removal. Keep provenance intact.
- **Requirements** — See the [UC-045 mapping](../_generated/traceability.md#uc-045).

## UC-046 Reconcile a managed photograph

- **Actor and goal** — Catalog operator. Correct the catalog while keeping originals accessible.
- **Scenario** — Correct the capture year or desired folder. Choose one asset, matching placements or all pending work. [Preview and apply relocation](../behavioral/api-console.md#relocate-a-photo-original). Check the verified destination, retirement of the superseded file and both knowledge snapshots.
- **Exceptions** — Keep the registered location until a verified move can be committed. Report unavailable files or conflicting destinations. Continue with unrelated valid moves after preflight exclusions. After a write interruption, [reconcile the current placement](../behavioral/api-console.md#resume-a-relocation-batch) and preview the original filters again.
- Compare the [expected folder](../behavioral/api-console.md#confirmed-capture-year) with the registered location. Keep the recorded path when correcting dates, including after relocation.
- **Requirements** — See the [UC-046 mapping](../_generated/traceability.md#uc-046).

## UC-047 Preserve family context

- **Actor and goal** — Catalog operator. Hand on a usable collection.
- **Proposed scenario** — Link records to a photo, generate an independent archive and have a family member browse it offline.
- **Exceptions** — Report unresolved files or links before declaring the export complete.
- **Requirements** — See the [UC-047 mapping](../_generated/traceability.md#uc-047).

## UC-048 Check and recover photo storage

- **Actor and goal** — Catalog operator. Verify originals and recover from a backup.
- **Scenario** — [Check local originals](../behavioral/api-console.md#check-photo-repository-integrity) against the complete catalog manifest. For a recovery exercise, restore a matching backup pair to an isolated location and verify again.
- **Exceptions** — Distinguish extra-file warnings from integrity errors and report both paths for duplicate review. Never delete or overwrite files.
- **Requirements** — See the [UC-048 mapping](../_generated/traceability.md#uc-048).

## UC-049 View a private photograph

- **Actor and goal** — Catalog operator. Browse authorized images after hosted delivery is introduced.
- **Proposed scenario** — Select a registration in the WebClient and retrieve an authorized preview.
- **Exceptions** — Deny unauthorized access. If delivery is unavailable, keep metadata accessible to authorized users.
- **Requirements** — See the [UC-049 mapping](../_generated/traceability.md#uc-049).
