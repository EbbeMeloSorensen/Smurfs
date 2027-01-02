# Structural perspective

The [traceability matrix](../_generated/traceability.md) connects the design views below to requirements and evidence. The [use case model](../requirements/use-cases.md) describes the externally visible goals.

## Project dependencies

This solution-wide view shows the production and test projects in `Smurfs.sln`. An arrow points from a project to a project it directly references in its `.csproj` file. The diagram includes explicit references even when a transitive route also exists. Package dependencies and type relationships are covered separately or outside this view.

![Smurfs solution project dependencies](../_generated/diagrams/structural/diagrams/project-dependencies.svg)

[PlantUML source](diagrams/project-dependencies.puml)

See [Projects](../_generated/projects/index.md) for project responsibilities and direct project and NuGet references.

## Conceptual domain

[Smurf](xref:Smurfs.Domain.VillageLife.Smurf), [Pet](xref:Smurfs.Domain.VillageLife.Pet), and [Village](xref:Smurfs.Domain.VillageLife.Village) are public domain classes in the `VillageLife` model. This selective class model omits storage identifiers. Assigning a Smurf name requires non-whitespace text and at most 20 characters. Health has no range validation. A Smurf has an optional Pet; multiple Smurfs may share it. Village exposes a mutable collection. [ADR 0001](../decisions/0001-village-membership.md) establishes optional single-village membership and navigation from Village to Smurfs only. Plain CLR collections still permit conflicting memberships, a known implementation limitation. EF tracking represents membership with a single optional shadow VillageId foreign key; Smurf has no reverse village reference.

![Conceptual domain model](../_generated/diagrams/structural/diagrams/domain-model.svg)

Source: [domain-model.puml](diagrams/domain-model.puml).

`Term`, `Photo` and `Place` provide stable identities across versions. Each version links to its identity through `TermId`, `PhotoId` or `PlaceId` and has an archive ID. `TermVersion` and `PlaceVersion` require a `Name`. `PhotoVersion` requires a `FilePath`. `TermVersion` and `PhotoVersion` have an optional description. `PlaceVersion` has optional latitude and longitude coordinates. All three version types track only transaction time, from `RecordedAt` (inclusive) to `SupersededAt` (exclusive). Terms, places and photos have persistence mappings. The SQLite and PostgreSQL `AddTermCategoryAndSource` migrations add nullable text columns for `TermVersion.Category` and `TermVersion.Source`. Existing versions retain null values. Editing a term carries each value into the new version unless the caller replaces or clears it.

`PhotoVersion` can record a title, category, source, photographer and copyright notice alongside the description. `DateTaken` records the local capture time. A missing `UtcOffset` means the offset is unknown. Both are independent of the recording interval. Optional technical metadata includes GPS coordinates and altitude, pixel dimensions and EXIF orientation, camera make and model, file size, format and a SHA-256 file hash.

`TermRelation` identifies a relationship between terms. It records creation and optional soft deletion in UTC and has no valid-time interval. `TermRelationVersion` records a description from the subject term to the object term. Its transaction-time interval includes `RecordedAt` and excludes `SupersededAt`. The SQLite and PostgreSQL `AddTermRelations` migrations map these types to `TermRelations` and `TermRelationVersions`. The archive ID identifies each assertion. Foreign keys restrict deletion of the relation and both terms. A unique index on `(RelationId, SupersededAt)` permits at most one current assertion. `IUnitOfWork.Terms` checks active participants, replaces the expected assertion atomically and soft-deletes current relationships when either term is deleted.

The Encyclopedia model has one [Person](xref:Smurfs.Domain.Encyclopedia.Person) identity for each individual. A [PersonVersion](xref:Smurfs.Domain.Encyclopedia.PersonVersion) belongs to that identity and records a profile over a valid-time interval. `RecordedAt` and `SupersededAt` determine when that version was part of the recorded timeline. A nullable UTC `Person.DeletedAt` hides the person while preserving versions and import identity.

| Attribute | Meaning |
| --- | --- |
| `ValidFrom` | First calendar date on which the profile applies in the recorded timeline, inclusive. |
| `ValidTo` | First calendar date on which the profile ceases to apply, exclusive. `9999-12-31` denotes an open end. |
| `LatestPossibleBirthDate` | Latest date by which the person could have been born. Null means the bound is unknown. |
| `EarliestPossibleDeathDate` | Earliest date on which the person could have died. Null means the bound is unknown. |

At a given `knownAt`, the People query derives the possible-lifespan window from the earliest `ValidFrom` and latest `ValidTo` among versions visible at that instant. It selects the profile effective on `validOn` separately. Inclusion means the person is a candidate for the selected date within the recorded timeline. Profile values can reflect observations or working assumptions. The read service filters, counts, orders, and pages in the database.

When creating a person, the API defaults an omitted `validFrom` to today's UTC calendar date. A colleague registered this way can have a current address and will be absent from earlier lookups. A historical person can instead start with an explicit interval covering when they might have lived. The calendar date type supports CE dates from `0001-01-01`.

The lifespan bounds are person-wide assertions. At a given recording instant, each bound has the same value across the person's visible versions. Null represents an unknown bound. On creation, the initial interval serves as both the first and last interval. A supplied birth bound must fall within that interval, and a supplied death bound may also equal its finite end. Retroactive correction applies the birth check to the first resulting interval and the death check to the last. Changing either bound re-records the remaining timeline with the new value.

