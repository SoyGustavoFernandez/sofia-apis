using System.Reflection;
using DbUp;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SOFIA.Infrastructure.Persistence;
using SOFIA.IntegrationTests.Infrastructure;

namespace SOFIA.IntegrationTests.Persistence;

// The other tests build their schema from the EF model; this one builds it with the real DbUp scripts and compares
public class DbUpSchemaParityTests(SofiaWebAppFactory factory) : IClassFixture<SofiaWebAppFactory>
{
    private async Task<string> CreateDatabaseFromScriptsAsync()
    {
        var name = $"SofiaDbUp_{Guid.NewGuid():N}";
        var builder = new SqlConnectionStringBuilder(factory.ConnectionString) { InitialCatalog = name };
        _ = EnsureDatabase.For.SqlDatabase(builder.ConnectionString);
        var result = DeployChanges.To.SqlDatabase(builder.ConnectionString)
            .WithScriptsEmbeddedInAssembly(Assembly.Load("SOFIA.DbUp"))
            .LogToNowhere()
            .Build()
            .PerformUpgrade();
        _ = result.Successful.Should().BeTrue(because: result.Error?.ToString());
        await Task.CompletedTask;
        return builder.ConnectionString;
    }

    [Fact]
    public async Task EveryTableAndColumnOfTheEfModel_ExistsInTheDatabaseBuiltByTheScripts()
    {
        var connectionString = await CreateDatabaseFromScriptsAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options;
        using var context = new ApplicationDbContext(options, factory.CurrentUser);
        var actual = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        await using (var connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand("SELECT t.name, c.name FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id", connection);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (!actual.TryGetValue(reader.GetString(0), out var columns))
                {
                    columns = new(StringComparer.OrdinalIgnoreCase);
                    actual[reader.GetString(0)] = columns;
                }

                _ = columns.Add(reader.GetString(1));
            }
        }

        var problems = new List<string>();
        foreach (var entity in context.Model.GetEntityTypes().Where(e => e.GetTableName() is not null && e.GetViewName() is null))
        {
            var table = entity.GetTableName()!;
            if (!actual.TryGetValue(table, out var columns))
            {
                problems.Add($"missing table {table}");
                continue;
            }

            var id = StoreObjectIdentifier.Table(table, entity.GetSchema());
            foreach (var property in entity.GetProperties())
            {
                var column = property.GetColumnName(id);
                if (column is null)
                {
                    continue;
                }

                // Nullability is not compared: many scripted columns are nullable with a default the model always overrides (DT-018)
                if (!columns.Contains(column))
                {
                    problems.Add($"missing column {table}.{column}");
                }
            }
        }

        _ = string.Join("; ", problems.Distinct().Order()).Should().BeEmpty();
    }
}
