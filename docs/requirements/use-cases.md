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

- **Actor and goal** — An authenticated API caller creates a person record.
- **Scenario** — Submit initial details with an optional validity start date. The API uses today's UTC date when the start date is omitted. The API stores the person and its initial version in one commit and returns the person identifier.
- **Exceptions** — Missing authentication or invalid input is rejected. A failed save does not confirm creation.
- **Requirements** — See the [UC-008 mapping](../_generated/traceability.md#uc-008).

## UC-009 List Encyclopedia people

- **Actor and goal** — An authenticated API caller browses Encyclopedia profiles.
- **Scenario** — Request a page with optional name and sorting parameters. The API returns a filtered page and its pagination metadata.
- **Exceptions** — Invalid paging or sorting is rejected. A page beyond the available rows is empty.
- **Requirements** — See the [UC-009 mapping](../_generated/traceability.md#uc-009).

## UC-010 Inspect an Encyclopedia person

- **Actor and goal** — An authenticated API caller opens an Encyclopedia profile by person ID.
- **Scenario** — Request the person ID. The API returns the selected profile.
- **Exceptions** — An unknown person or unavailable profile returns not found.
- **Requirements** — See the [UC-010 mapping](../_generated/traceability.md#uc-010).

## UC-011 Import Encyclopedia people

- **Actor and goal** — An authenticated operator imports a legacy dataset of people and their directed associations.
- **Scenario** — Preview the JSON array with a stable source name, review the report, and submit the same file with commit enabled.
- **Exceptions** — Invalid input prevents all writes. Previously imported identities are skipped and changed records are reported. A concurrent identity conflict rolls back the competing commit.
- **Requirements** — See the [UC-011 mapping](../_generated/traceability.md#uc-011).

## UC-012 Delete an Encyclopedia person

- **Actor and goal** — An authenticated API caller removes a person from ordinary reads.
- **Scenario** — Submit the local person ID. The API records one deletion timestamp for the person and their active relations, then returns confirmation. It preserves versions and import identity.
- **Exceptions** — A repeated request succeeds without changing the timestamp. An unknown ID returns not found.
- **Requirements** — See the [UC-012 mapping](../_generated/traceability.md#uc-012).

## UC-013 Read Encyclopedia people as of two times

- **Actor and goal** — An authenticated API caller browses people as they were recorded at a knowledge instant for a selected valid date.
- **Scenario** — Supply either or both coordinates, or use the current UTC defaults. The API returns a page of people within the derived lifespan windows, with any applicable profile fields. In WebClient person details, choose a **Valid on** date to inspect that person's effective profile using current recorded knowledge.
- **Exceptions** — Invalid parameters are rejected. People before their derived birth boundary are always excluded. People at or after their finite end boundary are included only when requested.
- **Requirements** — See the [UC-013 mapping](../_generated/traceability.md#uc-013).

## UC-014 Clear Encyclopedia

- **Actor and goal** — An authenticated API caller clears the Encyclopedia dataset.
- **Scenario** — Send the clear request. The API commits removal of people, versions, and import references and returns per-table counts.
- **Exceptions** — A database failure rolls back the operation. Clearing an empty dataset succeeds with zero counts.
- **Requirements** — See the [UC-014 mapping](../_generated/traceability.md#uc-014).

## UC-015 Create a person relation

- **Actor and goal** — An authenticated API caller records a relation between two people.
- **Scenario** — Submit the subject, object, description, and known validity dates. The API saves the relation identity and its first version and returns their IDs.
- **Exceptions** — Invalid participants, a blank description, or an invalid date range prevent creation.
- **Requirements** — See the [UC-015 mapping](../_generated/traceability.md#uc-015).

## UC-016 Read a person's relations

- **Actor and goal** — An authenticated API caller views a person's relations at a selected date and recording instant.
- **Scenario** — Supply the person ID and optionally either time parameter. The API selects relations involving that person and returns their assertions.
- **Exceptions** — An unknown or hidden identity returns not found. A visible person with no matching relations returns an empty list.
- **Requirements** — See the [UC-016 mapping](../_generated/traceability.md#uc-016).

## UC-017 Schedule a prospective person update

- **Actor and goal** — An authenticated API caller records profile values that take effect on or before today in UTC, strictly inside the latest non-superseded version's validity interval.
- **Scenario** — Submit the effective date, the expected version archive ID, and the complete replacement profile. The API records the change while preserving prior knowledge and earlier validity intervals.
- **Exceptions** — An invalid effective date, gap, missing identity, or stale archive ID leaves the stored versions unchanged.
- **Requirements** — See the [UC-017 mapping](../_generated/traceability.md#uc-017).

## UC-018 Correct a person profile retroactively

- **Actor and goal** — An authenticated API caller corrects an existing person's profile history.
- **Scenario** — Submit a complete profile with inclusive start and exclusive end dates. The API replaces covered versions, preserves uncovered profile intervals, and applies corrected lifespan bounds across the timeline. In the WebClient, Correct history replaces the selected version and previews the resulting intervals before saving.
- **Exceptions** — A detached interval, invalid lifespan bound, missing identity, or concurrent timeline change prevents the correction.
- **Requirements** — See the [UC-018 mapping](../_generated/traceability.md#uc-018).

## UC-019 List current person versions

- **Actor and goal** — An authenticated API caller reviews the current recorded timeline for one person.
- **Scenario** — Supply the person ID and receive every non-superseded profile ordered by validity start.
- **Exceptions** — A missing or deleted person returns a not-found response.
- **Requirements** — See the [UC-019 mapping](../_generated/traceability.md#uc-019).

## UC-020 Export the Encyclopedia dataset

- **Actor and goal** — An authenticated operator downloads the native Encyclopedia dataset.
- **Scenario** — Request the export. The API reads all four domain tables in one snapshot and returns a versioned JSON attachment.
- **Requirements** — See the [UC-020 mapping](../_generated/traceability.md#uc-020).

## UC-021 Restore a native Encyclopedia export

- **Actor and goal** — An authenticated operator restores a native snapshot into an empty Encyclopedia.
- **Scenario** — Submit the file to preview it. Submit it with dry run disabled to restore all four collections atomically.
- **Exceptions** — An invalid snapshot or a nonempty target prevents all writes.
- **Requirements** — See the [UC-021 mapping](../_generated/traceability.md#uc-021).

## UC-022 Check current Encyclopedia data

- **Actor and goal** — An authenticated operator checks the active dataset against current business rules.
- **Scenario** — Select **Check data** and review the counts and findings. Follow a record link to inspect the affected lifeline or a relation participant.
- **Requirements** — See the [UC-022 mapping](../_generated/traceability.md#uc-022).