A prospective update splits the latest validity interval, inherits both bounds, and requires at least one profile field to change. The new boundary must fall after a known birth bound and on or before a known death bound. A retroactive update replaces covered profiles and can extend or narrow the outer interval. It rejects gaps in a reviewed timeline and prevents an added or corrected profile from being adjacent to an identical profile. Both update operations preserve recording history and commit in one transaction.

A `PersonRelation` identifies one relationship over one valid-time interval. Separate occurrences, such as two marriages between the same people, have separate relation identities. Each relation has exactly one non-superseded `PersonRelationVersion`. Its version holds the subject and object references, directional description, validity dates, and recording dates.

Creation starts the first version's recording interval at the relation's UTC creation timestamp. A correction supersedes the current version and records its replacement under the same relation ID. Earlier versions are retained so a historical **Known at** query can return the assertion recorded at that instant. The person-scoped read also checks that the relation had started by **Valid on** and that both participants were visible at **Known at**. The database restricts deletion of an identity referenced by a relationship version.

### Photo assets and import provenance

[PhotoAsset](xref:Smurfs.Domain.Encyclopedia.PhotoAsset) identifies one original file by a stable GUID. It records the registration instant, repository-relative path, SHA-256 digest, byte length, detected format and optional technical characteristics. [PhotoImportSource](xref:Smurfs.Domain.Encyclopedia.PhotoImportSource) records one source occurrence. Its constructor binds the asset and its ID together. Two original filenames can therefore refer to the same asset. The source collection ID is independent of the occurrence ID and the asset ID. The original source-relative path includes the filename. Optional extracted metadata is stored as opaque JSON text.

Increment 4a introduces these types only in the domain. Both support generated and restored identities. Neither has a version or deletion lifecycle. The path is fixed at initialization pending a relocation operation. Neither type is included in native format 6.

Increment 4b lets a [PhotoVersion](xref:Smurfs.Domain.Encyclopedia.PhotoVersion) reference zero or one asset. When creating or restoring a version, supplying an asset sets both `PhotoAsset` and `PhotoAssetId`. Omitting it leaves both null. Several versions can share the same asset while retaining distinct recorded paths. The required `FilePath` remains unchanged.

