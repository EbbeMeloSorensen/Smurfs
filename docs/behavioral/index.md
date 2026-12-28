# Behavioral perspective

- [Console workflows](console.md) shows one sequence per verb.
- [API console workflows](api-console.md) cover login, catalog commands and photo previews. Try the [API Console tutorial](../api-console-guide.md) with a disposable collection.
- [WPF workflows](wpf.md) separates application lifetime from operator actions.

- [WinForms browsing](winforms.md) and Avalonia use the shared desktop paging view model.
- [HTTP API workflows](http-api.md) cover startup, sign-in, protected catalog operations, and WebClient create/detail/edit/delete, filtering, and sorting.

## Shared persistence behavior

The EF repository and unit-of-work behavior below is covered by the SQLite integration tests. The console, desktop clients, and HTTP API use a separate read service for listing.

1. A caller obtains a UnitOfWork owning a DataContext and its SmurfRepository. The runtime factory creates a context per session. The console registers the factory in its composition root.
2. CountAsync and FindAsync apply successive predicates using logical AND. An empty sequence selects all persisted rows. Results have no guaranteed ordering. Find uses configured tracking (tracking by default), with no explicit navigation Includes. A read-only result list contains mutable entities.
3. AddAsync, UpdateAsync and RemoveAsync check cancellation, then stage EF state changes without saving. They return completed tasks. Detached Update follows EF graph/state behavior and can mark mapped values modified. Tracked edits can also be saved without Update.
4. CompleteAsync delegates to SaveChangesAsync. Provider persistence, concurrency and cancellation exceptions propagate. Do not assume another provider or an HTTP-backed implementation has the same transaction guarantees.
5. DisposeAsync disposes the owned context without committing staged changes. Do not use the session concurrently.

Queries execute against database state rather than combining staged additions into query results. Plain CLR Pet/PetId assignments do not maintain consistency; an unloaded navigation may be null even when a foreign key exists.

See [IUnitOfWork](xref:Smurfs.Persistence.IUnitOfWork), [Repository](xref:Craft.Persistence.EFCore.Repository`1), the [structural perspective](../structural/index.md), and [historical coverage and gaps](../baseline-review.md). Cancellation timing, input errors, graph conflicts and failure/retry policies remain questions for review.

The JSON file adapter implements the same contracts with independent tracked snapshots, including staged changes in queries. CompleteAsync replaces the document only after a revision check; a stale session fails with FileConflictException. Disposing never commits. Its read service counts and pages one snapshot. See [file persistence](../structural/index.md#file-persistence) for initialization, data format, and filesystem limits.

## Console workflow

See the [Console workflows](console.md) for [initialization](console.md#initdb), [creation](console.md#createsmurf) and [listing](console.md#listsmurfs).

## WPF startup and paging

See the [WPF workflows](wpf.md) for [application lifetime](wpf.md#application-lifetime) and [browsing](wpf.md#browse-smurfs).

### Create a Smurf in WPF

See the [WPF create workflow](wpf.md#create-a-smurf).

## Comparing uncertain dates

A photograph may belong to a year even when the evidence cannot establish it. Use [calendar bounds](../structural/index.md#uncertain-calendar-dates) to distinguish those questions.

```csharp
using Smurfs.Domain.Encyclopedia;

var year = UncertainDate.FromYear(1965);
var july = UncertainDate.FromMonth(1965, 7);
var estimate = UncertainDate.Approximate(year,
    new DateOnly(1963, 1, 1), new DateOnly(1967, 12, 31));

bool possible = estimate.Overlaps(year);          // true
bool established = estimate.IsDefinitelyWithin(year); // false
bool knownYear = july.IsDefinitelyWithin(year);   // true
bool possibleDay = july.CouldBe(new DateOnly(1965, 7, 14)); // true
```

Compare against the possible days of the search interval. An unknown bound imposes no restriction on that side. An unbounded estimate can overlap any year and cannot establish membership in a particular year. Wholly unknown dates are null and must be handled separately by the caller.

Strict ordering requires a gap between the endpoints. Intervals that share a day overlap. Neither is definitely earlier or later. This partial ordering deliberately provides no automatic sort order.

![Compare two inclusive intervals](../_generated/diagrams/behavioral/diagrams/uncertain-date.svg)

[Diagram source](diagrams/uncertain-date.puml)
