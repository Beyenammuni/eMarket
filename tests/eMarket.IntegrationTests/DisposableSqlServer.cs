using Microsoft.Data.SqlClient;

namespace eMarket.IntegrationTests;

internal static class DisposableSqlServer
{
    public static string RequireConnection() => Validate(
        Environment.GetEnvironmentVariable("EMARKET_ALLOW_TEST_DATABASES"),
        Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER"));

    internal static string Validate(string? permission, string? connection)
    {
        if (permission != "CREATE_AND_DROP" || string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Explicit disposable database permission and a local SQL Server are required.");

        var options = new SqlConnectionStringBuilder(connection);
        const string prefix = @"(localdb)\EMarketTest_";
        var source = options.DataSource;
        var privateInstance = source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParseExact(source[prefix.Length..], "N", out _)
            && options.IntegratedSecurity;
        var loopback = source is "localhost,1433" or "127.0.0.1,1433";
        if ((!privateInstance && !loopback) ||
            (options.InitialCatalog.Length != 0 && !options.InitialCatalog.Equals("master", StringComparison.OrdinalIgnoreCase)) ||
            options.AttachDBFilename.Length != 0 || options.FailoverPartner.Length != 0 || options.UserInstance)
            throw new InvalidOperationException("Use a dedicated local test instance without an application catalog or alternate target.");

        options.InitialCatalog = "master";
        options.Pooling = false;
        return options.ConnectionString;
    }
}

public sealed class DisposableSqlServerTests
{
    [Theory]
    [InlineData(null, "Server=localhost,1433")]
    [InlineData("false", "Server=localhost,1433")]
    [InlineData("CREATE_AND_DROP", "Server=remote.invalid,1433")]
    [InlineData("CREATE_AND_DROP", "Server=localhost,1433;Database=eMarket_Dev")]
    [InlineData("CREATE_AND_DROP", "Server=localhost,1433;Failover Partner=remote.invalid")]
    [InlineData("CREATE_AND_DROP", "Server=localhost,1433;AttachDbFilename=shared.mdf")]
    public void UnsafeTargetsAreRejectedBeforeOpening(string? permission, string connection)
        => Assert.Throws<InvalidOperationException>(() => DisposableSqlServer.Validate(permission, connection));
}
