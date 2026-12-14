using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies interval correction against the migrated SQLite model.
/// </summary>
public sealed class RetroactivePersonUpdateTests
{
    /// <summary>
    /// Checks trimming, full supersession, touching intervals, gap rejection, and historical lifespan bounds.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CorrectsIntervalsAndBoundsInOneRecordingSnapshot(bool changeBounds)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);
        var before = DateTimeOffset.UtcNow.AddDays(-1);
        var person = new Person { CreatedAt = before };
        var first = Version(1900, 1920, "First");
        var middle = Version(1920, 1940, "Middle");
        var last = Version(1945, 1960, "Last");
        var touching = Version(1960, 2000, "Touching");
        context.PersonVersions.AddRange(first, middle, last, touching);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var handler = new RetroactivePersonUpdate.Handler(factory);
        var birth = changeBounds ? null : (DateOnly?) Date(1909);
        var death = changeBounds ? Date(2000) : (DateOnly?) null;

        Assert.NotNull((await handler.Handle(new(person.Id, Request(1880, 1890)), ct)).Error);
        Assert.NotNull((await handler.Handle(new(person.Id, Request(1920, 1920)), ct)).Error);
        Assert.NotNull((await handler.Handle(new(person.Id, Request(1900, 1910, Date(1899))), ct)).Error);
        Assert.NotNull((await handler.Handle(new(person.Id, Request(1900, 1910, deathBound: Date(2001))), ct)).Error);
        Assert.Contains("first resulting version", (await handler.Handle(new(person.Id,
            Request(1910, 1950, Date(1910))), ct)).Error);
        Assert.Contains("last resulting version", (await handler.Handle(new(person.Id,
            Request(1910, 1950, deathBound: Date(1959))), ct)).Error);
        Assert.True((await handler.Handle(new(Guid.NewGuid(), Request(1910, 1950)), ct)).MissingPerson);
        Assert.Equal(4, await context.PersonVersions.CountAsync(ct));

        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectCorrection BEFORE INSERT ON PersonVersions
            WHEN NEW.City = 'Corrected'
            BEGIN SELECT RAISE(ABORT, 'test rollback'); END;
            """, ct);
        await Assert.ThrowsAsync<DbUpdateException>(
            () => handler.Handle(new(person.Id, Request(1910, 1950, birth, death)), ct));
        Assert.Equal(4, await context.PersonVersions.CountAsync(row => row.SupersededAt == DateTimeOffset.MaxValue, ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectCorrection", ct);

        var correction = await handler.Handle(new(person.Id, Request(1910, 1950, birth, death)), ct);
        Assert.NotNull(correction.ArchiveId);
        var reads = new PersonReadService(context);
        var old = await reads.FindAsync(person.Id, ct, Date(1930), before);
        Assert.Equal(middle.ArchiveId, old?.ArchiveId);
        Assert.Equal(Date(1909), old?.LatestPossibleBirthDate);
        Assert.Null(await reads.FindAsync(person.Id, ct, Date(1942), before));
        var rows = await context.PersonVersions.AsNoTracking()
            .Where(row => row.SupersededAt == DateTimeOffset.MaxValue)
            .OrderBy(row => row.ValidFrom).ToListAsync(ct);
        Assert.Equal(new[] { "First", "Corrected", "Last", "Touching" }, rows.Select(row => row.City));
        Assert.Equal(new[] { Date(1900), Date(1910), Date(1950), Date(1960) }, rows.Select(row => row.ValidFrom));
        Assert.Equal(new[] { Date(1910), Date(1950), Date(1960), Date(2000) }, rows.Select(row => row.ValidTo));
        Assert.All(rows, row =>
        {
            Assert.Equal(birth, row.LatestPossibleBirthDate);
            Assert.Equal(death, row.EarliestPossibleDeathDate);
        });
        Assert.Equal(correction.ArchiveId, rows[1].ArchiveId);
        Assert.Equal(!changeBounds, rows[3].ArchiveId == touching.ArchiveId);
        Assert.Equal(changeBounds ? 4 : 3, rows.Count(row => row.RecordedAt == rows[1].RecordedAt));
        Assert.Equal(correction.ArchiveId, (await reads.FindAsync(person.Id, ct, Date(1910), rows[1].RecordedAt))?.ArchiveId);

        var split = await handler.Handle(new(person.Id, Request(1925, 1935, birth, death)), ct);
        Assert.NotNull(split.ArchiveId);
        var left = await reads.FindAsync(person.Id, ct, Date(1924));
        var right = await reads.FindAsync(person.Id, ct, Date(1935));
        Assert.Equal(Date(1925), left?.ValidTo);
        Assert.Equal(Date(1935), right?.ValidFrom);
        Assert.Equal(Date(1950), right?.ValidTo);

        birth = changeBounds ? null : Date(1899);
        var extension = await handler.Handle(new(person.Id, Request(1890, 1900, birth, death)), ct);
        Assert.NotNull(extension.ArchiveId);
        Assert.Equal(extension.ArchiveId, (await reads.FindAsync(person.Id, ct, Date(1890)))?.ArchiveId);

        var expectedIds = await context.PersonVersions.Where(version => version.SupersededAt == DateTimeOffset.MaxValue)
            .Select(version => version.ArchiveId).ToArrayAsync(ct);
        var duplicate = await handler.Handle(new(person.Id, new()
        {
            ExpectedArchiveIds = expectedIds,
            ValidFrom = Date(1880),
            ValidTo = Date(1890),
            City = "Corrected",
            LatestPossibleBirthDate = changeBounds ? null : Date(1885),
            EarliestPossibleDeathDate = death
        }), ct);
        Assert.Contains("adjacent to an identical profile", duplicate.Error);
        Assert.Null(await reads.FindAsync(person.Id, ct, Date(1880)));

        var splitVersion = await reads.FindAsync(person.Id, ct, Date(1930));
        Assert.NotNull(splitVersion?.ArchiveId);
        var duplicateCorrection = await handler.Handle(new(person.Id, new()
        {
            SourceArchiveId = splitVersion.ArchiveId,
            ValidFrom = Date(1925),
            ValidTo = Date(1935),
            City = "Corrected",
            LatestPossibleBirthDate = birth,
            EarliestPossibleDeathDate = death
        }), ct);
        Assert.Contains("adjacent to an identical profile", duplicateCorrection.Error);

        var gap = await handler.Handle(new(person.Id, new()
        {
            SourceArchiveId = splitVersion.ArchiveId,
            ValidFrom = Date(1926),
            ValidTo = Date(1935),
            City = "Corrected",
            LatestPossibleBirthDate = birth,
            EarliestPossibleDeathDate = death
        }), ct);
        Assert.Contains("leaves a gap", gap.Error);
        var originalEdge = await reads.FindAsync(person.Id, ct, Date(1890));
        Assert.NotNull(originalEdge?.RecordedAt);
        var trimmed = await handler.Handle(new(person.Id, new()
        {
            SourceArchiveId = extension.ArchiveId,
            ValidFrom = Date(1895),
            ValidTo = Date(1900),
            City = "Corrected",
            LatestPossibleBirthDate = birth,
            EarliestPossibleDeathDate = death
        }), ct);
        Assert.NotNull(trimmed.ArchiveId);
        Assert.Null(await reads.FindAsync(person.Id, ct, Date(1890)));
        Assert.Equal(extension.ArchiveId,
            (await reads.FindAsync(person.Id, ct, Date(1890), originalEdge.RecordedAt))?.ArchiveId);
        var expanded = await handler.Handle(new(person.Id, new()
        {
            SourceArchiveId = trimmed.ArchiveId,
            ValidFrom = Date(1880),
            ValidTo = Date(1900),
            City = "Corrected",
            LatestPossibleBirthDate = birth,
            EarliestPossibleDeathDate = death
        }), ct);
        Assert.NotNull(expanded.ArchiveId);
        Assert.Equal(expanded.ArchiveId, (await reads.FindAsync(person.Id, ct, Date(1880)))?.ArchiveId);

        var latest = await reads.FindAsync(person.Id, ct, Date(1970));
        Assert.NotNull(latest?.ArchiveId);
        var prospective = new ProspectivePersonUpdate.Handler(factory);
        var rejected = await prospective.Handle(new(person.Id, new()
        {
            ExpectedArchiveId = latest.ArchiveId.Value,
            ValidFrom = Date(1970),
            LatestPossibleBirthDate = Date(1905)
        }), ct);
        Assert.NotNull(rejected.Error);
        var accepted = await prospective.Handle(new(person.Id, new()
        {
            ExpectedArchiveId = latest.ArchiveId.Value,
            ValidFrom = Date(1970)
        }), ct);
        Assert.NotNull(accepted.Version);
        var futureProfile = await reads.FindAsync(person.Id, ct, Date(1970));
        Assert.Equal(birth, futureProfile?.LatestPossibleBirthDate);
        Assert.Equal(death, futureProfile?.EarliestPossibleDeathDate);

        PersonVersion Version(int from, int to, string city) => new(person)
        {
            RecordedAt = before,
            ValidFrom = Date(from),
            ValidTo = Date(to),
            City = city,
            LatestPossibleBirthDate = Date(1909)
        };
    }

    private static DateOnly Date(int year) => new(year, 1, 1);

    private static RetroactivePersonUpdate.CorrectionRequest Request(int from, int to,
        DateOnly? birthBound = null, DateOnly? deathBound = null) => new()
        {
            ValidFrom = Date(from),
            ValidTo = Date(to),
            LatestPossibleBirthDate = birthBound,
            EarliestPossibleDeathDate = deathBound,
            City = "Corrected"
        };
}
