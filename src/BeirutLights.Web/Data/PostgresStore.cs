using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BeirutLights.Web.Data;

/// <summary>
/// The same store model on PostgreSQL. A separate type only so it keeps its own migrations
/// (Data/PostgresMigrations); the app always asks for <see cref="StoreDbContext"/>.
/// </summary>
public sealed class PostgresStoreDbContext(DbContextOptions<PostgresStoreDbContext> options) : StoreDbContext(options);

/// <summary>Lets `dotnet ef migrations add … --context PostgresStoreDbContext` build the model without a server.</summary>
public sealed class PostgresStoreDbContextFactory : IDesignTimeDbContextFactory<PostgresStoreDbContext>
{
    public PostgresStoreDbContext CreateDbContext(string[] args)
    {
        DatabaseProvider.UseCompatibleTimestamps(); // same column types as at run time
        return new(new DbContextOptionsBuilder<PostgresStoreDbContext>().UseNpgsql("Host=localhost;Database=design_time_only").Options);
    }
}

/// <summary>Which database the app uses: <c>Database:Provider</c> = "Sqlite" (default) or "Postgres".</summary>
public static class DatabaseProvider
{
    public const string Sqlite = "Sqlite";
    public const string Postgres = "Postgres";

    public static bool IsPostgres(IConfiguration config) =>
        string.Equals(config["Database:Provider"], Postgres, StringComparison.OrdinalIgnoreCase);

    /// <summary>The PostgreSQL connection string (ConnectionStrings:Postgres), or a clear error if it is missing.</summary>
    public static string PostgresConnectionString(IConfiguration config) =>
        config.GetConnectionString("Postgres") is { Length: > 0 } cs
            ? cs
            : throw new InvalidOperationException(
                "ConnectionStrings:Postgres is not set. Locally: dotnet user-secrets set \"ConnectionStrings:Postgres\" \"Host=…;Database=…;Username=…;Password=…\". " +
                "On the server: the ConnectionStrings__Postgres environment variable.");

    /// <summary>
    /// The app stores UTC DateTimes without a kind (as SQLite does); keep that behaviour on PostgreSQL
    /// (timestamp without time zone) instead of Npgsql's strict UTC-only timestamptz mapping.
    /// </summary>
    public static void UseCompatibleTimestamps() => AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
}

