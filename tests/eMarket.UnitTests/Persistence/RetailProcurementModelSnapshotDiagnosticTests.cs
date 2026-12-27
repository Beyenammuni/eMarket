using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.UnitTests.Persistence;

public sealed class RetailProcurementModelSnapshotDiagnosticTests
{
    [Fact]
    public void Runtime_model_matches_migration_snapshot()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelSnapshotDiagnostic;User Id=sa;Password=NotARealPassword123!;TrustServerCertificate=True")
            .Options;

        using var db = new AppDbContext(options);
        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        var snapshot = migrationsAssembly.ModelSnapshot
            ?? throw new InvalidOperationException("Migration model snapshot was not found.");
        var runtimeSnapshot = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot.Model);
        var differ = db.GetService<IMigrationsModelDiffer>();
        var operations = differ.GetDifferences(
            runtimeSnapshot.GetRelationalModel(),
            db.Model.GetRelationalModel());

        var details = operations.Select(operation =>
        {
            var properties = operation.GetType().GetProperties()
                .Where(property => property.Name is "Name" or "Table" or "Schema" or "NewName" or "ColumnType")
                .Select(property => $"{property.Name}={property.GetValue(operation)}");
            return $"{operation.GetType().Name}: {string.Join(", ", properties)}";
        });
        Assert.True(operations.Count == 0, string.Join(Environment.NewLine, details));
    }
}
