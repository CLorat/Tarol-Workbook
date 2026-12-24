using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Tarol.Changes;
using Tarol.Persistence;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>
/// Where the data is kept (W-34): a deployment without its connection string doesn't start; memory is for Development and
/// for a host that says so.
/// </summary>
public sealed class WorkbookStorageTests
{
    private const string Database = "Host=localhost;Database=workbook";

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void ADeploymentWithoutItsConnectionStringDoesNotStart(string environment)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Store(environment, []));

        Assert.Contains("ConnectionStrings:Workbook", refused.Message, StringComparison.Ordinal);
        Assert.Contains(WorkbookStorage.InMemory, refused.Message, StringComparison.Ordinal);
        Assert.Contains(environment, refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    // a misspelt name is a missing one
    [InlineData("ConnectionStrings:Workbok", Database)]
    [InlineData("ConnectionStrings:Workbook", "")]
    [InlineData(WorkbookStorage.InMemory, "false")]
    [InlineData(WorkbookStorage.InMemory, "yes")]
    public void WhatIsNotTheConnectionStringOrThePermissionDoesNotStartIt(string key, string value)
        => Assert.Throws<InvalidOperationException>(() => Store("Production", new() { [key] = value }));

    [Fact]
    public void DevelopmentIsInMemoryWithoutBeingAsked()
        => Assert.True(Store("Development", []).UsesInMemoryStore);

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    public void InMemoryElsewhereIsAskedFor(string value)
        => Assert.True(Store("Production", new() { [WorkbookStorage.InMemory] = value }).UsesInMemoryStore);

    [Fact]
    public void TheRunThatWritesTheOpenApiDocumentNeedsNoDatabase()
        => Assert.True(Store("Production", [], allowInMemory: true).UsesInMemoryStore);

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void WithTheConnectionStringTheDataIsInPostgreSql(string environment)
    {
        var tarol = Store(environment, new() { ["ConnectionStrings:Workbook"] = Database, [WorkbookStorage.InMemory] = "true" });

        Assert.False(tarol.UsesInMemoryStore);
        Assert.Contains(tarol.Services, s => s.ServiceType == typeof(Npgsql.NpgsqlDataSource));
    }

    private static TarolBuilder Store(string environment, Dictionary<string, string?> settings, bool allowInMemory = false)
        => new ServiceCollection().AddTarol(Workbook.GeneratedModule.Module).UseWorkbookStore(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), new Environment(environment), allowInMemory);

    /// <summary>A host's environment by its name.</summary>
    /// <param name="name">Development, Staging or Production.</param>
    internal sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "Workbook.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
