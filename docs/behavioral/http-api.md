# HTTP API workflows

## Startup

The API migrates Identity and AppData in the same database using the configured SQLite or PostgreSQL provider, then seeds the catalog. In Development it also creates missing Bob, Jane and Tom sample accounts. Swagger UI is served at `/swagger` in all environments.

The API selects both context types from `Database:Provider` at startup. `Sqlite` uses `ConnectionStrings:Sqlite`. `Postgres` uses `DATABASE_URL` when supplied, requiring TLS, or `ConnectionStrings:Postgres` otherwise. Selection is independent of the host environment. Change the deployed setting and restart the API to switch providers without rebuilding. On Heroku, set `Database__Provider=Postgres`. In Development, an absent `TokenKey` generates a key for the current process. Sign in again after a restart if the API generated the key. A configured key of at least 64 UTF-8 bytes is required outside Development.

The API serves the production WebClient from `wwwroot`. Browser routes such as `/smurfs` load `index.html`, and unmatched `/api` routes return 404.

## Sign in

Send email and password to `POST /api/account/login`. Identity checks the credentials and returns a user DTO with a `token` on success. The API signs and validates the JWT with HS512. Registration at `POST /api/account/register` also returns a token on success. Use the token from the Smurfs login response for requests to that API.

On startup, the WebClient uses its saved token to call `GET /api/account`. The API looks up the Identity account by the user ID in the token and returns 401 if the account is missing. If session restoration returns 401, the WebClient clears the saved token and continues signed out.

## List Smurfs