/// <summary>
/// `dotnet BeirutLights.Web.dll copy-to-postgres [--replace]`: copies every table from the SQLite store
/// (ConnectionStrings:Store) into PostgreSQL (ConnectionStrings:Postgres), keeping all ids, then checks the row counts.
/// The SQLite file is only read. Without --replace it refuses to touch a PostgreSQL database that already has data.
/// </summary>
public static class PostgresCopy
{
    public static async Task<int> RunAsync(IConfiguration config, string sqliteConnectionString, bool replace)
    {
        DatabaseProvider.UseCompatibleTimestamps();
        var source = new StoreDbContext(new DbContextOptionsBuilder<StoreDbContext>().UseSqlite(sqliteConnectionString).Options);
        var target = new PostgresStoreDbContext(new DbContextOptionsBuilder<PostgresStoreDbContext>()
            .UseNpgsql(DatabaseProvider.PostgresConnectionString(config)).Options);
        await using var _s = source;
        await using var _t = target;

        Console.WriteLine($"Source: SQLite {new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(sqliteConnectionString).DataSource}");
        var csb = new Npgsql.NpgsqlConnectionStringBuilder(target.Database.GetConnectionString());
        Console.WriteLine($"Target: PostgreSQL {csb.Host}:{csb.Port}/{csb.Database} as {csb.Username}");

        await target.Database.MigrateAsync(); // creates the tables (and the database, if the role may)
        var types = InsertOrder(target.Model);

        var nonEmpty = new List<string>();
        foreach (var t in types)
            if (await CountAsync(target, t) > 0) nonEmpty.Add(t.GetTableName()!);
        if (nonEmpty.Count > 0)
        {
            if (!replace)
            {
                Console.Error.WriteLine($"PostgreSQL already has data in: {string.Join(", ", nonEmpty)}. Nothing was copied. Run again with --replace to overwrite it.");
                return 2;
            }
            var tables = string.Join(", ", types.Select(t => $"\"{t.GetTableName()}\""));
            await target.Database.ExecuteSqlRawAsync($"TRUNCATE {tables} RESTART IDENTITY CASCADE;");
            Console.WriteLine("Emptied the existing PostgreSQL tables (--replace).");
        }

        var sw = Stopwatch.StartNew();
        await using (var tx = await target.Database.BeginTransactionAsync())
        {
            foreach (var t in types)
            {
                var copied = (int)await (Task<int>)typeof(PostgresCopy).GetMethod(nameof(CopyTableAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                    .MakeGenericMethod(t.ClrType).Invoke(null, [source, target, t])!;
                Console.WriteLine($"  {t.GetTableName(),-24} {copied,6} rows");
            }
            await ResetSequencesAsync(target, types);
            await tx.CommitAsync();
        }

        // Verify: every table has the same number of rows on both sides.
        var problems = 0;
        foreach (var t in types)
        {
            var (a, b) = (await CountAsync(source, source.Model.FindEntityType(t.Name)!), await CountAsync(target, t));
            if (a != b) { problems++; Console.Error.WriteLine($"  MISMATCH {t.GetTableName()}: SQLite {a}, PostgreSQL {b}"); }
        }
        Console.WriteLine(problems == 0
            ? $"Done in {sw.Elapsed.TotalSeconds:0.0}s: {types.Count} tables copied and verified."
            : $"Finished with {problems} mismatched table(s).");
        return problems == 0 ? 0 : 1;
    }

    private static async Task<int> CopyTableAsync<T>(StoreDbContext source, StoreDbContext target, IEntityType type) where T : class
    {
        var rows = await source.Set<T>().AsNoTracking().ToListAsync();
        var shadow = type.GetProperties().Where(p => p.IsShadowProperty()).ToList();
        Dictionary<T, object?[]>? shadowValues = null;
        if (shadow.Count > 0)
        {
            // Shadow columns are not on the CLR object, so read them through a tracked query.
            var tracked = await source.Set<T>().ToListAsync();
            shadowValues = tracked.ToDictionary(e => e, e => shadow.Select(p => source.Entry(e).Property(p.Name).CurrentValue).ToArray(), ReferenceEqualityComparer.Instance as IEqualityComparer<T>);
            rows = tracked;
        }
        foreach (var chunk in rows.Chunk(500))
        {
            foreach (var row in chunk)
            {
                var entry = target.Entry(row);
                entry.State = EntityState.Added;
                if (shadowValues is not null)
                    for (var i = 0; i < shadow.Count; i++) entry.Property(shadow[i].Name).CurrentValue = shadowValues[row][i];
            }
            await target.SaveChangesAsync();
            target.ChangeTracker.Clear();
        }
        source.ChangeTracker.Clear();
        return rows.Count;
    }

    /// <summary>Ids were copied as-is; move each identity sequence past the highest id so new rows don't collide.</summary>
    private static async Task ResetSequencesAsync(StoreDbContext target, IEnumerable<IEntityType> types)
    {
        foreach (var t in types)
        {
            var key = t.FindPrimaryKey();
            if (key is not { Properties.Count: 1 } || key.Properties[0].ClrType != typeof(int) || key.Properties[0].ValueGenerated != ValueGenerated.OnAdd) continue;
            var table = t.GetTableName();
            var column = key.Properties[0].GetColumnName();
            await target.Database.ExecuteSqlRawAsync(
                $"SELECT setval(pg_get_serial_sequence('\"{table}\"', '{column}'), COALESCE((SELECT MAX(\"{column}\") FROM \"{table}\"), 0) + 1, false) WHERE pg_get_serial_sequence('\"{table}\"', '{column}') IS NOT NULL;");
        }
    }

    private static Task<int> CountAsync(StoreDbContext db, IEntityType type) =>
        (Task<int>)typeof(PostgresCopy).GetMethod(nameof(CountTypedAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(type.ClrType).Invoke(null, [db])!;

    private static Task<int> CountTypedAsync<T>(StoreDbContext db) where T : class => db.Set<T>().CountAsync();

    /// <summary>Tables ordered so every referenced (principal) table is filled before the tables that point to it.</summary>
    private static List<IEntityType> InsertOrder(IModel model)
    {
        var all = model.GetEntityTypes().Where(t => !t.IsOwned() && t.GetTableName() is not null).ToList();
        var done = new List<IEntityType>();
        var visiting = new HashSet<IEntityType>();
        void Visit(IEntityType t)
        {
            if (done.Contains(t) || !visiting.Add(t)) return;
            foreach (var fk in t.GetForeignKeys())
                if (fk.PrincipalEntityType != t) Visit(fk.PrincipalEntityType);
            done.Add(t);
        }
        foreach (var t in all) Visit(t);
        return done;
    }
}
