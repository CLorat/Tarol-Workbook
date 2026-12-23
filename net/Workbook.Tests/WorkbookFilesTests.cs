using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tarol.Changes;
using Tarol.Files;
using Tarol.Kernel;
using Tarol.Persistence;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>Where photos are kept: a deployment without its keys doesn't start; memory makes its own.</summary>
public sealed class WorkbookFilesTests
{
    private const string Database = "Host=localhost;Database=workbook";
    private static readonly string Master = Convert.ToBase64String(new byte[32]);
    private static readonly string Link = new('k', 32);

    [Theory]
    [InlineData(false, true, WorkbookFiles.MasterKey)]
    [InlineData(true, false, "Tarol:Files:Links:Keys:0")]
    public void ADeploymentWithoutItsKeysDoesNotStart(bool master, bool link, string named)
    {
        var settings = new Dictionary<string, string?>();
        if (master)
            settings[WorkbookFiles.MasterKey] = Master;
        if (link)
            settings["Tarol:Files:Links:Keys:0"] = Link;

        var refused = Assert.Throws<InvalidOperationException>(() => Builder().UseWorkbookFiles(Database, Configuration(settings)));
        Assert.StartsWith(named, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADeploymentWithItsKeysAndMemoryWithoutThemStart()
    {
        Builder().UseWorkbookFiles(Database, Configuration(new() { [WorkbookFiles.MasterKey] = Master, ["Tarol:Files:Links:Keys:0"] = Link }));

        var memory = Builder();
        memory.UseWorkbookFiles(null, Configuration([]));
        using var provider = memory.Services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IFileStore>());
    }

    private static TarolBuilder Builder()
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        return services.AddTarol(Workbook.GeneratedModule.Module).UseWorkbookStore(null);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
}