For [UC-003](../requirements/use-cases.md#uc-003-list-smurfs), send `GET /api/smurfs?pageNumber=1&pageSize=2` with the `Authorization: Bearer <token>` header. The API authenticates the request before dispatching the shared list query through MediatR. The read service projects the requested page into Smurf summaries.

- A valid request returns 200 with a JSON array and a `Pagination` header containing `currentPage`, `itemsPerPage`, `totalItems`, and `totalPages`.
- A missing or invalid token returns 401.
- Nonpositive paging inputs return 400 for an authenticated caller. A page beyond the available rows returns an empty array with pagination metadata.

![Protected paging sequence](../_generated/diagrams/behavioral/diagrams/api-list.svg)

[PlantUML source](diagrams/api-list.puml)

## Create an Encyclopedia person

For [UC-008](../requirements/use-cases.md#uc-008-create-an-encyclopedia-person), send an authenticated `POST /api/people` with a JSON body such as `{"validFrom":"2020-01-01","firstName":"Ada","surname":"Lovelace"}`. The API returns `201 Created` with `{"id":"<person-guid>"}` after committing the person and its first version in the shared AppData unit of work.

`validFrom` defaults to today's UTC calendar date when omitted or null. `validTo` defaults to `9999-12-31`. Dates use `YYYY-MM-DD`. The optional fields are `firstName`, `surname`, `nickname`, `gender` (`Male`, `Female`, or `Other`), `streetAddress`, `postalCode`, `city`, `country`, `phoneNumber`, `emailAddress`, `latestPossibleBirthDate`, `earliestPossibleDeathDate`, `category`, and `description`. A supplied birth bound must fall within the initial valid interval. A supplied death bound must also fall within it and may equal `ValidTo`. Either bound can be null. The server assigns the IDs and uses one UTC timestamp for creation and recording. The initial version is current and uses the domain's maximum-value supersession sentinel.

An unauthenticated request returns `401`. An invalid body, an unexpected JSON property, or invalid validity dates or lifespan bounds return `400` without creating a record.

![Create an Encyclopedia person sequence](../_generated/diagrams/behavioral/diagrams/api-create-person.svg)

[PlantUML source](diagrams/api-create-person.puml)

## Create a glossary term

For [UC-023](../requirements/use-cases.md#uc-023-create-a-glossary-term), send an authenticated `POST /api/terms` with a JSON body.

```json
{"name":"Atlas","description":"A collection of maps"}
```

The API trims surrounding whitespace from `name`. The optional `description` can be null. The server sets `CreatedAt` and `RecordedAt` to the same UTC instant. A successful commit returns `201 Created` with a `Location` header pointing to the new term and a body containing the term ID, for example `{"id":"97052667-d998-4638-976c-1d620a6913a2"}`.

A missing, null or blank name, malformed JSON or an unknown field returns `400 Bad Request`. This includes client-supplied IDs, timestamps and validity dates. A missing or invalid bearer token returns `401 Unauthorized`.

![Create a glossary term](../_generated/diagrams/behavioral/diagrams/api-create-term.svg)

[PlantUML source](diagrams/api-create-term.puml)

## List glossary terms

For [UC-024](../requirements/use-cases.md#uc-024-list-glossary-terms), send an authenticated `GET /api/terms`. For example, `GET /api/terms?name=atlas&sorting=created&pageNumber=1&pageSize=10` returns the ten newest matching terms.

| Parameter | Behavior |
| --- | --- |
| `pageNumber` | One-based, defaults to 1. |
| `pageSize` | Defaults to 25, capped at 50. |
| `name` | Case-insensitive substring of the recorded name. Blank input leaves all names eligible. |
| `sorting` | `name` (default) orders alphabetically. `created` orders newest identities first. Term ID breaks ties. |
| `knownAt` | ISO 8601 instant, defaulting to now. Use the same value across pages for a historical snapshot. |

The API selects each version from its recording instant up to but excluding its supersession. A deleted term remains visible only before deletion. Terms have no valid-time filter.

The response is `200 OK` with a flat array of objects containing `id`, `createdAt`, `archiveId`, `recordedAt`, `name` and `description`. The JSON `Pagination` header contains `currentPage`, `itemsPerPage`, `totalItems` and `totalPages`. Counts reflect the filter even when a page is empty. Nonpositive paging values, unsupported sort orders and malformed instants return `400`. Missing or invalid authentication returns `401`.

![List glossary terms](../_generated/diagrams/behavioral/diagrams/api-list-terms.svg)

[PlantUML source](diagrams/api-list-terms.puml)

## Read a glossary term

For [UC-025](../requirements/use-cases.md#uc-025-read-a-glossary-term), send an authenticated `GET /api/terms/{id}` using the stable term ID. Omit `knownAt` for the current version or reuse the list’s knowledge instant, for example `GET /api/terms/97052667-d998-4638-976c-1d620a6913a2?knownAt=2026-12-18T12:00:00Z`.

A successful request returns `200 OK` with one object containing `id`, `createdAt`, `archiveId`, `recordedAt`, `name` and `description`. The API returns `404` if the term is unknown, has no recorded version yet or was already deleted at that instant. An invalid instant returns `400`. Missing or invalid authentication returns `401`.

![Read a glossary term](../_generated/diagrams/behavioral/diagrams/api-read-term.svg)

[PlantUML source](diagrams/api-read-term.puml)

## Update a glossary term

For [UC-026](../requirements/use-cases.md#uc-026-update-a-glossary-term), read the current term and send an authenticated `POST /api/terms/{id}/versions` using its stable ID in the path and its `archiveId` as `expectedArchiveId`.

```json
{
  "expectedArchiveId": "24d30ead-83bb-49b2-8b12-efeea9b704b3",
  "name": "World atlas",
  "description": "A collection of maps of the world"
}
```

Supply the complete replacement. The server trims the name. Omitting `description` or setting it to null clears it. The server closes the previous version and records the new one at the same UTC instant. Earlier `knownAt` queries retain the previous content.

A successful update returns `201 Created` with the stable `id` and new `archiveId`. A stale archive ID returns `409`. Reload and review the current content before retrying. An unknown or deleted term returns `404`. An empty or missing archive ID, a blank or missing name, unchanged content or unsupported fields return `400`. Missing or invalid authentication returns `401`.

![Update a glossary term](../_generated/diagrams/behavioral/diagrams/api-update-term.svg)

[PlantUML source](diagrams/api-update-term.puml)

## Delete a glossary term

For [UC-027](../requirements/use-cases.md#uc-027-delete-a-glossary-term), send an authenticated `DELETE /api/terms/{id}` with the stable term ID and no body. The API returns `204 No Content` for an existing term, including one already deleted. Repeated requests preserve the original deletion instant. An unknown ID returns `404`. Missing or invalid authentication returns `401`.

The server sets `DeletedAt` in UTC and preserves every version. Current lists exclude the term, and current detail reads and updates return `404`. Use a `knownAt` before deletion to read the earlier history.

![Delete a glossary term](../_generated/diagrams/behavioral/diagrams/api-delete-term.svg)

[PlantUML source](diagrams/api-delete-term.puml)

## Export an Encyclopedia dataset

Send an authenticated `GET /api/encyclopedia/export` to download the indented `encyclopedia.json` file. The response is `200 OK` with `Content-Type: application/json` and an attachment header. An unauthenticated request returns `401`.

The file contains `formatVersion` set to 1 and four arrays named `people`, `personVersions`, `personRelations`, and `personRelationVersions`. Each object contains the row's scalar values and foreign keys. All four arrays come from one database snapshot, including soft-deleted identities and superseded versions. Original IDs, temporal timestamps, nulls, and maximum-date values are preserved. Legacy import references are outside the format. People and relations are sorted by creation time. Their versions are sorted by recording time. All arrays are oldest first, with the row ID or archive ID breaking ties. An empty Encyclopedia returns four empty arrays.

## Check Encyclopedia data

Send an authenticated `GET /api/encyclopedia/check` for counts and findings from a consistent read-only snapshot. The check covers non-superseded person and relation versions, including past valid-time intervals. It skips soft-deleted identities and reports active relations that refer to inactive participants.

Findings include missing versions, invalid or overlapping intervals, gaps in lifelines, inconsistent or out-of-range lifespan bounds, identical adjacent profiles, and invalid relation assertions. Each finding includes a rule code, record identifiers, and any relevant interval dates and archive IDs. The check applies rules that can be evaluated from stored data.

## Restore a native Encyclopedia export

Send a format version 1 export as the JSON body of an authenticated `POST /api/encyclopedia/import`. The default `dryRun=true` validates the snapshot and checks that Encyclopedia is empty. Add `?dryRun=false` to restore. Both modes return per-collection counts and report whether data was restored.

All four arrays are required. The API checks row IDs, foreign keys, and temporal bounds. Invalid input returns `400`. A target with existing Encyclopedia rows, including deleted identities or legacy import references, returns `409`. The emptiness check and restore run in one transaction. Restored rows retain their original IDs, historical versions, and deletion timestamps.

## Import an Encyclopedia dataset

For [UC-011](../requirements/use-cases.md#uc-011-import-encyclopedia-people), send a JSON object with `People` and `PersonAssociations` arrays as the request body with `Content-Type: application/json` and an API bearer token:

```text
POST /api/people/import?source=legacy-people
POST /api/people/import?source=legacy-people&dryRun=false
```

The first request previews the import. The second repeats validation and commits any new rows in one AppData transaction. Use the same source name for reruns. A name may contain 1–64 ASCII letters, digits, hyphens, or underscores and is normalized to lowercase. The endpoint accepts 1–25,000 records and a body up to 20 MiB.

The original people-only JSON array is also accepted. Person and association IDs can be nonempty GUIDs or positive integers. Numeric IDs are normalized to GUIDs for matching and reporting. Treat timestamps without an offset as UTC.

Each person row requires a nonempty, unique `Id` and an ISO timestamp in `Created`. `FirstName`, `Surname`, `Nickname`, `Address`, `ZipCode`, `City`, `Category`, and `Description` populate the version. The calendar date as written in `Birthday` becomes `LatestPossibleBirthDate` and `ValidFrom`. A missing or null birthday uses the UTC calendar date of `Created` for `ValidFrom` and leaves the birth date unknown. This fallback applies to newly imported rows. A rerun leaves previously imported timelines in place. `ValidTo` is open-ended. `Created` supplies the UTC person creation timestamp. The server sets the version recording timestamp and generates local IDs.

A successful report counts received, new, imported, and unchanged rows. It lists changed source IDs for review and deleted source IDs in `deletedSourceIds`, and counts supplied `Dead` values, including an explicit `false`. `Dead` has no target field. The import stores a source identity and fingerprint for each created person. Reruns skip previously imported identities, including ones whose inputs changed or whose local person was deleted. Versions stored before the category and description migration start with null values for both fields.

Each association needs a unique `Id`, two distinct `SubjectPersonId` and `ObjectPersonId` values from `People`, a nonblank `Description`, and `Created`. `Created` supplies the relationship creation timestamp. The server records the first version at import time and leaves both validity bounds unknown. The endpoint accepts up to 25,000 associations. The `personAssociations` report counts received, new, imported, and skipped identities. Reruns skip imported associations, including revised or soft-deleted ones. New associations require two active people.

An invalid body or invalid record returns `400`. Record-level validation reports use one-based record positions. A rejected import commits no rows. If a concurrent import commits a matching source identity first, the competing commit rolls back and returns `409`. An unauthenticated request returns `401`.

![Encyclopedia import sequence](../_generated/diagrams/behavioral/diagrams/api-import-people.svg)

[PlantUML source](diagrams/api-import-people.puml)

## Read Encyclopedia people

Authenticated callers can use `GET /api/people` to [list people](../requirements/use-cases.md#uc-009-list-encyclopedia-people) or `GET /api/people/{id}` to [retrieve one person](../requirements/use-cases.md#uc-010-inspect-an-encyclopedia-person). Creation supplies the detail URL in its `Location` header.

The list returns a JSON array and the same `Pagination` header as the Smurf list. Send `pageNumber` and `pageSize` for a one-based page. `name` matches a case-insensitive literal substring of the full name or nickname. `fullName` takes precedence and uses only the first name followed by a space and the surname. `sorting=name` (default) orders by the first name followed by a space and the surname, with leading and trailing spaces trimmed. `sorting=created` orders newest first. Both use the person ID to resolve ties. Invalid paging or sorting returns `400`. A page past the last result is empty.

The list is temporal, as described below. Detail lookup accepts optional `validOn` and `knownAt` with the same defaults as the list. It selects the version covering both times, using the latest validity start and then descending archive ID for overlaps. A deleted person, missing profile, or unknown person ID returns `404` at the requested times.

![Encyclopedia read sequence](../_generated/diagrams/behavioral/diagrams/api-read-people.svg)

[PlantUML source](diagrams/api-read-people.puml)

## Read Encyclopedia people as of two times

For [UC-013](../requirements/use-cases.md#uc-013-read-encyclopedia-people-as-of-two-times), send an authenticated request such as `GET /api/people?validOn=1990-01-01&knownAt=2026-11-29T12:00:00Z`. All three query parameters are optional and default independently.

| Omitted parameter | Default |
| --- | --- |
| `validOn` | Today's calendar date in UTC |
| `knownAt` | The current instant in UTC |
| `includeDead` | `false` |

For example, `GET /api/people` uses all defaults, and `GET /api/people?validOn=1990-01-01` returns what is known now about that date. Use a calendar date for an explicit `validOn` and an ISO 8601 timestamp with an offset for an explicit `knownAt`.

The query first finds versions satisfying `RecordedAt <= knownAt < SupersededAt` for identities visible at that instant. For each person, the earliest `ValidFrom` is the inclusive lower lifespan bound, and the latest `ValidTo` is the exclusive upper bound. An open-ended version makes the upper bound open. `CreatedAt` can be a source timestamp and does not determine when Encyclopedia first recorded a version.

An applicable profile satisfies `ValidFrom <= validOn` and has either an open end or a `ValidTo` later than `validOn`. If eligible versions overlap, the greatest validity start date wins, with descending archive ID breaking a tie. A date between profiles can fall within the lifespan window, in which case the row still contains `id` and `createdAt`, and its profile fields, including `archiveId`, are null.

The response is a flat JSON array of person objects with profile fields such as `firstName`, `surname`, `validFrom`, and `validTo` at the top level. The derived lifespan window is used for filtering. The list always excludes people before their derived start date. Set `includeDead=true` to also include people on or after their finite end date. Filtering applies before the usual `Pagination` header and paging. The same name filters and sorting options apply to temporal results. For a deceased person included by `includeDead`, the result uses the last recorded profile at the requested knowledge time. The name filter and name sort use that profile. Name sorting places rows without a profile last. Person ID resolves ties.

![Encyclopedia as-of read sequence](../_generated/diagrams/behavioral/diagrams/api-people-as-of.svg)

[PlantUML source](diagrams/api-people-as-of.puml)

## Delete an Encyclopedia person

For [UC-012](../requirements/use-cases.md#uc-012-delete-an-encyclopedia-person), send an authenticated `DELETE /api/people/{id}` using the local person ID and an empty body. An existing person returns `204 No Content`, including on a repeated delete. The person and active relations involving them in their current assertions receive the same deletion timestamp in one transaction. Earlier `knownAt` queries retain those relation assertions. An unknown ID returns `404`. An unauthenticated request returns `401`.

The API sets `DeletedAt` only on records that are still active. Repeated or concurrent requests preserve the timestamp recorded by the first successful update. At or after that deletion timestamp, list reads exclude the person before filtering and pagination, and detail reads return `404`. Earlier `knownAt` queries can still find the person. Versions and import references remain stored, and importing the same source ID reports it as deleted without creating a person.

![Encyclopedia person deletion sequence](../_generated/diagrams/behavioral/diagrams/api-delete-person.svg)

[PlantUML source](diagrams/api-delete-person.puml)

## List a person's current versions

For [UC-019](../requirements/use-cases.md#uc-019-list-current-person-versions), send an authenticated `GET /api/people/{id}/versions`. The response is a JSON array with every non-superseded version, ordered by `validFrom` ascending and then by descending `archiveId` for ties. It includes past, currently applicable, and future-scheduled versions. Each item uses the person detail fields, including `archiveId`, `recordedAt`, `validFrom`, and `validTo`.

An active person with no versions returns an empty array. A missing or deleted person returns `404`.

![Current person versions sequence](../_generated/diagrams/behavioral/diagrams/api-list-person-versions.svg)

[PlantUML source](diagrams/api-list-person-versions.puml)

Pass `knownAt` to return the versions visible at that instant in the same order, including versions superseded later and profiles of people later soft-deleted. A snapshot with no visible versions for the person returns `404`.

## Schedule a prospective person update

For [UC-017](../requirements/use-cases.md#uc-017-schedule-a-prospective-person-update), fetch the current timeline with `GET /api/people/{id}/versions` and read the `archiveId` of the version with the greatest `validFrom`. Send an authenticated `POST /api/people/{id}/versions` with `expectedArchiveId`, `validFrom`, and the complete replacement profile. It accepts the same profile fields as person creation. Omitted or null profile fields are cleared, with the exception of the two lifespan bounds, which are inherited. To change either lifespan bound, use a retroactive update. The server derives the end date from the version being replaced.

The effective date must be on or before today's UTC date. It must be strictly after the greatest `ValidFrom` among non-superseded versions, including any future-scheduled version, and before that version's `ValidTo`. It must be strictly after the latest possible birth date and on or before the earliest possible death date when those bounds are known. A prospective update must change at least one profile field. In one transaction, the API closes the latest version's recording interval and inserts the replacement and a copy of the previous profile up to the effective date. The response is `201 Created` with the person `id` and replacement `archiveId`.

A deceased person's latest profile can be split when the effective date is eligible. The replacement keeps the finite end date. An invalid date or a date-only update returns `400`. A missing or deleted person returns `404`. A stale archive ID returns `409`. Historical reads with a `knownAt` before the write still see the original interval.

![Prospective person update sequence](../_generated/diagrams/behavioral/diagrams/api-prospective-person-update.svg)

[PlantUML source](diagrams/api-prospective-person-update.puml)

## Correct a person profile retroactively

For [UC-018](../requirements/use-cases.md#uc-018-correct-a-person-profile-retroactively), send an authenticated `POST /api/people/{id}/versions/retroactive` with `validFrom`, `validTo`, and the complete replacement profile. The start is inclusive and the end is exclusive. Use `9999-12-31` for an open end. A successful response is `201 Created` with the person `id` and correction `archiveId`.

When `sourceArchiveId` is supplied, the correction replaces the selected version's entire interval and can move the outer boundaries of the lifeline. Otherwise, the new interval must overlap or touch the existing timeline. The API supersedes covered versions and retains uncovered portions of overlapping versions. With `sourceArchiveId` or `expectedArchiveIds`, the API also checks the resulting timeline for gaps and rejects an adjacent pair with identical profiles when the new version is one of the pair. A stale selection or reviewed timeline returns `409`.

The supplied `latestPossibleBirthDate` and `earliestPossibleDeathDate` apply across the person's timeline. An omitted or null bound is recorded as unknown. If a bound changes, the API re-records the other current versions with that bound while preserving their profile values and valid dates. A known birth bound must fall within the first resulting version's valid interval. A known death bound must fall within the last resulting version's valid interval and may equal its final `ValidTo`. The bounds can leave the person with no period of definite life.

The entire correction uses a single recording timestamp in one transaction. Earlier `knownAt` queries still see the previous timeline. Invalid intervals or lifespan bounds return `400`. A missing or deleted person returns `404`. A concurrent timeline change can return `409`.

![Retroactive person update sequence](../_generated/diagrams/behavioral/diagrams/api-retroactive-person-update.svg)

[PlantUML source](diagrams/api-retroactive-person-update.puml)

## Create a person relation

For [UC-015](../requirements/use-cases.md#uc-015-create-a-person-relation), send an authenticated `POST /api/people/relations` using local person IDs.

```json
{
  "subjectPersonId": "00000000-0000-0000-0000-000000000001",
  "objectPersonId": "00000000-0000-0000-0000-000000000002",
  "description": "is a biological parent of",
  "validFrom": "1960-01-01",
  "validTo": "9999-12-31"
}
```

Each relation represents one relationship interval and has exactly one non-superseded version. Record separate occurrences as separate relations, even when both participants are the same.

The inclusive start and exclusive end use calendar dates. Omit a date or send null when it is unknown. Use `9999-12-31` as the end for an open-ended assertion. For a biological parent relation, the child's known birth date is the conventional start and the end is open. For a marriage with known dates, supply its start and end.

The server requires two distinct active people, a nonblank description, and a finite end after the start when both dates are supplied. It assigns the ID and archive ID, sets the relation creation and version recording timestamps to the same UTC instant, and saves both rows together. The successful response is `201 Created` with `id` and `archiveId`. Invalid assertions return `400`.

![Encyclopedia relation creation sequence](../_generated/diagrams/behavioral/diagrams/api-create-person-relation.svg)

[PlantUML source](diagrams/api-create-person-relation.puml)

## Read a person's relations

For [UC-016](../requirements/use-cases.md#uc-016-read-a-persons-relations), send an authenticated `GET /api/people/{id}/relations` using the local person ID. For example, `GET /api/people/{id}/relations?validOn=1975-01-01` asks what is known now about relations on that date. `validOn` defaults to today's UTC date and `knownAt` defaults to the current instant. The two parameters are independent. Relations use `pageNumber` and `pageSize` (defaults 1 and 25, maximum size 50) and return the page metadata in the `Pagination` header. Keep `validOn` and `knownAt` fixed across requests for one snapshot.

The query returns active and ended assertions visible at `knownAt`. Assertions with a start after `validOn` are hidden. The start is inclusive, and the WebClient labels a relation **Ended** from its finite `ValidTo` date onward and shows that date. The response preserves unknown dates and the open-end value `9999-12-31`. If several assertions qualify for one relation, an active assertion takes precedence, then the latest validity start and descending archive ID break ties. The selected assertion can match the requested person as subject or object.

The API returns a flat array with `id`, `archiveId`, `subjectPersonId`, `objectPersonId`, `description`, `validFrom`, `validTo`, `subjectName`, and `objectName`, ordered by relation ID. For each participant, the API uses the profile applicable on `validOn` or, after death, the last profile visible at `knownAt`. Names can be null. Each relation appears once in its stored direction. The relation and both people must be visible at `knownAt`. The other participant must have a profile visible at `knownAt` whose start is on or before `validOn`. The end of their lifespan does not remove a relation from the results.

An unknown person or one hidden at `knownAt` returns `404`. A visible person with no matching relations returns `200 OK` with an empty array.

![Encyclopedia relation read sequence](../_generated/diagrams/behavioral/diagrams/api-read-person-relations.svg)

[PlantUML source](diagrams/api-read-person-relations.puml)

## Clear Encyclopedia

For [UC-014](../requirements/use-cases.md#uc-014-clear-encyclopedia), send an authenticated `DELETE /api/encyclopedia` with an empty body. This permanently deletes all Encyclopedia people, including soft-deleted identities, all person versions, including superseded versions, all relationships and their versions, and all import references. This route uses the API's current authentication policy.

The API deletes relationship versions and identities, import references, and person versions before deleting people in one transaction. A failed operation rolls back the deletes. On success, the API returns `200 OK` with per-table counts such as `{"people":2,"personVersions":3,"personImportReferences":2,"personRelations":1,"personRelationVersions":1}`. An already empty Encyclopedia returns zero for each count. VillageLife, Identity, and migration history are preserved. The same source records can be imported again after a clear.

![Encyclopedia clear sequence](../_generated/diagrams/behavioral/diagrams/api-clear-encyclopedia.svg)

[PlantUML source](diagrams/api-clear-encyclopedia.puml)

## WebClient People page

The People tab opens the authenticated `/people` page. **Bitemporal view** contains **Valid on** and **Known at**. **Valid on** starts at today's UTC date. **Today** appears when the picker differs from today's date and resets it. **Known at** starts at **Current knowledge**. Choosing **Historical snapshot** reveals a local date and time picker. The WebClient sends the corresponding UTC instant.

Use **Name contains**, **Include dead**, and **Sorting** under **Filters**. **Search** applies both timeline settings and the filters, restarts at the first page, and loads more results as you scroll. The WebClient sends the name filter as `fullName`. **Include dead** finds deceased people by their last recorded profile and marks their names with a skull icon labeled **Deceased**. Rows with a gap in their profile timeline are labeled **No profile for this date**.

## WebClient Glossary page

The **Glossary** tab opens the authenticated `/glossary` page. On narrow screens, use the filter button to show or hide the controls. Under **Glossary view**, choose **Current knowledge** or **Historical snapshot**. For a snapshot, enter a local date and time. **Search** applies this selection, **Name contains** and **Sorting** together. The client sends the selected UTC instant as `knownAt`. Scrolling loads more matches.

Open a term to read its full description. **Back to Glossary** restores the applied search. A historical snapshot is read-only. With current knowledge, **Create term** opens a form for a required name and optional description. Saving opens the new entry. **Edit term** submits the complete content and the archive ID from the detail view. Clear the description to remove it. If the version has changed, copy any edits to keep before choosing **Reload term**. **Delete term** asks for confirmation and returns to the list after soft deletion.

The workflows use the glossary API for [creation](#create-a-glossary-term), [paging](#list-glossary-terms), [details](#read-a-glossary-term), [updates](#update-a-glossary-term) and [deletion](#delete-a-glossary-term).

## WebClient Encyclopedia data

Choose **Data tools** on the People list. **Export JSON** downloads the native snapshot. To import, select a native JSON file and click **Validate file**. The dry run shows the four collection counts and any validation issues, including row numbers when available. **Restore Encyclopedia** becomes available after a successful validation against an empty Encyclopedia. Selecting another file clears the preview and requires a new validation. A restore rechecks that Encyclopedia is empty and reports a conflict if data has been added. **Back to People** restores the list filters.

To empty the Encyclopedia before restoring, choose **Clear Encyclopedia**, type `CLEAR`, and select **Confirm clear**. This permanently deletes the Encyclopedia dataset and its history. The selected import file stays in place. Run **Validate file** again before restoring.

Select **Check data** to see how many current records were checked and review any findings. Links open the affected person's lifeline or a participant's details on an applicable date.

## WebClient person details

Person details shows **Date of birth** when the latest possible birth date equals the earliest valid start visible at the selected **Known at** instant. It shows **Date of death** when the earliest possible death date equals the final version's finite valid end at that same instant. The exact death date is hidden when **Valid on** is earlier than that date. When the date of birth is exact and the selected valid date is within the person's lifespan, **Age** shows completed years on that date.

Details opens on the **Valid on** date applied to the People list. A direct visit without a date uses today's UTC date. Changing **Valid on** reloads the profile at that date and the same **Known at** instant. **Back to People** restores the list's applied dates and filters. Historical snapshots show the selected knowledge instant and keep person details, relations, and lifelines read-only.

If the person was already deceased on the selected date, details loads their last recorded profile at the same knowledge instant and explains why it is shown. The date picker keeps the selected date. The page shows **Date of death** when known and omits **Age**. If no profile applies and there is no deceased-profile fallback, the page shows **No profile for this date** and keeps the date picker available. The read-only table omits unknown fields. The line beneath the picker displays the dates of the profile shown.

**Record a change** loads the latest version and prefills an editable profile. **Effective from** must be strictly inside that version's validity interval and on or before today in UTC. It must also be after a known latest possible birth date and on or before a known earliest possible death date. Change at least one profile field to enable saving. These rules also apply to deceased people. The replacement inherits the lifespan bounds and the previous version's end date. After saving, details opens on the effective date. If the source version changed during editing, the draft stays visible and the user can reload the latest version.

**Delete person** asks for confirmation, then soft-deletes the person and returns to the People list with the previous filters.

**View lifeline** opens the timeline visible at the selected knowledge instant in ascending valid-time order, with **Valid from** and **Valid to** first. Finite end dates are exclusive. **View profile** opens details at the row's start date. **Back to person** restores the date that was selected when the lifeline opened. The People list retains its original date and filters.

Choose **Correct history** on a lifeline row to replace that version’s entire old interval. Edit profile values and both dates, including the outer dates, then review the resulting intervals. Leave **Valid to** blank to remove a finite end date. A gap prevents saving. The WebClient sends the selected row’s `sourceArchiveId` and the preview’s `expectedArchiveIds` to the retroactive endpoint. The API checks the resulting lifespan bounds and returns `409` if the reviewed timeline changed. Requests without `sourceArchiveId` continue to apply a correction over the supplied interval while preserving the previous coverage outside it.

**Add version** starts with blank validity dates. **Copy details from** copies profile values from an existing version and leaves the new dates as entered. **Use these dates** copies the selected version's validity dates into the draft. The preview retains existing coverage outside the added interval. The WebClient sends the reviewed archive IDs without a source archive ID. The API rejects gaps when those reviewed IDs are supplied. An added or corrected interval cannot be adjacent to an identical profile.

## WebClient person creation

Choose **Create person** on the People list. The form starts with first name, surname, gender, and description. **Show more details** reveals the remaining profile fields and optional validity dates. A blank start uses today in UTC, and a blank end keeps the profile open-ended. Saving an open-ended profile returns to the People list at the new profile's start date. Saving a profile with a finite end date or canceling returns to the previous list date and filters.

## Revise a person relation

Send `POST /api/people/relations/{relationId}/versions` with `expectedArchiveId`, `description`, `validFrom`, and `validTo`. A successful revision returns `201` with the same relation ID and a new archive ID. The API preserves both participants and supersedes the earlier assertion atomically. A stale archive ID returns `409`. The replacement becomes the relation's single non-superseded version. Earlier versions remain stored so a historical `knownAt` query can return the wording and validity dates recorded at that instant.

In WebClient person details, **Relations** uses both selected dates and loads more pages as you scroll. **Add relation** finds another person by name and lets you choose the direction of the wording. **Edit** revises the dates and description. The end field supports **Unknown**, **Open-ended**, and **Known date**. A finite end is exclusive. Historical snapshots hide the editing actions.

## Delete a person relation

Send `DELETE /api/people/relations/{relationId}` to soft-delete a relation. An existing relation returns `204`, including on a repeated delete. An unknown ID returns `404`. Earlier `knownAt` queries can still return the relation when its start is unknown or on or before the requested valid date. In WebClient, **Delete** next to **Edit** asks for confirmation before removing the relation from the list.

## WebClient creation

The **Create Smurf** button on Smurf Overview opens `/smurfs/new`. The form accepts a required nonblank name up to 20 characters, an integer health value (default zero), an optional birthday, infection status (Unknown, Yes, or No), and gender (Unknown, Male, or Female). It posts name, health, birthday, infected, and gender to the authenticated POST /api/smurfs endpoint. Unknown values are sent as null. Birthdays use midnight UTC for the selected calendar date. Successful submission returns to Smurf Overview and resets the list so its next load reads the saved catalog. Failed submission keeps the form values and shows an error. Submission is disabled while saving.

Create.Command defaults the added fields so existing name-only desktop and console callers continue to create Smurfs with zero health and unknown birthday, infection status, and gender.

## WebClient Smurf details

Selecting a Smurf in the overview shows its name, health, birthday, infection status, and gender. Unknown optional values display Unknown; false infection displays No and true displays Yes. Birthday displays the stored calendar date without shifting it to the browser timezone. Legacy address, nickname, category, death status, and person-relations fields are removed from this view.

The list adapter retains the complete Smurf response in the existing client store. Opening or refreshing a detail URL retrieves GET /api/smurfs/{id}, which returns the same DTO fields as the paged list, or 404 for a missing identifier. The detail header's Delete action calls DELETE /api/smurfs/{id}.

## WebClient editing

Edit in the detail header opens the shared Smurf form at /smurfs/{id}/edit. It retrieves the current Smurf, prefills name, health, birthday, infection status, and gender, and submits PUT /api/smurfs/{id}. Clearing birthday or selecting Unknown for infection or gender submits null. A successful save clears cached list/detail state and returns to the updated detail view. Cancel returns to details without saving. Load failures show an error; save failures preserve entered values for retry.

The PUT body replaces name, health, birthday, infected, and gender. Omitted nullable fields are treated as null. Pet and Village relationships are preserved.

## Filtering the Smurf list

Smurf Overview submits its filters when Search is clicked. Name contains uses case-insensitive literal substring matching; surrounding search whitespace is trimmed and a blank value includes all names. Infected offers Yes, No, and Unspecified. Selected states are combined with OR; no selections include every infection state. Unspecified matches an unknown (null) value. Name and infection filters are combined with AND.

GET /api/smurfs accepts name and infected query parameters alongside paging. For example, name=pa&infected=true%7Cnull includes matching names whose infection state is true or unknown. Infection tokens are true, false, and null, separated by pipes; invalid tokens return 400. Filtering runs in the database before the total count, ordering, and page selection. Pagination headers report the filtered totals. Search clears loaded rows and resets to page 1, including when only filter values change. Earlier requests cannot replace the results of a newer search.

## Sorting the Smurf list

Select Name or Newest first and click Search. Both modes reset the loaded list to page 1 while retaining the selected filters. GET /api/smurfs accepts sorting=name (the default) or sorting=created. Unknown sorting values return 400. The database applies name ascending or creation time descending, then the identifier for ties, before paging. The client displays the returned order across all loaded pages.

The API includes createdUtc in both list and detail DTOs as a UTC timestamp. Creation assigns it automatically; editing leaves it unchanged.

The WebClient uses Smurf types, stores, components, and API methods directly. Canonical browser routes are /smurfs, /smurfs/new, /smurfs/{id}, and /smurfs/{id}/edit. The former create/manage URLs redirect to Smurf routes to preserve bookmarks. Encyclopedia uses `/people` for its overview and `/people/{id}` for details. The client keeps API timestamps as ISO strings and displays calendar birthdays without timezone conversion.


## Edit and delete request sequences

The application coordinates validation and writes through a unit of work. The API's existing result mapping returns 400 for missing edit/delete identifiers. Direct detail retrieval returns 404 for a missing identifier.

![API edit sequence](../_generated/diagrams/behavioral/diagrams/api-edit.svg)

[Edit source](diagrams/api-edit.puml)

![API delete sequence](../_generated/diagrams/behavioral/diagrams/api-delete.svg)

[Delete source](diagrams/api-delete.puml)
