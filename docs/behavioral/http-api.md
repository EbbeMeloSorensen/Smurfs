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

## Create a photo

For [UC-038](../requirements/use-cases.md#uc-038-create-a-photo), send an authenticated `POST /api/photos` with a JSON body. Only `filePath` is required. The server trims the path and records it without accessing the file or extracting metadata.

```json
{
  "filePath": "photos/harbour.jpg",
  "title": "Harbour",
  "dateTaken": "2024-12-31T10:15:30",
  "utcOffset": "01:00:00",
  "latitude": 55.67,
  "longitude": 12.56
}
```

All optional fields accept null. For dates without a known time, see [record and correct uncertain capture dates](#record-and-correct-uncertain-capture-dates). Supply `dateTaken` as local camera time without a zone or offset. Use a separate signed time span for `utcOffset` within ±14 hours. Latitude ranges from −90 to 90 degrees and longitude from −180 to 180 degrees. Supply `altitude` in metres. Pixel `width` and `height` must be positive, EXIF `orientation` must be 1–8 and `fileSize` in bytes must be nonnegative. Use 64 hexadecimal characters for the SHA-256 `fileHash`. Other text fields include `description`, `category`, `source`, `photographer`, `copyright`, `fileType`, `cameraMake` and `cameraModel`.

The API commits the photo and first version at the same UTC instant and returns `201 Created` with the photo ID in `id` and a `Location` header of `/api/photos/{id}`. Invalid input, a blank path or unrecognized fields return 400. Missing or invalid authentication returns 401.

![Create a photo](../_generated/diagrams/behavioral/diagrams/api-create-photo.svg)

[PlantUML source](diagrams/api-create-photo.puml)

## Record and correct uncertain capture dates

Use the same calendar fields on `POST /api/photos`, `POST /api/photoregistrations` and `POST /api/photos/{id}/versions`. List and detail responses return the fields from the version visible at `knownAt`. The read-only `confirmedCaptureYear` is null unless that version identifies a single year. You can also [edit capture dates in the WebClient](#edit-capture-dates-in-the-webclient). You can try these requests in Postman using a disposable catalog.

### Register a photograph

In Postman, choose **POST**, set the URL to `https://localhost:7231/api/photos` (adjust the address to your running API), use a bearer token, and select **Body → raw → JSON**. This creates a catalog record without copying a file.

```json
{
  "filePath": "Family/holiday.jpg",
  "captureDate": {
    "precision": "Year",
    "nominalYear": 1965,
    "earliestDate": "1963-01-01",
    "latestDate": "1967-12-31"
  },
  "dateTakenEvidence": "Album covers 1963 through 1967."
}
```

Expect 201. Copy the returned `id`, then send `GET /api/photos/{id}`. Save the returned `archiveId` and `recordedAt` for the correction and historical read below. This example means circa 1965. To leave the tolerance unknown, omit both bounds and keep `nominalYear`.

| Evidence | JSON value for `captureDate` |
| --- | --- |
| Definitely 1965 | `{"precision":"Year","earliestDate":"1965-01-01","latestDate":"1965-12-31"}` |
| July 1965 | `{"precision":"Month","earliestDate":"1965-07-01","latestDate":"1965-07-31"}` |
| 14 July 1965 with unknown clock time | `{"precision":"Day","earliestDate":"1965-07-14","latestDate":"1965-07-14"}` |
| Before 15 March 1972 | `{"precision":"Range","latestDate":"1972-03-14"}` |
| On or after 4 May 1958 | `{"precision":"Range","earliestDate":"1958-05-04"}` |
| Approximately July 1965 | `{"precision":"Month","nominalYear":1965,"nominalMonth":7}` |

Bounds are inclusive. Use the exact precision spelling shown. Ranges need at least one bound. A nominal day needs all three components (`nominalYear`, `nominalMonth`, `nominalDay`). Supplied bounds must include the complete nominal period. For a known local timestamp, use `dateTaken` and optionally `utcOffset` instead. Supplying both a timestamp and a calendar object returns 400. Leave both null for an unknown date. Evidence may explain an unknown date.

### Correct the interpretation

Send `POST /api/photos/{id}/versions` using the stable photo ID in the path. Replace the sample archive ID with the one from the preceding GET.

```json
{
  "expectedArchiveId": "24d30ead-83bb-49b2-8b12-efeea9b704b3",
  "filePath": "Family/holiday.jpg",
  "captureDate": {
    "precision": "Month",
    "earliestDate": "1965-07-01",
    "latestDate": "1965-07-31"
  },
  "dateTakenEvidence": "The diary identifies the July holiday."
}
```

A correction to precision, bounds, nominal components or evidence alone can create a version. An unchanged submission returns 400. Reusing the previous archive ID after a successful correction returns 409.

The two new fields have special replacement rules for older clients. Omit `captureDate` or `dateTakenEvidence` to preserve that field. Send an explicit JSON `null` to clear it. Check the transmitted body if your serializer omits nulls. To switch from a calendar date to a timestamp include `"captureDate": null` and the new `dateTaken`. When changing a timestamp with recorded evidence, include at least one of the new fields. Review the evidence whenever changing the date.

**Resend all other metadata you want to keep**, including an existing timestamp and offset on an evidence-only edit. The original replacement rules still apply to those fields.

### Compare knowledge snapshots

1. Read `GET /api/photos/{id}`. Expect July 1965 and the diary explanation.
2. Add the first `recordedAt` as a `knownAt` query parameter in Postman. Expect the original estimate and album evidence. Encode a plus sign in a UTC offset as `%2B`.
3. Send `GET /api/photos?filePath=holiday.jpg` with that same `knownAt`. The matching row has the same historical archive ID as the detail response. At the correction's recording instant both routes return the new version.

`knownAt` selects when the catalog held an interpretation. It does not filter by the day the photograph was taken. See [calendar storage](../structural/index.md#photo-capture-date-storage) and [native backups](#calendar-dates-in-native-backups).

## List photos

For [UC-039](../requirements/use-cases.md#uc-039-list-photos), send an authenticated `GET /api/photos`. For example, `GET /api/photos?filePath=travel&title=harbour&sorting=created&pageNumber=1&pageSize=10` returns the ten newest matching photos.

| Parameter | Behavior |
| --- | --- |
| `pageNumber` | One-based, defaults to 1. |
| `pageSize` | Defaults to 25, capped at 50. |
| `filePath` | Case-insensitive substring of the recorded file path. |
| `pendingRelocation` | Set to `true` to list current managed photos outside the expected folder. Combining this with `knownAt` returns 400. |
| `title` | Case-insensitive substring of the recorded title. |
| `sorting` | `filePath` (default) orders by path. `created` orders newest registrations first. Photo ID breaks ties. |
| `knownAt` | ISO 8601 instant, defaulting to now. Use the same instant across pages for a historical snapshot. |
| `captureFrom`, `captureTo` | Inclusive local days in `YYYY-MM-DD` format. Either can be omitted. |
| `captureMatch` | `possible` (default) accepts overlap. `definite` requires containment. |
| `captureKind` | `any` (default), `dated`, `unknown`, `approximate`, `year`, `month`, `day`, `range` or `timestamp`. |

For example, `GET /api/photos?captureFrom=1965-01-01&captureTo=1965-12-31&captureMatch=definite` selects photos known to have been taken in 1965. Unsupported categories or modes, reversed bounds and bounds combined with `unknown` return 400. See [search photos by capture date](#search-photos-by-capture-date) for matching examples.

Blank path and title filters are ignored. All supplied filters must match. Each photo is visible from its first recording up to its deletion. At a version boundary the new version is returned.

A successful response returns 200 with a JSON array containing `id`, `createdAt`, `archiveId`, `recordedAt` and all [photo content fields](#create-a-photo). The `Pagination` header contains `currentPage`, `itemsPerPage`, `totalItems` and `totalPages`. Counts reflect the filters even on an empty page. Invalid instants, unsupported sorting and nonpositive paging values return 400. Missing or invalid authentication returns 401.

![List photos](../_generated/diagrams/behavioral/diagrams/api-list-photos.svg)

[PlantUML source](diagrams/api-list-photos.puml)

## Read a photo

For [UC-040](../requirements/use-cases.md#uc-040-read-a-photo), send an authenticated `GET /api/photos/{id}` using the stable photo ID. Omit `knownAt` for current knowledge or use the same instant as the photo list, for example `GET /api/photos/97052667-d998-4638-976c-1d620a6913a2?knownAt=2026-12-19T10:00:00Z`.

A successful request returns 200 with one JSON object containing the same identifiers, timestamps, file path and metadata as a [photo list entry](#list-photos). The endpoint does not read or return image bytes. An unknown ID or a photo outside its recorded lifetime returns 404. Invalid timestamps return 400. Missing or invalid authentication returns 401.

![Read a photo](../_generated/diagrams/behavioral/diagrams/api-read-photo.svg)

[PlantUML source](diagrams/api-read-photo.puml)

## Look up managed photo assets

The authenticated lookup API supports the planning step of [UC-045](../requirements/use-cases.md#uc-045-import-local-originals). All routes below start with `/api/photoassets`. POST requests carry JSON lookup criteria so paths and digests stay out of URLs. No route changes registrations, reserves a destination or verifies local image bytes.

| Method and suffix | Input | Successful response |
| --- | --- | --- |
| `GET /manifest` | None | All registered originals ordered by digest, with only `id`, `relativePath`, `fileSize` and `fileHash` |
| `GET /{id}` | Asset ID | One managed original |
| `POST /by-hash` | `fileHash` | One managed original |
| `POST /by-hashes` | `fileHashes` array of up to 500 SHA-256 digests | Distinct matches sorted by digest, omitting misses |
| `POST /by-path` | `relativePath` | Registered occupant of a managed path |
| `GET /{id}/sources` | Asset ID | Occurrences with original paths, source IDs, import times and extracted metadata. An unknown ID returns an empty list |
| `POST /sources/exists` | `sourceId`, `originalRelativePath`, `photoAssetId` | JSON boolean for the exact occurrence |

Use nonempty GUIDs and full 64-digit hexadecimal digests. Both path lookups accept slash or backslash separators. Managed destinations ignore case while source paths retain case. Absolute paths, empty components and traversal segments are invalid.

Successful reads return 200. A single missing asset returns 404. Invalid criteria return 400 and missing or rejected credentials return 401. Responses carry a no-store directive. The [integrity check](api-console.md#check-photo-repository-integrity) reads the manifest in one response. It includes assets without an active photo version and omits source and camera metadata. Full asset results include the stable ID, creation time, managed relative path, hash, byte size, file type and optional camera and image fields.

![Lookup sequence](../_generated/diagrams/behavioral/diagrams/api-photo-asset-lookup.svg)

[PlantUML source](diagrams/api-photo-asset-lookup.puml)

## Repository identity

Authenticated `GET /api/photorepository` returns a repository object (id, name, createdAt) or a null repository. Authenticated `POST /api/photorepository` accepts repository and manifestDigest. The digest is null for an empty catalog. Adoption uses PairPhotoRepository.Fingerprint over the verified manifest. The server checks catalog state and permits identical retries. Conflicting claims return 409. Only the operator's client can verify physical files.

Send `X-Smurfs-Repository-Id` with the verified GUID on photo registration, source naming and relocation. Missing or stale expectations return 409. Photo reads validate this header when supplied. Catalog-only reads remain available. The GUID does not grant authorization.

## Register a managed original

New registrations require a managed path under Photos with a four-digit year or UnknownYear, optionally one portable descriptive folder, then a filename. Reserved device names and nested descriptive folders are rejected. Restore validates year-based managed paths and retains older short paths. Source occurrence paths remain independent and may have multiple directories.

For the registration step of [UC-045](../requirements/use-cases.md#uc-045-import-local-originals), verify the original locally and retain a new operation GUID with the exact request before sending an authenticated `POST /api/photoregistrations`. The API receives metadata only. It cannot verify the local copy. Example request (illustrative digest):

```json
{
  "operationId": "c1fd7ea1-ccb9-469f-84c0-6c8c108a0b27",
  "sourceId": "2a969a59-a438-4699-ac7a-7fd047772034",
  "originalRelativePath": "Album/Scan.jpg",
  "filePath": "Photos/1973/Scan.jpg",
  "fileHash": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
  "fileSize": 24576,
  "fileType": "JPEG",
  "title": "Family gathering"
}
```

All fields shown except title are required. The source ID identifies a collection across runs. Supply relative paths with no traversal. The last source path component provides the original filename. Optional fields include `extractedMetadata` for the occurrence and [calendar dates and evidence](#record-and-correct-uncertain-capture-dates) for a new registration. Both dating fields participate in retry comparison. Use the version endpoint to correct an existing managed photo. Corrections preserve original source metadata and leave the physical location unchanged.

A new operation returns 201, a Location header and four IDs (`operationId`, `photoId`, `photoAssetId`, `photoImportSourceId`). An identical retry returns 200 with the same IDs. The server compares the typed command, so changing a field, including a path's spelling, under an existing operation ID returns 409. Invalid input returns 400. Both routes require authentication and return 401 for missing or rejected credentials.

An existing managed digest must have the same size, a matching registered destination and exactly one active photo currently linked to it. Otherwise resolve the 409 conflict before continuing. Existing photo metadata and source evidence remain unchanged. A new source occurrence adds provenance. A matching occurrence reuses the previous row. Neither case adds a photo version. The API never infers an asset from a legacy photo hash.

After a timeout, call `GET /api/photoregistrations/{operationId}` with the original ID. A 200 response supplies the stored result. A 404 means no receipt is visible yet. The initial request may still be running. Recheck before retrying and keep the original ID and payload. The client exposes `RegisterPhotoAsync` and `FindPhotoRegistrationAsync` without automatic retries.

Soft deletion preserves receipts. Clearing Photos or Entire removes them. Format 9 backs them up with their request fingerprints. After a restore, reconcile the asset and source before resuming an old operation. Never assume a missing receipt proves that a registration never existed.

![Registration and recovery](../_generated/diagrams/behavioral/diagrams/api-register-original.svg)

[PlantUML source](diagrams/api-register-original.puml)

## Source cleanup manifest

Authenticated `GET /api/photosources/{sourceId}/manifest` returns the recorded occurrences for one nonempty collection GUID, including older unnamed collections. Each row contains `path`, `assetId`, `destination`, `size` and `sha256`. The destination follows the current registered asset after relocation. The same source path may have multiple historical versions. An unknown ID returns an empty list. An empty GUID returns 400. Anonymous requests return 401.

The response disables caching. Workstation paths and local assessment results stay on the importing computer.

![Read source manifest](../_generated/diagrams/behavioral/diagrams/api-cleanup-manifest.svg)

[Diagram source](diagrams/api-cleanup-manifest.puml)

## Switch a managed photo location

Authenticated `GET /api/photoassets/{id}/placement` returns the asset ID, photo ID, active archive ID, current relative path, digest, size and the current [confirmed capture year](api-console.md#confirmed-capture-year) as `captureYear`. An asset without a unique active photograph returns 404. The batch `POST /api/photoassets/by-hashes` lookup includes `expectedFolder` and `placement` for uniquely linked originals. The latter supplies `capture` (accepted local timestamp or calendar, UTC offset and evidence), `subfolder` and `relativePath` for [inventory reports](api-console.md#inventory-reports). Treat this response as private catalog data. An unresolved date produces `Photos/UnknownYear`.

The [local relocation command](api-console.md#relocate-a-photo-original) verifies the files before authenticated `POST /api/photoassets/relocate`. The client supplies `assetId`, `archiveId`, `expectedPath`, `destination`, `fileHash` and `fileSize`. The server validates the managed layout, year and filename candidates and conditionally updates the path and its uniqueness key. Success returns 200 with true. Invalid requests return 400, unauthenticated requests 401 and stale, inconsistent or occupied placements 409. The server cannot verify client disk contents.

Photo reads expose `photoAssetId` and `managedRelativePath` for managed versions. Earlier knowledge dates preserve their own `filePath` and capture metadata while resolving the current original. Metadata edits preserve the asset link. Keep the recorded path and original byte identity unchanged when submitting a correction.

![Conditional relocation](../_generated/diagrams/behavioral/diagrams/api-relocate-photo.svg)

[Diagram source](diagrams/api-relocate-photo.puml)

## Update a photo

For [UC-041](../requirements/use-cases.md#uc-041-update-a-photo), [read the current photo](#read-a-photo) and send an authenticated `POST /api/photos/{id}/versions` using the stable photo ID. Supply the returned `archiveId` as `expectedArchiveId` and the complete replacement content.

```json
{
  "expectedArchiveId": "24d30ead-83bb-49b2-8b12-efeea9b704b3",
  "filePath": "photos/harbour.jpg",
  "title": "Copenhagen Harbour",
  "dateTaken": "2024-12-31T10:15:30",
  "utcOffset": "01:00:00",
  "latitude": 55.67,
  "longitude": 12.56
}
```

Include every optional value you want to keep. Omission clears existing values except for `desiredSubfolder` and [captureDate and dateTakenEvidence](#correct-the-interpretation), which require explicit nulls to clear. The [photo creation rules](#create-a-photo) apply to the path and metadata. Updating the path does not move or modify the image file.

A successful update returns `201 Created` with the stable `id` and new `archiveId`. Earlier knowledge snapshots retain the previous content. Invalid or unchanged input returns 400. Missing authentication returns 401. Unknown or deleted photos return 404. A stale archive ID returns 409. Reload and review the current photo before retrying.

![Update a photo](../_generated/diagrams/behavioral/diagrams/api-update-photo.svg)

[PlantUML source](diagrams/api-update-photo.puml)

## Delete a photo

For [UC-042](../requirements/use-cases.md#uc-042-delete-a-photo), send an authenticated `DELETE /api/photos/{id}` with the stable photo ID and no request body.

The API records the deletion instant and returns `204 No Content`. Repeating the request returns 204 and preserves the first deletion instant. An unknown ID returns 404. Missing or invalid authentication returns 401.

The photo disappears from current lists and detail reads. Earlier snapshots remain available through `knownAt`. The API retains all recorded versions and leaves the image file untouched.

![Delete a photo](../_generated/diagrams/behavioral/diagrams/api-delete-photo.svg)

[PlantUML source](diagrams/api-delete-photo.puml)

## Create a place

For [UC-028](../requirements/use-cases.md#uc-028-create-a-place), send an authenticated `POST /api/places` with a JSON body.

```json
{"name":"Copenhagen","latitude":55.6761,"longitude":12.5683}
```

The API trims the name. Either coordinate can be omitted or null. Latitude must be between -90 and 90 degrees and longitude between -180 and 180 degrees, inclusive. The server records the place and its initial version at the same UTC instant. A successful request returns `201 Created` with a body such as `{"id":"97052667-d998-4638-976c-1d620a6913a2"}` and a `Location` header identifying `/api/places/{id}`.

A missing, null or blank name, invalid coordinates, malformed JSON or unknown fields return `400 Bad Request`. Missing or invalid authentication returns `401 Unauthorized`.

![Create a place](../_generated/diagrams/behavioral/diagrams/api-create-place.svg)

[PlantUML source](diagrams/api-create-place.puml)

## List places

For [UC-029](../requirements/use-cases.md#uc-029-list-places), send an authenticated `GET /api/places`. For example, `GET /api/places?name=copen&sorting=created&pageNumber=1&pageSize=10` returns the ten newest matching places.

| Parameter | Behavior |
| --- | --- |
| `pageNumber` | One-based, defaults to 1. |
| `pageSize` | Defaults to 25, capped at 50. |
| `name` | Case-insensitive substring of the recorded name. Blank input leaves all names eligible. |
| `sorting` | `name` (default) orders alphabetically. `created` orders newest identities first. Place ID breaks ties. |
| `knownAt` | ISO 8601 instant, defaulting to now. Use the same value across pages for a historical snapshot. |

The API selects each version from its recording instant up to but excluding its supersession. A deleted place remains visible only before deletion. Places have no valid-time filter.

The response is `200 OK` with a flat array of objects containing `id`, `createdAt`, `archiveId`, `recordedAt`, `name`, `latitude` and `longitude`. The JSON `Pagination` header contains `currentPage`, `itemsPerPage`, `totalItems` and `totalPages`. Counts reflect the filter even when a page is empty. Nonpositive paging values, unsupported sort orders and malformed instants return `400`. Missing or invalid authentication returns `401`.

![List places](../_generated/diagrams/behavioral/diagrams/api-list-places.svg)

[PlantUML source](diagrams/api-list-places.puml)

## Read a place

For [UC-030](../requirements/use-cases.md#uc-030-read-a-place), send an authenticated `GET /api/places/{id}` using the stable place ID. Omit `knownAt` for the current version or reuse the list’s knowledge instant, for example `GET /api/places/97052667-d998-4638-976c-1d620a6913a2?knownAt=2026-12-18T12:00:00Z`.

A successful request returns `200 OK` with one object containing `id`, `createdAt`, `archiveId`, `recordedAt`, `name`, `latitude` and `longitude`. The API returns `404` if the place is unknown, has no recorded version yet or was already deleted at that instant. An invalid instant returns `400`. Missing or invalid authentication returns `401`.

![Read a place](../_generated/diagrams/behavioral/diagrams/api-read-place.svg)

[PlantUML source](diagrams/api-read-place.puml)

## Update a place

For [UC-031](../requirements/use-cases.md#uc-031-update-a-place), read the current place and send an authenticated `POST /api/places/{id}/versions` using its stable ID in the path and its `archiveId` as `expectedArchiveId`.

```json
{
  "expectedArchiveId": "24d30ead-83bb-49b2-8b12-efeea9b704b3",
  "name": "Oslo",
  "latitude": 59.91,
  "longitude": 10.75
}
```

Supply the complete replacement. The server trims the name. Omitting either coordinate or setting it to null clears that coordinate. Latitude must be between -90 and 90 degrees and longitude between -180 and 180 degrees, inclusive. The server closes the previous version and records the new one at the same UTC instant. Earlier `knownAt` queries retain the previous content.

A successful update returns `201 Created` with the stable `id` and new `archiveId`. A stale archive ID returns `409`. Reload and review the current content before retrying. An unknown or deleted place returns `404`. An empty or missing archive ID, a blank or missing name, invalid coordinates, unchanged content or unsupported fields return `400`. Missing or invalid authentication returns `401`.

![Update a place](../_generated/diagrams/behavioral/diagrams/api-update-place.svg)

[PlantUML source](diagrams/api-update-place.puml)

## Delete a place

For [UC-032](../requirements/use-cases.md#uc-032-delete-a-place), send an authenticated `DELETE /api/places/{id}` with the stable place ID and no body. The API returns `204 No Content` for an existing place, including one already deleted. Repeated requests preserve the original deletion instant. An unknown ID returns `404`. Missing or invalid authentication returns `401`.

The server sets `DeletedAt` in UTC and preserves every version. Current lists exclude the place, and current detail reads and updates return `404`. Use a `knownAt` before deletion to read the earlier history.

![Delete a place](../_generated/diagrams/behavioral/diagrams/api-delete-place.svg)

[PlantUML source](diagrams/api-delete-place.puml)

## Create a glossary term

For [UC-023](../requirements/use-cases.md#uc-023-create-a-glossary-term), send an authenticated `POST /api/terms` with a JSON body.

```json
{"name":"Atlas","description":"A collection of maps","category":"Geography","source":"Library catalogue"}
```

The API trims surrounding whitespace from `name`. The optional `description`, `category` and `source` fields accept strings or null. The server sets `CreatedAt` and `RecordedAt` to the same UTC instant. A successful commit returns `201 Created` with a `Location` header pointing to the new term and a body containing the term ID, for example `{"id":"97052667-d998-4638-976c-1d620a6913a2"}`.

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

The response is `200 OK` with a flat array of objects containing `id`, `createdAt`, `archiveId`, `recordedAt`, `name`, `description`, `category` and `source`. The JSON `Pagination` header contains `currentPage`, `itemsPerPage`, `totalItems` and `totalPages`. Counts reflect the filter even when a page is empty. Nonpositive paging values, unsupported sort orders and malformed instants return `400`. Missing or invalid authentication returns `401`.

![List glossary terms](../_generated/diagrams/behavioral/diagrams/api-list-terms.svg)

[PlantUML source](diagrams/api-list-terms.puml)

## Read a glossary term

For [UC-025](../requirements/use-cases.md#uc-025-read-a-glossary-term), send an authenticated `GET /api/terms/{id}` using the stable term ID. Omit `knownAt` for the current version or reuse the list’s knowledge instant, for example `GET /api/terms/97052667-d998-4638-976c-1d620a6913a2?knownAt=2026-12-18T12:00:00Z`.

A successful request returns `200 OK` with one object containing `id`, `createdAt`, `archiveId`, `recordedAt`, `name`, `description`, `category` and `source`. The API returns `404` if the term is unknown, has no recorded version yet or was already deleted at that instant. An invalid instant returns `400`. Missing or invalid authentication returns `401`.

![Read a glossary term](../_generated/diagrams/behavioral/diagrams/api-read-term.svg)

[PlantUML source](diagrams/api-read-term.puml)

## Update a glossary term

For [UC-026](../requirements/use-cases.md#uc-026-update-a-glossary-term), read the current term and send an authenticated `POST /api/terms/{id}/versions` using its stable ID in the path and its `archiveId` as `expectedArchiveId`.

```json
{
  "expectedArchiveId": "24d30ead-83bb-49b2-8b12-efeea9b704b3",
  "name": "World atlas",
  "description": "A collection of maps of the world",
  "category": "Reference",
  "source": null
}
```

Supply the name and description even when changing only the category or source. The server trims the name. Omitting `description` or setting it to null clears it. Omit `category` or `source` to keep its current value. Send a string to replace it or null to clear it. The server closes the previous version and records the new one at the same UTC instant. Earlier `knownAt` queries retain the previous content.

A successful update returns `201 Created` with the stable `id` and new `archiveId`. A stale archive ID returns `409`. Reload and review the current content before retrying. An unknown or deleted term returns `404`. An empty or missing archive ID, a blank or missing name, unchanged content or unsupported fields return `400`. Missing or invalid authentication returns `401`.

![Update a glossary term](../_generated/diagrams/behavioral/diagrams/api-update-term.svg)

[PlantUML source](diagrams/api-update-term.puml)

## Delete a glossary term

For [UC-027](../requirements/use-cases.md#uc-027-delete-a-glossary-term), send an authenticated `DELETE /api/terms/{id}` with the stable term ID and no body. The API returns `204 No Content` for an existing term, including one already deleted. Repeated requests preserve the original deletion instant. An unknown ID returns `404`. Missing or invalid authentication returns `401`.

The server sets `DeletedAt` in UTC and preserves every version. Current lists exclude the term, and current detail reads and updates return `404`. Use a `knownAt` before deletion to read the earlier history.

![Delete a glossary term](../_generated/diagrams/behavioral/diagrams/api-delete-term.svg)

[PlantUML source](diagrams/api-delete-term.puml)

## Export an Encyclopedia dataset

Send an authenticated `GET /api/encyclopedia/export?scope=Entire` for one consistent JSON snapshot. The export, check and native import routes accept the same `scope` query parameter. Omitting it retains the original People behavior.

Every new export uses `formatVersion` 10 and an explicit `scope` matching the first column. Each listed array is required even when empty. Single-scope files omit all other collections.

| Scope | File | Contents |
| --- | --- | --- |
| `People` | `people.json` | `people`, `personVersions`, `personRelations` and `personRelationVersions` |
| `Glossary` | `glossary.json` | `terms`, `termVersions`, `termRelations` and `termRelationVersions` |
| `Places` | `places.json` | `places` and `placeVersions` |
| `Photos` | `photos.json` | `photos`, `photoVersions`, `photoAssets`, `photoImportSources`, `photoSourceCollections`, `unnamedPhotoSourceIds`, `photoRegistrationReceipts`, `photoBulkReceipts` and optional `photoRepository` |
| `Entire` | `encyclopedia.json` | All eighteen arrays and optional `photoRepository` |

### Photo catalog recovery

The optional version field `desiredSubfolder` names one safe component below the year. Omission on edit retains the previous value. Explicit null selects the year alone. New managed registrations default to the folder in the managed path. A version edit leaves `PhotoAsset.RelativePath` and the original file unchanged.

For Photos or Entire, validate with `POST /api/encyclopedia/import?scope=Photos&dryRun=true` using the exported JSON as the body. Replace `Photos` with `Entire` for a combined file. Check `backupRepositoryId`, counts, omissions, issues and target occupancy. Validation checks normalized names, unnamed IDs and receipt links even for an independent copy. Choose **Restore purpose** in Data tools or supply one of the following query values with `dryRun=false`.

- `purpose=DisasterRecovery` restores the original pairing when present. Recover the matching physical repository separately and verify it with `check-photos`.
- `purpose=IndependentCopy` restores history without activating the original identity. Copy the originals into a separate unmarked root. Run `configure-repository --root PATH --adopt` against the independent API to verify the copy and assign a new identity.

Older photo backups report `missingPhotoCatalog` and restore without invented names, receipts or pairing. Even a repository row or unused source name blocks restore. Clearing Photos or Entire removes all these records in one transaction. Back up files and local configuration separately. Clear and restore leave credentials, source bindings, defaults, journals, markers and image bytes alone.

Glossary and combined exports preserve both term IDs, the description and recording interval of every assertion, including deleted relationships and superseded assertions.

The response is a `200 OK` JSON attachment. Each file includes `formatVersion`, the selected identities including deleted rows, and all their versions including superseded rows. Original IDs, timestamps, nulls and temporal bounds are preserved. Legacy import references remain outside the file. Identities are ordered by creation time and versions by recording time, oldest first with IDs breaking ties. Unauthenticated requests return `401`.

## Check Encyclopedia data

Send an authenticated `GET /api/encyclopedia/check` for counts and findings from a consistent read-only snapshot. The check covers active identities and current versions in the requested scope. People checks include past valid-time intervals. Glossary and Places checks flag missing or multiple current versions, blank names and invalid recording times. Glossary and Entire checks count active term relations (`termRelations`) and their current versions (`termRelationVersions`). Each active relation requires one current version, distinct active terms, a nonblank description and a recording time within the relation lifetime. Findings include the relation ID, the affected version ID when available and a linkable active term ID when possible. Places checks also validate coordinates. Photos checks require one current version per active registration and validate the recording interval, path and metadata without accessing the file. The check skips soft-deleted identities and reports active relations that refer to inactive participants.

Findings include missing versions, invalid or overlapping intervals, gaps in lifelines, inconsistent or out-of-range lifespan bounds, identical adjacent profiles, and invalid relation assertions. Each finding includes a rule code, record identifiers, and any relevant interval dates and archive IDs. The check applies rules that can be evaluated from stored data.

### Calendar dates in native backups

Formats 8 through 10 preserve [capture dates and supporting evidence](../structural/index.md#photo-capture-date-storage) for each current and historical photo version in Photos and Entire. A version can carry a local `dateTaken` timestamp or a `captureDate` object. When both are absent or null the date is unknown. A timestamp retains its original local time and separate `utcOffset`.

This fragment represents a photograph estimated to be from 1965 with possible dates from 1963 through 1967.

```json
{
  "dateTaken": null,
  "captureDate": {
    "precision": "Year",
    "earliestDate": "1963-01-01",
    "latestDate": "1967-12-31",
    "nominalYear": 1965,
    "nominalMonth": null,
    "nominalDay": null
  },
  "dateTakenEvidence": "The album covers the years 1963 through 1967."
}
```

Use `Year`, `Month`, `Day` or `Range`. For a known year or month use its full calendar bounds. A known day has equal bounds. A range includes both endpoints and may have one open end. An estimate has nominal components matching its precision. Its optional bounds must contain the entire nominal period. A nominal year alone with no bounds means “circa” with no assumed tolerance.

Validation and restore reject inconsistent bounds, competing date representations and new calendar data or evidence labelled as a pre-8 backup. Invalid rows block the whole restore. Format 7 retains its existing timestamp and asset semantics. A legacy photo metadata edit carries calendar information and evidence forward. See the [correction rules](#correct-the-interpretation) for changing a documented timestamp.

![Photo capture date round trip](../_generated/diagrams/behavioral/diagrams/photo-date-backup.svg)

[Diagram source](diagrams/photo-date-backup.puml)

## Restore a native Encyclopedia export

Send the matching native JSON file to `POST /api/encyclopedia/import?scope=Glossary&dryRun=true` or select another scope. The default dry run checks counts, IDs, references and bounds without writing. Term and place histories must have a nonblank name per version and contiguous UTC intervals from creation to one open version. A malformed file or scope mismatch returns `400`.

The importer accepts formats 6 through 10 for every matching scope. It also accepts the original People format 1 without a scope, Glossary formats 2 and 4, Places format 3, Photos format 5 and combined formats 2 through 5. Formats 2 and 3 omit term relationships. Older single-scope files outside People may include four empty People arrays.

Glossary and Entire Encyclopedia backups preserve `category` and `source` on each term version, including earlier versions. Null values are omitted from JSON. Missing fields in older backups restore as null.

Each place version records its name, nullable latitude and nullable longitude. Coordinates must satisfy the same bounds as [place creation](#create-a-place). Older format 2 `Entire` files remain supported. The report sets `legacyEntire` to true for these files and the WebClient warns that they contain no Places. Combined files in formats 2, 3 and 4 set `missingPhotos` to true. The WebClient warns that these backups cannot restore photo registrations. All four collections must be empty before any combined restore.

Formats 7 through 10 include unlinked assets. Each non-null `photoAssetId` on a version and every source occurrence must reference an included asset. Asset and source arrays are ordered by ID. Validation checks SHA-256 uniqueness, file sizes, UTC timestamps, relative paths and source occurrences. Managed paths ignore case and separator differences. Original paths preserve case. A source collection, normalized original path and asset identify one occurrence.

Photos and Entire files from formats 5 and 6 set `missingPhotoAssets` in the restore report. They restore registrations without managed links. Older formats cannot include asset or source arrays or non-null asset links. Existing assets alone block restore. Clearing Photos or Entire removes source occurrences and assets in the same transaction as registrations.

Photos and Entire backups preserve paths, metadata, original IDs, deleted photos and all recording intervals. Validation applies the [photo creation rules](#create-a-photo) to each version and checks its parent ID and continuous history. Back up the image files separately. No operation reads, writes or deletes the image files.

Set `dryRun=false` to repeat validation and restore. Only the selected scope must be empty, including deleted rows and, for People, legacy import references. Existing data in that scope returns `409`. The server checks emptiness and restores all selected collections in one transaction. Other scopes remain untouched.

## Import a legacy glossary

For [UC-037](../requirements/use-cases.md#uc-037-import-a-legacy-glossary), send JSON with a bearer token. Preview first, then repeat with the same source name and body to commit.

```text
POST /api/terms/import?source=legacy-glossary
POST /api/terms/import?source=legacy-glossary&dryRun=false
```

```json
{
  "Records": [
    {"Id":1,"Term":"API","Category":"Software","Description":"A programming interface","Source":"Handbook","Created":"2020-07-29T09:02:19.804282Z"},
    {"Id":2,"Term":"Application Programming Interface","Created":"2020-07-29T09:02:19Z"}
  ],
  "RecordAssociations": [
    {"Id":3,"SubjectRecordId":1,"ObjectRecordId":2,"Description":"is an abbreviation for","Created":"2020-07-29T09:02:20Z"}
  ]
}
```

Supply 1–25,000 records and up to 25,000 associations in at most 20 MiB. For terms alone, send an empty association array or a bare array of records. Use unique nonempty GUIDs or positive integers within each collection. Each association needs a nonblank description and two distinct participants in the supplied records. A dangling reference rejects the entire file.

The API trims the required term name and association description. It preserves optional category, description and source text. Each required ISO `Created` timestamp becomes both the UTC creation time and the first recording time. Timestamps without offsets use UTC. The query parameter `source` identifies the dataset independently of the `Source` text on each term. Use 1–64 ASCII letters, digits, hyphens or underscores. Matching ignores case and surrounding whitespace.

A successful response returns 200 with counts for new, imported and unchanged terms, changed and deleted source IDs, and a `recordAssociations` summary for object input. Stable local IDs depend on dataset source, entity kind and legacy ID. Reruns compare terms with the initial version, preserve local edits and skip known associations and deleted identities. New associations require active terms. To add missing relations after importing terms alone, resubmit the complete object with both arrays under the same source name. Check `recordAssociations.newRecords` in the preview and `recordAssociations.imported` after committing. Preview writes nothing. A commit saves all new rows together. Invalid input returns 400 with one-based row numbers for record issues. Missing authentication returns 401. A conflicting concurrent write returns 409.

![Legacy glossary import](../_generated/diagrams/behavioral/diagrams/api-import-terms.svg)

[PlantUML source](diagrams/api-import-terms.puml)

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

## Create a term relation

For [UC-033](../requirements/use-cases.md#uc-033-create-a-term-relation), send an authenticated `POST /api/terms/relations` with the stable IDs of two active glossary terms.

```json
{
  "subjectTermId": "f99f52b8-2314-45f2-a4ef-343eb1a18298",
  "objectTermId": "a22ebbf1-9c55-42e5-b572-d706a4b528ff",
  "description": "contains"
}
```

The description reads from subject to object. The server trims it and records the relationship and its first version at one UTC instant. A successful response returns `201 Created` with the relationship `id` and version `archiveId`.

Missing, empty, identical, unknown or deleted term IDs, a blank description or unsupported fields such as `validFrom` and `validTo` return `400 Bad Request`. Missing or invalid authentication returns `401 Unauthorized`.

![Create a term relation](../_generated/diagrams/behavioral/diagrams/api-create-term-relation.svg)

[PlantUML source](diagrams/api-create-term-relation.puml)

## Read term relations

For [UC-034](../requirements/use-cases.md#uc-034-read-term-relations), send an authenticated `GET /api/terms/{id}/relations`. Use the stable term ID. The optional `knownAt` instant defaults to now. Use the same instant across pages to read a snapshot. There is no valid-time filter.

The API returns `200 OK` with a flat array ordered by relation ID and a `Pagination` header. The one-based `pageNumber` defaults to 1. The default `pageSize` is 25 and the maximum is 50. Each row includes `id`, `archiveId`, `description`, `subjectTermId`, `objectTermId`, `subjectName` and `objectName`. Incoming and outgoing relations retain their original direction. The assertion and both terms must be visible at the selected instant.

A visible term with no matches returns an empty array. A term unknown or deleted at the selected instant returns `404`. Invalid timestamps and nonpositive paging parameters return `400`. Missing or invalid authentication returns `401`.

![Read term relations](../_generated/diagrams/behavioral/diagrams/api-read-term-relations.svg)

[PlantUML source](diagrams/api-read-term-relations.puml)

## Revise a term relation

For [UC-035](../requirements/use-cases.md#uc-035-revise-a-term-relation), [read the current relations](#read-term-relations) and send an authenticated `POST /api/terms/relations/{relationId}/versions`. Use the relation's `id` in the path and its `archiveId` in the body.

```json
{
  "expectedArchiveId": "24d30ead-83bb-49b2-8b12-efeea9b704b3",
  "description": "includes"
}
```

The API trims the wording and preserves both participants and their direction. A successful response returns `201 Created` with the same `id` and a new `archiveId`. Earlier `knownAt` queries retain the previous wording.

A stale archive ID returns `409`. Reload the current relation before retrying. An unknown or deleted relation returns `404`. A missing or empty archive ID, a blank description, inactive participants or unsupported fields such as participant IDs or validity dates return `400`. Missing or invalid authentication returns `401`.

![Revise a term relation](../_generated/diagrams/behavioral/diagrams/api-revise-term-relation.svg)

[PlantUML source](diagrams/api-revise-term-relation.puml)

## Delete a term relation

For [UC-036](../requirements/use-cases.md#uc-036-delete-a-term-relation), send an authenticated `DELETE /api/terms/relations/{relationId}` without a body. Use the stable relation `id` from [the relations list](#read-term-relations).

The API returns `204 No Content` for an existing or previously deleted relation. Repeated deletion preserves the original deletion instant. Both terms remain available. Current lists hide the relation, while earlier `knownAt` queries retain its recorded history. An unknown ID returns `404`. Missing or invalid authentication returns `401`.

![Delete a term relation](../_generated/diagrams/behavioral/diagrams/api-delete-term-relation.svg)

[PlantUML source](diagrams/api-delete-term-relation.puml)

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

For [UC-014](../requirements/use-cases.md#uc-014-clear-encyclopedia), send an authenticated `DELETE /api/encyclopedia/clear/{scope}` with `People`, `Glossary`, `Places`, `Photos` or `Entire` and no body. The WebClient uses this explicit route so older servers reject scoped clears. The original `DELETE /api/encyclopedia` defaults to People.

Clearing permanently removes the selected identities and all history, including deleted and superseded rows. Clearing People also removes legacy import references. A combined clear commits all four collections together or rolls everything back. The response is `200 OK` with per-table counts. Empty tables return zero. VillageLife, Identity and migration history remain untouched.

![Encyclopedia clear sequence](../_generated/diagrams/behavioral/diagrams/api-clear-encyclopedia.svg)

[PlantUML source](diagrams/api-clear-encyclopedia.puml)

## WebClient People page

The People tab opens the authenticated `/people` page. **Bitemporal view** contains **Valid on** and **Known at**. **Valid on** starts at today's UTC date. **Today** appears when the picker differs from today's date and resets it. **Known at** starts at **Current knowledge**. Choosing **Historical snapshot** reveals a local date and time picker. The WebClient sends the corresponding UTC instant.

Use **Name contains**, **Include dead**, and **Sorting** under **Filters**. **Search** applies both timeline settings and the filters, restarts at the first page, and loads more results as you scroll. The WebClient sends the name filter as `fullName`. **Include dead** finds deceased people by their last recorded profile and marks their names with a skull icon labeled **Deceased**. Rows with a gap in their profile timeline are labeled **No profile for this date**.

## WebClient Map page

The authenticated route `/map` reads all pages of places and photos in batches of 50. Both requests use the same optional `knownAt` instant. OpenLayers projects longitude and latitude onto OpenStreetMap tiles. The client filters the displayed labels locally and excludes incomplete coordinates. The browser history entry stores the layers, applied filters, center and zoom for return navigation. Details links carry the selected instant for read-only access.

## WebClient Photos page

The **Photos** tab opens the authenticated `/photos` page. Each row links to a photo by file path. Filter by **File path contains** and **Title contains**, choose file path order or **Newest first**, then select **Search**. Scroll to load more results. On narrow screens the filter button reveals the controls. Open a photo to inspect its metadata. **Back to Photos** restores the applied search. A **Historical snapshot** keeps the list and details read-only at the same knowledge instant.

Under **Current knowledge**, choose **Create photo**. Only the file path is required. The form registers the path and metadata without uploading or opening the file. For **Date and camera time**, enter local camera time as `YYYY-MM-DD HH:mm:ss` and an optional UTC offset such as `+01:00`. Coordinates accept a decimal point or comma. Creation returns to the filtered list.

**Edit photo** loads all recorded fields. Clear an optional field to remove it. If another edit has changed the version, copy any edits to keep before choosing **Reload photo**. **Delete photo** asks for confirmation, preserves the file and keeps earlier versions available in historical views.

The client uses the Photos API for [creation](#create-a-photo), [paging](#list-photos), [details](#read-a-photo), [updates](#update-a-photo) and [deletion](#delete-a-photo).

### Search photos by capture date

1. Open **Photos** and expand **Filters** on a narrow screen. Leave **Capture date** at **All photos**.
2. Enter `1965` in both **Captured from** and **Captured through**. Choose **Possibly in period** and **Search**. The WebClient expands the year to 1 January through 31 December.
3. Switch to **Definitely in period** and search again. Compare the results below for the same year.

| Recorded capture date | Possibly in 1965 | Definitely in 1965 |
| --- | --- | --- |
| July 1965 or a camera timestamp in 1965 | Yes | Yes |
| Circa 1965 with limits from 1963 to 1967 | Yes | No |
| On or before 1 January 1965 | Yes | No |
| Circa 1970 without limits | Yes | No |
| Unknown or a day in 1966 | No | No |

A nominal estimate suggests a date but places no limit on its own. A photo without any date is excluded whenever you specify a period. Select **Unknown date** to find those photos, even if they have dating evidence. **Has a date** includes estimates. **Approximate** selects estimates at any precision. **Year**, **Month and year** and **Day without time** select the recorded precision, including estimates at that precision.

Use `1965-07` in both fields for July or `1965-07-14` for one day. Leave one end blank for an open search. For example, **Definitely in period** with only **Captured through** requires a known latest day on or before that limit. Camera timestamps use the local day recorded by the camera.

Combine these filters with path, title and sorting. **Known at** selects which version to search, so a historical snapshot may give different matches after a correction. Search starts on page one. The URL keeps the applied filters when you open a photo and return. Choose **Clear date filters** and then **Search** to keep the other criteria.

### Edit capture dates in the WebClient

The Photos list shows the capture date under each title or path. Select a photo to read the date and **Dating evidence** together. Historical views show the version visible at the selected time and are read-only.

1. Choose **Current knowledge**, open the photo and select **Edit photo**. The same fields appear under **Capture** in **Create photo**.
2. Choose **Date precision**. For an album labelled July 1965, select **Month and year** and enter `1965-07`. Leave **Approximate** unchecked if the month is certain.
3. If July is a guess, check **Approximate**. For example, enter `1965-06-01` and `1965-08-31` if the family remembers that summer. Leave either or both limits empty when unknown. Limits must include the whole estimated period.
4. In **Dating evidence**, describe the source and your reasoning, for example "Album page 4, summer holiday. July is my best guess." Choose **Save changes**. Check the date, any limits and the note in the refreshed details.

| Date precision | What to enter |
| --- | --- |
| Unknown | Clears the capture date. Keep the note for later research or clear it separately. |
| Year | `1965` |
| Month and year | `1965-07` |
| Day without time | `1965-07-14` |
| Date and camera time | Local time such as `1965-07-14 16:30:00` and a separate UTC offset if known |
| Date range | One or two inclusive dates in `YYYY-MM-DD` format. A latest date alone means "on or before". |

Changing precision resets the date inputs. Switching away from camera time clears its offset. Year, month and day accept estimates. A range needs no preferred date. You can also edit just the evidence. If someone else saves first, copy your draft before reloading the latest version.

Saving [creates a version](#record-and-correct-uncertain-capture-dates) and leaves managed files in place. Check the [confirmed capture year](api-console.md#confirmed-capture-year) before previewing relocation. A range spanning multiple years or missing a boundary gives `UnknownYear`.

![Editing a photo date and evidence](../_generated/diagrams/behavioral/diagrams/webclient-photo-dates.svg)

[Diagram source](diagrams/webclient-photo-dates.puml)

### Photo collections

Authenticated `POST /api/photosources/rename` accepts `id`, `expectedName` and `newName`. Include the verified repository GUID in `X-Smurfs-Repository-Id`. The catalog updates only the matching ID and current display name. A missing ID in the catalog, stale name or occupied normalized name returns 409. Invalid fields return 400. A successful response returns the same ID with its new name and leaves occurrences intact.

Authenticated `GET /api/photosources` lists catalog IDs and names. Authenticated `POST /api/photosources` accepts `{"name":"Inbox"}` with an optional `sourceId` to adopt an existing identity. Names are case-insensitive and limited to 100 characters. Leading or trailing whitespace, control characters, colons and path separators are invalid. Repeating a matching request reuses the ID. Conflicting name and ID mappings return HTTP 409. Folder paths stay on the importing computer.

![Resolve a photo collection](../_generated/diagrams/behavioral/diagrams/api-photo-sources.svg)

[Diagram source](diagrams/api-photo-sources.puml)

### Review pending relocations

1. Open **Photos**, choose **Current knowledge**, select **Pending relocations only** and choose **Search**. Combine the selection with title, recorded path and capture filters. The count covers all matching pages. Each matching row shows the current managed path and expected folder.
2. Open a photo to compare the recorded path with the current asset location and review the evidence under **Import provenance**. Choose **Edit photo**. Enter one **Descriptive folder**, such as `Holiday in Italy`, or choose **Clear folder** for the year alone. Avoid path separators, reserved device names, surrounding spaces and trailing dots. Names are limited to 255 characters.
3. Review **Proposed folder** before saving. For example, a confirmed 1973 date and `Rome` give `Photos/1973/Rome`. Refining 1973 to May 1973 retains that location. A range spanning 1972 through 1974 gives `Photos/UnknownYear/Rome`.
4. Save the new version. If another edit won, copy any changes you want to keep and choose **Reload photo**. Returning to Photos repeats the selection. A correction that matches the registered directory removes the photo from the pending results.

`GET /api/photos?pendingRelocation=true` applies the selection before paging. `expectedFolder` comes from the requested version and `differsFromExpectedFolder` compares it with the current registered path. The historical comparison is informational. The report describes catalog differences and cannot confirm the presence or integrity of files. Physical relocation remains a separate console operation.

### Inspect a managed photo

Source rows include nullable `sourceName`. The WebClient shows the name with an expandable collection ID or the ID alone for unnamed collections.

Open **Photos**, filter by part of the recorded file path or title, and select the file path. **Managed original** identifies the asset by GUID and shows the path recorded with the photo version alongside the current repository-relative path. The file type, dimensions, size in bytes and SHA-256 come from the registered asset. The recorded photo fields below can differ from current asset data.

Under **Current knowledge**, compare **Expected folder** with **Current managed path**. The expected folder uses the selected photo version’s `confirmedCaptureYear` or `Photos/UnknownYear` when its date spans years or lacks either bound. The version’s optional `desiredSubfolder` follows the year. Clearing it selects the year alone. **Current** means those folders agree in the database. **Relocation pending** means they differ. Compare the managed path with File Explorer under your repository root or use [check-photos](api-console.md#check-photo-repository-integrity) to verify the bytes. This page never opens local files, serves image previews or relocates anything.

**Import provenance** lists each recorded source occurrence with its original filename, source-relative path, collection GUID and import timestamp. Expand **Extracted metadata** for the recorded evidence. JSON is formatted for readability. Other text is displayed literally. Multiple rows can represent different filenames or collections that supplied the same original. Missing metadata and an empty occurrence list are shown explicitly.

The selected photo version supplies the asset ID. The WebClient then requests the [managed original and sources](#look-up-managed-photo-assets) independently. Use **Retry original** or **Retry provenance** if one request fails. An unlinked legacy registration skips both requests even when its recorded path matches an asset.

For a **Historical snapshot**, the recorded path and photo metadata reflect the chosen knowledge instant. The linked asset location and provenance show current catalog data. The folder for the snapshot date is informational. Switch to current knowledge to assess relocation. When editing a managed photo, the recorded path, byte size and hash are read-only.

![Inspect managed photo details](../_generated/diagrams/behavioral/diagrams/webclient-managed-photo.svg)

[Diagram source](diagrams/webclient-managed-photo.puml)

## WebClient Places page

The **Places** tab opens the authenticated `/places` page. **Search** applies the name filter, sort order and **Known at** selection together. The filter button reveals the controls on narrow screens. The list shows only place names. Scroll to load more matches. Open a place to see its coordinates and use **Back to Places** to restore the applied search. A **Historical snapshot** uses the selected local date and time and keeps both views read-only.

Under **Current knowledge**, choose **Create place** and enter a name. Latitude and longitude are optional. Use a decimal point or comma. Creating a place returns to the Places list with the applied search and sort order. **Edit place** saves the complete name and coordinates with the current archive ID. Clear either field to remove that coordinate. If another edit has changed the version, copy any edits to keep before choosing **Reload place**. **Delete place** asks for confirmation and preserves earlier snapshots.

The client uses the Places API for [creation](#create-a-place), [paging](#list-places), [details](#read-a-place), [updates](#update-a-place) and [deletion](#delete-a-place).

## WebClient Glossary page

The **Glossary** tab opens the authenticated `/glossary` page. On narrow screens, use the filter button to show or hide the controls. Under **Glossary view**, choose **Current knowledge** or **Historical snapshot**. For a snapshot, enter a local date and time. **Search** applies this selection, **Name contains** and **Sorting** together. The client sends the selected UTC instant as `knownAt`. Scrolling loads more matches.

The list shows only term names. Open a term to read its category, description and source. **Back to Glossary** restores the applied search. A historical snapshot is read-only. With current knowledge, **Create term** opens a form for a required name and optional category, description and source. Creating a term returns to the Glossary list with the applied search and sort order. **Edit term** submits the complete content and the archive ID from the detail view. Clear any optional field to remove its value. If the version has changed, copy any edits to keep before choosing **Reload term**. **Delete term** asks for confirmation and returns to the list after soft deletion.

### Term relations

The **Relations** section on term details shows each relationship from subject to object. For example, **Atlas contains Map** reads the same way on either term. Select the linked name to open the other term. The link keeps the applied Glossary search and the exact historical instant. Scroll for more [relations](#read-term-relations). A historical snapshot is read-only.

Under **Current knowledge**, choose [**Add relation**](#create-a-term-relation). Enter part of the other term’s name and choose **Find terms**. Use **Load more terms** if needed. Select the other term, choose which term starts the description and enter the wording between the two names. Choose **Save relation**. Term relations have no validity dates.

[**Edit**](#revise-a-term-relation) changes the wording while keeping the participants and direction fixed. If another edit has changed the relation, copy any wording to keep before choosing **Reload relations**. Confirm [**Delete**](#delete-a-term-relation) to remove the relation from both current lists. Both terms and earlier snapshots remain available.

The workflows use the glossary API for [creation](#create-a-glossary-term), [paging](#list-glossary-terms), [details](#read-a-glossary-term), [updates](#update-a-glossary-term) and [deletion](#delete-a-glossary-term).

## WebClient Encyclopedia data

Open **Data tools** from the navigation bar at `/data-tools`. Old `/people/data` bookmarks redirect here. **Scope** defaults to **People**. Select **Glossary** for terms, **Places** for places, **Photos** for photo registrations, managed assets and import sources, or **Entire Encyclopedia** for all four datasets. The choice applies to every tool.

- **Export JSON** downloads the selected history.
- **Import** accepts a file exported for the same scope. **Validate file** previews counts and issues. Restore becomes available only after successful validation against an empty target scope. Changing the file or scope invalidates the preview.
- **Check data** reports active counts and findings for the selected scope without writing. Follow links to available records.
- **Clear data** requires typing `CLEAR PEOPLE`, `CLEAR GLOSSARY`, `CLEAR PLACES`, `CLEAR PHOTOS` or `CLEAR ENCYCLOPEDIA` and choosing **Confirm clear**. Changing scope cancels confirmation. Clearing keeps the selected file but requires a fresh validation.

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

## Bulk photo operations

![Bulk review and confirmation](../_generated/diagrams/behavioral/diagrams/photo-bulk.svg)

[Diagram source](diagrams/photo-bulk.puml)

Use the current Photos list. Select individual rows, the loaded rows or all matching results up to 1,000. A changed filter resets the selection. Choose Replace, Fill missing or Clear for each field. Append adds a line to the description or date evidence. Use a year, month, day or inclusive range such as `1950-01-01..1953-12-31`. Replacing a timestamp removes its time and offset. Review existing and proposed values, unchanged rows and pending destinations before confirming. Refresh after saving. A historical view is read-only.

**Browse folders** groups all managed photos independently of filters. Select a year or descriptive folder to see members. Rename or clear the desired folder for the whole group. When the destination already contains photos, explicitly confirm the merge. Use a distinct intermediate name for a case-only correction. An empty logical group disappears. Physical relocation remains a separate console operation.

`GET /api/photos/folders` accepts optional `knownAt`. Each member has an ID, archive ID and file path. Historical groups omit live pending assessments. Send `POST /api/photos/bulk/preview` with a fresh `operationId`, `selection` mapping each photo GUID to its archive GUID and `edits` such as `[{"field":"description","mode":"append","value":"Family album"}]`. Supported modes are `set`, `clear`, `fill` and restricted `append`. Use `date` instead of `value` for calendar data. An optional `sourceFolder` binds a whole-group rename or clear to its complete membership.

Post the same body to `/api/photos/bulk/apply` with the returned `preview`, `confirm` set to true and explicit `merge` for an occupied folder target. A conflict rejects the transaction. Changed photos receive new archives together. An unchanged photo keeps its archive. If a response is lost, retry the identical approved body or query `GET /api/photos/bulk/{operationId}`. A committed result contains the created archive IDs. Keep the operation ID private and use a new ID for a different request.