Increment 4c persists this link and the source occurrences through EF Core. See [asset storage](#photo-asset-storage). Managed registration links the asset and subsequent metadata corrections preserve that reference.

## Persistence architecture

The assemblies in this view separate domain types, provider-neutral Craft and Smurfs contracts, and reusable/Smurfs-specific EF Core implementations. The diagram groups selected types by their containing assembly using UML components, rather than namespace packages. Arrows describe type relationships; those crossing component boundaries reveal the relevant assembly dependencies. The diagram does not enumerate project references. Explicit domain dependencies show generic type arguments, entity sets and configuration targets; dependencies through other interfaces are not repeated as direct domain dependencies. The view focuses on the EF adapters and their Smurfs/Craft contracts. The File adapter has a separate view below. Standalone EF Core and BCL types and their connecting arrows are omitted; framework names remain in signatures where useful, such as DbSet<Smurf>. Framework inheritance and interface contracts remain available in the API reference. Domain members and relationships remain detailed in the conceptual domain model. The Smurf, person, term and place repositories share the AppData session. In the EF adapter, one UnitOfWork owns the shared DataContext, saves it on CompleteAsync and disposes it asynchronously. The abstract DataContext owns the shared model. PostgresDataContext and SqliteDataContext inherit that model and have separate migrations and snapshots in the AppData assembly. Each has its own design-time factory. AppDataContextFactory adapts the selected runtime provider factory to IDbContextFactory<DataContext> for the existing unit-of-work service.

![Persistence architecture](../_generated/diagrams/structural/diagrams/persistence-architecture.svg)

Source: [persistence-architecture.puml](diagrams/persistence-architecture.puml). See [behavior](../behavioral/index.md) and [DataContext](xref:Smurfs.Persistence.EFCore.AppData.DataContext).

## File persistence

`Smurfs.Persistence.File` is an alternative catalog adapter. It references the persistence contracts and the application-owned read contract; neither Domain nor Application depends on it. `AddFilePersistence(path)` registers a singleton factory and initializer and a scoped read service. Each factory call creates an independent, lazily loaded snapshot. Sessions and their tracked entities are not thread-safe. A repository query returns tracked objects, so the shared Edit handler can mutate them and commit without calling UpdateAsync. Queries combine predicates with AND and include changes staged in the same session. Disposing discards uncommitted state. Detached UpdateAsync requires an existing ID; AddAsync rejects duplicate IDs.

![File persistence architecture](../_generated/diagrams/structural/diagrams/file-persistence.svg)

Source: [file-persistence.puml](diagrams/file-persistence.puml). This scoped view shows the public contracts and principal implementation types; internal JSON record helpers are omitted. Smurf and Pet have constructors accepting a nonempty existing identifier for rehydration. Their default constructors still generate new identifiers. The conceptual relationships and EF relational schema are unchanged; no migrations were added.

The UTF-8 JSON document has `version` (currently 1), `revision`, and separate `smurfs`, `pets`, and `villages` arrays. Smurf records contain every scalar field, a pet ID, and an optional village ID. Required fields include explicit nulls; Gender is a string when present, and CreatedUtc must be UTC. Shared pets are restored as shared objects. Village records and membership IDs are preserved across commits, but there is no Village/Pet management repository or console command. The shared `SampleSmurfs.Create()` supplies the same eight sample rows to EF and File initializers. `MigrateAsync` creates or validates the file; unsupported versions and malformed or inconsistent documents fail without replacing data. No historical file format or automatic database export/import is provided.

`CompleteAsync` acquires an exclusive sidecar `.lock` handle, compares the snapshot revision with the current document, writes and flushes a temporary file in the same directory, and replaces the catalog by rename. Cancellation or serialization failure before replacement leaves the previous document intact. An out-of-date session throws `FileConflictException`; its caller must start a new session, reload, and retry deliberately. The initializer retries a seeding conflict after rechecking whether the catalog is still empty. Lock acquisition retries for up to five seconds. The `.lock` file normally remains on disk; ownership is the open handle, not its existence. Readers see the previous or new complete document. After process termination, an orphaned temporary file may remain; it is not used as the catalog.

This provider loads and rewrites the complete catalog and targets small local stores on a filesystem supporting exclusive handles and same-directory atomic rename. It does not coordinate manual edits, synchronize machines, provide database-scale querying, or claim crash durability on arbitrary/network filesystems. Back up the JSON file after writes have stopped. Name matching uses ordinal case-insensitive literal substring matching and alphabetical ordering uses ordinal comparison; database collation can produce a different name ordering for some characters. Identifier tie-breaking and newest-first sorting remain deterministic.

## HTTP API client

For [atomic registration](../behavioral/http-api.md#register-a-managed-original), the API client sends `RegisterPhoto.Command` or queries the retained operation ID. The handler stages new rows through the photo and asset repositories. One EF Core save commits all rows, including a `PhotoRegistrationReceipt` keyed by operation ID. Its SHA-256 digest covers the typed registration payload, independently of the original file digest. A uniqueness failure rolls back the transaction. A fresh session checks which operation committed.

The SQLite and PostgreSQL `AddPhotoRegistrationReceipts` migrations add only operational storage. The receipt references the photo, asset and occurrence. Physical removal of the photo cascades to its receipts before clear removes source rows and assets. Downgrade drops receipts and leaves registered photos and provenance intact.

For [managed photo lookups](../behavioral/http-api.md#look-up-managed-photo-assets), `SmurfsApiClient` reuses the session token and splits distinct hashes into batches of 500. `PhotoAssetsController` dispatches six typed MediatR queries to `PhotoAssetLookup`. The handler reads through the EF Core unit of work and returns detached metadata. The offline inventory command does not call these endpoints.

`Smurfs.Persistence.API.SmurfsApiClient` implements ISmurfReadService and sends name-only creation to the authenticated endpoint. Login returns ApiUser display information; the token stays private until the host explicitly exports it for secure storage. Hosts can supply an existing token. The server Create handler owns validation, IDs/timestamps, and commits. ApiException carries status codes and structured validation feedback; other error bodies are omitted. Requests are not automatically retried.

`Smurfs.UI.Console.API.Program` parses one verb and constructs ApiConsole for online commands. The [offline inventory](#offline-photo-inventory) bypasses HTTP setup. ApiConsole uses ITokenStore. PlatformTokenStore lazily selects WindowsTokenStore (Credential Manager) or LinuxTokenStore (owner-only token files), so environment overrides avoid storage on either platform. The target hashes the canonical API URL, and both stores retain login across processes for the current user. Windows keys remain compatible with earlier versions. Linux follows XDG_CONFIG_HOME or ~/.config, creates directory/file modes 0700/0600, refuses shared modes and symbolic links, and replaces flushed temporary files atomically. Linux tokens are not encrypted; filesystem permissions provide protection without requiring a desktop keyring. SMURFS_API_TOKEN overrides saved login, bypassing credential storage for ordinary commands. Credential persistence belongs to the frontend, leaving Application and the HTTP adapter independent of Windows. The Linux adapter uses the [.NET UnixCreateMode API](https://learn.microsoft.com/en-us/dotnet/api/system.io.filestreamoptions.unixcreatemode?view=net-10.0) to create files privately, and the [XDG directory convention](https://specifications.freedesktop.org/basedir/). The Windows native adapter follows the [Windows credential structure](https://learn.microsoft.com/en-us/windows/win32/api/wincred/ns-wincred-credentialw) and [CredRead/CredFree ownership contract](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credreadw).

The console uses List.Handler for reads; creation calls the HTTP operation directly. There is no assembly dependency on Smurfs.API, EF Core, Identity persistence, or the EF-dependent Infrastructure assembly. The server initializes storage. Domain/relational models and migrations are unchanged.

![HTTP API client architecture](../_generated/diagrams/structural/diagrams/api-client.svg)

Source: [api-client.puml](diagrams/api-client.puml). Components denote assemblies, and arrows show selected direct type dependencies. The remote HTTP interaction is shown in the [client workflow sequences](../behavioral/api-console.md). The write skeletons are omitted from this implemented view because they are unregistered and unimplemented. A repository/unit-of-work implementation would need an explicit HTTP commit policy before registration. The server remains responsible for Identity and catalog storage. Domain, File, EF mapping, and migration models are unchanged.

## Repository inventory

The [authenticated preview](../behavioral/api-console.md#repository-inventory) reuses the scanner below. `RepositoryInventory` collects local metadata and digest groups without assigning offline destinations. It uses the application-owned `IPhotoInventoryCatalog` implemented by `SmurfsApiClient`. Its three methods expose only digest, destination and occurrence lookups. The planner reserves existing paths and chooses among the same filename candidates as offline mode. It buffers metadata and result rows, never image contents, while awaiting API responses.

The application defines `IPhotoRepositoryStorage`. When a root is configured, the console supplies `LocalPhotoRepository` from Smurfs.Infrastructure.Photos. `RepositoryInventory` checks source separation, consults storage for candidate names and verifies each matching registered original once per preview. The catalog dependency is optional for local checks. The absolute root stays on the client.

For [managed import](../behavioral/api-console.md#managed-photo-import), `ManagedPhotoImport` checks each distinct new destination and passes the estimated additional bytes to the console for a repository volume capacity check. Its `IPhotoPublisher` port extends the read-only storage contract. `LocalPhotoRepository` owns staging, verification, cleanup and publication. `ImportReport` uses `PhotoReport` to present file decisions and separate physical copies from confirmed registrations.

[Managed photo import](../behavioral/api-console.md#managed-photo-import) uses `RepositoryInventory` to plan against both stores. `ManagedPhotoImport` coordinates `IPhotoPublisher` with `IPhotoImportCatalog`, implemented by `SmurfsApiClient`. A stable operation ID links each source occurrence to an atomic registration receipt. The API owns the database transaction. A verified local original can outlive a failed request and be reused on retry.

For [batch relocation](../behavioral/api-console.md#resume-a-relocation-batch), RelocationSelection reads the current manifest and placements through IPhotoRelocationCatalog. RelocationPlan holds only the current pass in memory. PhotoRelocation reserves destinations and performs version-guarded moves through the catalog and IPhotoRelocationStorage. RelocationJournal shares both writer gates and atomic writes with import. Its version 2 batch envelope stores RelocationBatch and at most one separate RelocationCheckpoint. RelocationState checks the live registered path and bytes independently of the recorded stage. The console reports the prior outcome separately from newly planned moves. Neither the source inbox nor a server-side relocation receipt is required.

For [durable recovery](../behavioral/api-console.md#recover-an-interrupted-import), the console opens `LocalPhotoImportJournal` through the local repository and holds its lease through planning and publication. The application owns `IPhotoImportJournal` and `PendingPhotoImport`. The adapter acquires the legacy writer gate before the new gate. `PhotoBatch` holds the `ImportScope` and advisory progress without a persistent file list. `PhotoRecovery` reads validated evidence independently of the lease. The console optionally adds [authenticated recovery checks](../behavioral/api-console.md#inspect-recovery). The adapter flushes a temporary record before a same-directory rename. A prepared checkpoint precedes publication and a verified checkpoint precedes registration. Recovery reserves the selected path and retains the original typed command through receipt confirmation. No server schema or native backup changes are required.

The [integrity check](../behavioral/api-console.md#check-photo-repository-integrity) compares the authenticated `PhotoAssetManifest` query result with local files. `PhotoAssetLookup` reads detached assets through `IPhotoAssetRepository.ListOriginalsAsync`. Only the ID, path, length and SHA-256 cross the API boundary. `PhotoIntegrityCheck` indexes the manifest and local evidence by path and digest. `LocalPhotoRepository` implements `IPhotoIntegritySource` by enumerating the configured tree. Catalog paths are comparison keys and never direct the filesystem traversal. The set of verified registered locations remains separate from matches found elsewhere. Only the former can support a duplicate removal recommendation. Recovery artifacts count as incomplete verification. Memory use grows with the number of registered assets and files.

[WebClient inspection](../behavioral/http-api.md#inspect-a-managed-photo) reads the visible photo version through `agent.Photos.details`. For a linked version, `ManagedPhotoDetails` uses the asset ID for independent original and source queries. The browser compares catalog paths with the selected capture year. Local file checks remain in the console.

## Offline photo inventory

PhotoPlacementPolicy resolves source evidence into AcceptedPhotoCapture and a PhotoPlacementDecision. RegisteredPhotoPlacement separates accepted knowledge from the current physical path. ManagedPhotoPath validates portable components and generates deterministic candidates. The current photo version determines its desired folder. Batched asset lookups provide accepted capture information for uniquely linked originals. InventoryReport derives presentation and totals from each decision. PhotoReport handles [report formats and publication](../behavioral/api-console.md#inventory-reports), including exclusive staging and spreadsheet protection.

InventoryPhotos, ImportPhotos and ListRemovablePhotos share PhotoSourceOptions. CheckPhotos and PhotoSourceOptions inherit PhotoReportOptions for text filters, output paths and export formats. PhotoSourceSelection validates the relative starting folder, controls recursion and scopes import recovery. FileSystemPhotoInventorySource keeps the collection root for emitted paths. Repository integrity checks continue to traverse the whole repository.

![Implemented inventory dependencies](../_generated/diagrams/structural/diagrams/photo-inventory.svg)

[Diagram source](diagrams/photo-inventory.puml) and [command workflow](../behavioral/api-console.md#offline-photo-inventory). Components represent assemblies. This view selects the inventory use case, its data contracts and local adapters. Framework and package types are omitted.

The console composes the adapters and serializes each result. Application owns the local interfaces, stream lifetime, failure handling and counts. InventoryPreview tracks the first relative path per digest and reserves suggested names for the current run. The infrastructure checksum calculator rewinds the same stream after metadata extraction and computes SHA-256 using the platform library. The source supplies a relative path, original name, length and a way to open one file during its visit. The reader consumes the stream and returns application data. Only Smurfs.Infrastructure.Photos references MetadataExtractor directly. It references Application independently of the EF-backed Smurfs.Infrastructure project. No domain entity, mapping or database table is introduced.

## Console use cases

The console is the composition root for Application, the selected persistence adapter and Infrastructure logging. Application owns the MediatR requests, handlers and read contract. It depends on provider-neutral persistence contracts for writes. Infrastructure implements the read contract using the EF app-data context, with ordering and DTO projection in SQL. The EF read and write paths share the app-data database. Selecting File registers its repository, factory, initializer, and read adapter instead.

The following view shows EF composition; the File adapter types and contract implementations are shown in the file-persistence view above.

![Console use-case architecture](../_generated/diagrams/structural/diagrams/console-architecture.svg)

The [console architecture source](diagrams/console-architecture.puml) shows selected type dependencies grouped by assembly. The persistence architecture view covers the underlying repository and session types. The generic paging adapter remains available outside the active list path. The validation pipeline is registered, and the console currently registers no FluentValidation request validators. The create handler uses the scoped domain business rule catalog. Craft.Domain supplies the rule contracts and catalog base. Smurfs.Domain registers the name rule. The catalog evaluates atomic rules for a single entity and supports rules over related entities. The current Smurfs catalog registers the same name rule for drafts and entities. Rules return [violation values](xref:Craft.Domain.BusinessRuleViolation), so multiple rules can report failures for the same member.

## Application logging

This design supports [SR-001 Diagnose failures after exit](../requirements/index.md#sr-001-diagnose-failures-after-exit).

The create, edit, delete, and list handlers use typed `ILogger<T>` instances from the host. Successful operations log at Information, and handled input rejections log at Debug. A MediatR behavior logs unexpected handler exceptions at Error and propagates them to the caller. The handlers log operational details such as page and row counts and omit draft names and request payloads.

WPF and the console initialize the shared file logger in `Smurfs.Infrastructure` before building their hosts. When available, the logger records startup failures even if the host could not be built. It writes plain-text files to `%LOCALAPPDATA%\Smurfs\Logs\wpf-YYYYMMDD.log` and `%LOCALAPPDATA%\Smurfs\Logs\console-YYYYMMDD.log`. Each entry includes the timestamp, level, category, message, and any exception details. Avalonia and WinForms also use the shared logger, with the `avalonia-` and `winforms-` prefixes. Each frontend rolls files daily or at 5 MiB and retains its latest 14 files. Smurfs categories default to Information and other categories to Warning. Set `Logging__LogLevel__Smurfs=Debug` before launching either frontend for more detail. WPF keeps debugger output, and the console keeps diagnostics on stderr and command results on stdout.

## Identity storage

The separate Identity adapter defines an EF context for ASP.NET Core Identity and adds a required `DisplayName` to `AspNetUsers`. The initial Identity migration `20261116175127_InitialMigration` creates the user and role tables and their related claim, login, membership and token tables. The abstract Identity DataContext shares its model with PostgresDataContext and SqliteDataContext. Each provider has a migration folder, snapshot, and design-time factory in the Identity assembly. The PostgreSQL baseline retains its existing migration ID. AddIdentityPersistence registers the selected concrete context and exposes that same scoped instance as DataContext for Identity stores and startup migration. The console currently uses app-data services only and does not register the Identity context, user accessor or sample account seeder.

## Relational model

The VillageLife part of the AppData model includes the Smurfs, Villages and Pets tables. Smurf has optional indexed PetId and shadow VillageId foreign keys; each village and pet can be associated with multiple Smurfs. VillageId is nullable and maintained by EF, with no corresponding C# property. SmurfConfiguration explicitly maps the optional Pet relationship with Restrict. SmurfConfiguration also explicitly maps optional Village membership through the shadow VillageId, with ClientSetNull and navigation from Village to Smurfs only. DataContext.OnModelCreating calls the shared Configure helper, which applies SmurfConfiguration. See [ADR 0002](../decisions/0002-pet-configuration.md) for the mapping and deletion semantics.

EF Core can materialize legacy Smurf names through the backing field. The PostgreSQL Name column requires a value but does not enforce the domain's whitespace or length checks.

AppData retains the PostgreSQL baseline 20261118194640_InitialPostgres and SQLite baseline 20261118192145_InitialSqlite. Each provider now also includes ChangedAgeToHealth, GenderAndInfected (which adds Birthday as well), and AddedCreatedTimestampToSmurf migrations. Both current snapshots contain Health, Birthday, Infected, Gender, and CreatedUtc. The Age column belongs to the historical initial schema and is renamed by the later migration. The latest CreatedUtc migrations use the generated year-0001 default for existing rows. Presence in source does not establish which migrations have been applied to a particular database. SQLite migration application is exercised in-memory; live PostgreSQL application remains a separate check.

The `AddTerms` migrations create `Terms` and `TermVersions` for SQLite and PostgreSQL. Each version has an `ArchiveId` primary key and a required `TermId` foreign key that restricts deletion. A unique index on `(TermId, SupersededAt)` allows at most one current version per term because current versions share the same open end.

`IUnitOfWork.Terms` stages a term and its initial version for `CompleteAsync`. A revision locks the active term, checks the expected archive ID and closes the old version at the new recording instant. Both changes commit together. Soft deletion preserves the history and hides the term from current reads. The File and API adapters do not support term repositories. Native data tools select People, Glossary, Places, Photos or all four. The existing snapshot service and bulk repository coordinate all four sets in one database transaction for combined operations. Legacy people import remains separate.

The `AddPhotos` migrations create `Photos` and `PhotoVersions` for SQLite and PostgreSQL. `ArchiveId` identifies a version. The required `PhotoId` foreign key restricts deletion, and the unique index on `(PhotoId, SupersededAt)` permits at most one current version. `IUnitOfWork.Photos` stages creation, replaces the expected current version atomically and preserves history on soft deletion. The database stores a required file path and optional metadata. PostgreSQL uses `timestamp without time zone` for local capture time and `interval` for the optional UTC offset. SQLite stores both as text.

The `AddPlaces` migrations create `Places` and `PlaceVersions` for SQLite and PostgreSQL. Each version requires a name and can store latitude and longitude independently. The foreign key restricts deletion, and a unique index on `(PlaceId, SupersededAt)` permits at most one current version per place. `IUnitOfWork.Places` follows the same creation, revision and soft deletion rules as `IUnitOfWork.Terms`. The File and API persistence adapters do not support places.

The Encyclopedia migrations add `People` and `PersonVersions` on both providers. The version uses `ArchiveId` as its primary key and an indexed, required `PersonId` foreign key. The foreign key restricts deletion of a person with recorded versions. SQLite stores the date values as text. PostgreSQL uses `date` and `timestamp with time zone`.

The import also records a source-to-person mapping in `PersonImportReferences`. Its composite key is the normalized source name and source record ID. An indexed foreign key links it to the local person and restricts deletion. Its fingerprint supports change detection on reruns.

![Relational persistence model](../_generated/diagrams/structural/diagrams/persistence-model.svg)

Source: [persistence-model.puml](diagrams/persistence-model.puml). [Unresolved questions](../decisions/index.md) require review before implementation changes.

### Photo asset storage

The SQLite and PostgreSQL `AddPhotoAssets` migrations add `PhotoAssets`, `PhotoImportSources` and nullable `PhotoVersions.PhotoAssetId`. Existing photo versions retain their paths and history with a null asset ID. A source occurrence requires an asset. Both indexed foreign keys restrict deletion. Assets store a nonnegative 64-bit byte count. Extracted metadata is optional text. No image bytes are stored.

EF writes full SHA-256 values as lowercase hexadecimal text after checking the 64 digits. A unique index protects the digest. The context records separate comparison keys for tracked inserts and updates while retaining original path spelling. It converts backslashes to forward slashes and rejects blank paths, colons, empty segments and dot or parent segments. The unique managed key uses invariant uppercase. The source key preserves case and is unique together with the source collection ID and asset ID. These rules apply to normal EF saves. Direct SQL must supply equivalent keys.

Downgrading drops asset and provenance data and clears asset links while preserving photo registrations. SQLite explicitly clears links before rebuilding the versions table. Native formats 7 and 8 preserve assets and provenance for Photos and Entire. Format 6 cannot recover asset rows or links. Managed import and metadata editing remain separate work.

The export reads all assets and source occurrences in the same transaction as version history. Restore builds one asset per ID and reuses it across sources and versions, preserving each version's original path. Clear removes versions and sources before their referenced assets. Back up the managed files separately.

### Photo asset repository

The EF Core unit of work exposes [IPhotoAssetRepository](xref:Smurfs.Persistence.Encyclopedia.Repositories.IPhotoAssetRepository) through \`PhotoAssets\`. This repository owns provenance operations because each occurrence requires an asset. The file adapter and reserved API adapter follow the existing unsupported Encyclopedia convention.

Stage a new asset with \`PhotoAssets.AddAsync\`, its occurrences with \`AddSourceAsync\` and an initial linked version with \`Photos.AddAsync\`. Call \`CompleteAsync\` once for an atomic database write. A uniqueness conflict rolls back the batch. Dispose the failed session and recheck committed data before deciding whether to reuse the existing registration. A detached existing asset can be referenced without being inserted again.

Lookups read committed rows by ID, SHA-256 or managed path. Batch lookup deduplicates digests and queries up to 500 at once. Source lookups use the collection ID, normalized source path and asset ID. The repository can also list every occurrence for an asset. The current photo version lookup includes its linked asset when present.

\`TryUpdateRelativePathAsync\` immediately updates the path and its comparison key in a single conditional statement. The [relocation workflow](../behavioral/api-console.md#relocate-a-photo-original) also supplies the expected active archive ID. The statement checks the exact old path and reports false on a stale or missing record or an occupied destination. It leaves staged changes untouched. Read again for the updated value. This operation never moves files or changes the historical paths recorded by photo versions.

## WPF client

The WPF application composes the same list and create handlers, read adapter, domain rule catalog and app-data initializer as the console. Its create dialog uses a scoped view model to validate the draft through the catalog and send the application command. The main window binds to a view model that depends on an application request and a DI scope factory. The view model resolves the sender per load, so the scoped read adapter and EF context belong to the load operation. The [WPF workflows](../behavioral/wpf.md) show the startup and request lifetimes.

## HTTP API storage

Identity owns the account tables and AppData owns the catalog tables. Smurfs.API selects both provider contexts using `Database:Provider` and applies their migration sets to the same database. The console selects its AppData provider from settings and defaults to SQLite and can also select a JSON file catalog. WPF also selects its AppData provider from settings, defaulting to `Smurfs_WPF` on PostgreSQL. Avalonia selects its provider from settings and defaults to `Smurfs_Avalonia` on PostgreSQL. WinForms selects its AppData provider from settings and defaults to `Smurfs_WinForms` on PostgreSQL.

## Editing a Smurf

The application-owned Edit.Command identifies an existing Smurf by Id and supplies replacement Name, Health, Birthday, Infected, and Gender values. The handler checks the name draft through the domain catalog, loads the tracked entity in a unit of work, applies the values, and validates the resulting entity before committing. Missing entities and catalog violations return failures. Health follows the domain's current unrestricted integer contract. Existing relationships remain attached to the loaded entity. Cancellation and persistence exceptions propagate through the shared request failure logging pipeline.

The command returns Result<Unit>, matching Create. MediatR discovers the handler through AddApplication(). The API exposes PUT /api/smurfs/{id} with a JSON body containing name, health, birthday, infected, and gender. The route supplies the identifier. The endpoint uses the shared result mapping, returning 200 on success and 400 for a handler failure, including a missing Smurf. Desktop edit screens are not implemented. EditSmurfTests verifies successful persistence, missing IDs, name and entity rejection without partial writes, and preservation of the pet relationship.

## Deleting a Smurf

Delete.Command identifies an existing Smurf by Id. The handler loads the entity within a unit of work, stages removal through the repository, and commits before returning Result<Unit>. A missing identifier returns the same failure message as Edit. Cancellation and persistence exceptions propagate through the existing logging pipeline. Deletion removes the selected Smurf and preserves associated Pet and Village records.

The authenticated API exposes DELETE /api/smurfs/{id} with no request body. The controller uses the existing result mapping, returning 200 on success and 400 if the Smurf is missing. DeleteSmurfTests verifies persisted removal, preservation of another Smurf and a shared pet, missing identifiers, and cancellation.

## Photo capture date storage

Each `PhotoVersion` owns its interpretation of when the image was taken and the optional `DateTakenEvidence` explaining that interpretation. These describe the subject of the photo. The recording interval still describes when the catalog held that interpretation.

| Input | CaptureDate | TimeTaken |
| --- | --- | --- |
| Local timestamp with or without a UTC offset | Exact local day | Original clock time, including midnight |
| Calendar day, partial date, interval or estimate | Supplied `UncertainDate` | Unknown |
| No dating information | Unknown | Unknown |

```csharp
var version = new PhotoVersion(photo)
{
    RecordedAt = DateTimeOffset.UtcNow,
    FilePath = "Scans/holiday.tif",
    CaptureDate = UncertainDate.Approximate(
        UncertainDate.FromYear(1965),
        new DateOnly(1963, 1, 1),
        new DateOnly(1967, 12, 31)),
    DateTakenEvidence = "The album covers the years 1963 through 1967."
};
```

Set either `DateTaken` for a local timestamp or `CaptureDate` for calendar-only information. The domain rejects competing inputs. Existing timestamps derive their local day without conversion to UTC. The separate `UtcOffset` stays unchanged.

For [pending relocation selection](../behavioral/http-api.md#review-pending-relocations), `PhotoReadService` first applies visibility and search predicates in the database. It streams ordered managed versions through `PhotoDto` and `ManagedPhotoPath.Folder`, comparing directories case-insensitively with normalized separators. Each pending page scans the matching managed versions for a complete count and retains only that page. Ordinary searches use database counting and paging.

The SQLite and PostgreSQL migration `AddPhotoCaptureDates` adds seven nullable columns to `PhotoVersions`. EF Core maps calendar-only information to `CapturePrecision`, `EarliestCaptureDate`, `LatestCaptureDate` and the optional `NominalYear`, `NominalMonth` and `NominalDay`. The seventh column stores evidence. An approximate year needs no invented month or day. A calendar day with unknown time leaves the timestamp column empty. Existing timestamps remain in place, so `PhotoReadService` applies `PhotoCaptureFilter` to the stored calendar bounds or the local day of `DateTaken` before projection, counting and paging. See [search photos by capture date](../behavioral/http-api.md#search-photos-by-capture-date).

**Before downgrading**, save a [format 9 native backup](../behavioral/http-api.md#calendar-dates-in-native-backups). Rolling back this migration drops the seven columns and loses their contents. An older reader cannot restore format 8. Keep the matching application version available for recovery.

## Uncertain calendar dates

`Smurfs.Domain.Encyclopedia.UncertainDate` is an immutable calendar value. Use a nullable reference for a completely unknown date. The value carries no time of day, offset, evidence text or recording time. Those belong to the owning record.

| Evidence | Factory | Inclusive possible days |
| --- | --- | --- |
| 1965 | `FromYear(1965)` | 1 January through 31 December 1965 |
| July 1965 | `FromMonth(1965, 7)` | 1 through 31 July 1965 |
| 14 July 1965 | `FromDate(day)` | Only that day |
| A period | `Between(first, last)` | Both endpoints included |
| Before the wedding | `Before(day)` | Through the previous day |
| After the wedding | `After(day)` | From the next day |
| On or before, on or after | `OnOrBefore(day)`, `OnOrAfter(day)` | Include the boundary day |
| Circa 1965 | `Approximate(FromYear(1965))` | Both bounds unknown until supplied |

`Precision` preserves the distinction between a calendar year and an explicit range spanning the same days. Value equality includes precision, both bounds and the nominal estimate. Open intervals normalize to inclusive bounds. For example, before 1 January 1965 equals on or before 31 December 1964.

An estimate retains its original year, month or day in `NominalDate`. Any stated bounds must cover the whole nominal period. Either bound may be omitted. Factories reject reversed intervals, invalid calendar values, nested estimates, nominal ranges and exclusive boundaries beyond the representable calendar. Equal interval endpoints are valid.

`ConfirmedYear` requires two known bounds in the same year. An estimated day bounded by the surrounding week can still establish a year. A nominal year alone cannot establish one for an approximate date.

Increment 6b adds [photo version storage](#photo-capture-date-storage) and native backup. Increment 6c shares the calendar representation between [photo requests and responses](../behavioral/http-api.md#record-and-correct-uncertain-capture-dates) and format 8 backups. Increment 6d uses [confirmed capture years](../behavioral/api-console.md#confirmed-capture-year) in inventory, import, placement checks and verified relocation. The WebClient displays the expected folder for the selected version. The [WebClient photo editor](../behavioral/http-api.md#edit-capture-dates-in-the-webclient) uses `CaptureFields` for precision and bounds. `captureDate.ts` converts calendar strings without time zone conversion. `photoFields.ts` combines the date and evidence with the other version fields. See [comparing uncertain dates](../behavioral/index.md#comparing-uncertain-dates).

## Optional domain values

Smurf.Birthday is a nullable DateTime. Infected is a nullable bool, and Gender is a nullable domain enum with Male and Female values. Null represents an unknown value. EF Core maps Gender to a nullable integer by convention. Both providers include migrations and matching snapshots for these properties.

## Smurf list response fields

The paged read DTO exposes id, name, createdUtc, health, birthday, infected, gender, and petId. GET /api/smurfs includes nullable properties explicitly as JSON null when unknown. Gender is serialized as Male or Female text. Infection status distinguishes true, false, and null. PetId identifies the related pet without serializing its navigation graph. SmurfReadService projects these fields directly from the database.

## Creation timestamps and list ordering

Smurf.CreatedUtc is a non-nullable DateTime initialized from UTC time when a new Smurf is constructed. Seed/import code can supply it during initialization. Edit commands preserve it, and API create/edit contracts do not accept it. Read DTOs expose createdUtc. Persistence marks restored values as UTC so JSON includes the UTC suffix.

Seed rows have fixed creation times starting at 2026-01-01T00:00:00Z, increasing by one minute per row. Their names may remain random. Both list sort modes execute before paging: name ascending then identifier, or CreatedUtc descending then identifier. The identifier resolves equal timestamps consistently. The WebClient retains the server order.

AddedCreatedTimestampToSmurf migrations and updated snapshots are included for both providers. The migrations currently use the generated year-0001 default for historical rows. Rows sharing a timestamp use the identifier tie-breaker. Historical creation dates cannot be reconstructed from these defaults. Apply the appropriate migration before running against an existing database.

## Repository identity

The SQLite and PostgreSQL AddPhotoRepositoryIdentity migrations add PhotoRepositories. The primary key is the portable GUID. A unique column constrained to 1 enforces at most one row across concurrent sessions. There is no automatic seed or asset rewrite. PhotoPairingStore checks the asset manifest inside a serializable transaction. RepositoryMarker manages the local intent and portable marker. See [pairing](../behavioral/api-console.md#repository-pairing).

## Named photo sources

The SQLite and PostgreSQL `AddDesiredPhotoSubfolder` migrations add nullable `PhotoVersions.DesiredSubfolder` (maximum 255 characters). Existing rows remain null. Migration does not access the filesystem. Back up in format 9 before downgrading because rollback drops folder history. See [photo catalog recovery](../behavioral/http-api.md#photo-catalog-recovery).

`PhotoSourceCollections` stores an ID, display name and unique normalized name. Lookup by source ID leaves older `PhotoImportSource` rows valid without a foreign key. `PhotoProfile` stores repository root, default and source folders per user and API address. The optional DefaultCleared field preserves an explicit decision to use no default, including after the last binding is removed. Older profiles load with their original IDs. A conditional update changes the display and normalized names together. Format 9 includes source definitions and excludes local profiles.

## Source cleanup assessment

The authenticated collection manifest joins existing occurrences to current assets. `LocalPhotoCleanup` checks repository activity and link counts. `PhotoCleanup` matches occurrences, caches verification per asset and totals logical bytes per source path. The visitor reports empty directories and skipped children. LocalPhotoCleanup aggregates file outcomes from each child up to the selected root, buffers the CleanupAssessment and checks for writers again before returning it. No directory qualifies after an incomplete verification. The assessment requires no new persistent state or backup format.

## Photo batch transactions

PhotoBulkService checks the selected archives and whole-folder membership before applying PhotoBulk changes. SQLite uses a write transaction. PostgreSQL locks the photo, version, asset and bulk receipt tables before applying. PhotoBulkReceipts records the operation GUID, request fingerprint and created archive IDs in the same commit. The AddPhotoBulkReceipts migration applies to both providers. Native format 10 includes these rows for Photos and Entire. Supported earlier snapshots restore with an empty receipt set. Clearing the photo scope clears both kinds of receipt.
