using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tarol.Changes.AspNetCore;
using Tarol.Files;
using Tarol.Files.Npgsql;
using Tarol.Persistence;
using Tarol.Persistence.Npgsql;

namespace Workbook.Hosting;

/// <summary>
/// Where the photos are kept: with the data (<see cref="WorkbookStorage"/>). In PostgreSQL every photo is encrypted with a
/// tenant key, which the master key <c>Tarol:DataProtection:MasterKey</c> (base64, 32 bytes) wraps, and a photo is shown
/// through a link signed with <c>Tarol:Files:Links:Keys:0</c> (at least 32 characters); both are secrets of the deployment and a
/// start without them fails. In memory (development, the end-to-end tests) both keys are made at start, as the data is.
/// </summary>
public static class WorkbookFiles
{
    /// <summary>The configuration key of the master key.</summary>
    public const string MasterKey = "Tarol:DataProtection:MasterKey";

    /// <summary>The configuration section of the signed links.</summary>
    public const string Links = "Tarol:Files:Links";

    /// <summary>The key store, the file store and the signed links, beside the store <see cref="WorkbookStorage"/> chose.</summary>
    /// <param name="tarol">The Tarol builder (after <c>UseWorkbookStore</c>).</param>
    /// <param name="connectionString">The PostgreSQL connection string, or <see langword="null"/> for memory.</param>
    /// <param name="configuration">The configuration with the keys.</param>
    /// <returns>The builder.</returns>
    public static TarolBuilder UseWorkbookFiles(this TarolBuilder tarol, string? connectionString, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(tarol);
        ArgumentNullException.ThrowIfNull(configuration);
        var services = tarol.Services;
        services.Configure<FileLinkOptions>(configuration.GetSection(Links));
        if (string.IsNullOrEmpty(connectionString))
        {
            services.TryAddSingleton<IKeyEncryptionKey>(new ConfiguredKeyEncryptionKey("memory", RandomNumberGenerator.GetBytes(32)));
            services.TryAddSingleton<IKeyStore>(p => new InMemoryKeyStore(p.GetRequiredService<IKeyEncryptionKey>(), p.GetRequiredService<TimeProvider>()));
            var link = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            services.PostConfigure<FileLinkOptions>(o =>
            {
                if (o.Keys.Count == 0)
                    o.Keys.Add(link);
            });
            return tarol.AddFiles().UseInMemoryBlobStore();
        }
        var master = configuration[MasterKey];
        if (string.IsNullOrEmpty(master))
            throw new InvalidOperationException($"{MasterKey} is not set: photos are encrypted with it (base64, 32 bytes; a secret of the deployment).");
        if (configuration.GetSection(Links).GetSection("Keys").GetChildren().FirstOrDefault()?.Value is not { Length: >= FileLinkOptions.MinKeyLength })
            throw new InvalidOperationException($"{Links}:Keys:0 is not set: photos are shown through links signed with it (at least {FileLinkOptions.MinKeyLength} characters; a secret of the deployment).");
        services.TryAddSingleton<IKeyEncryptionKey>(ConfiguredKeyEncryptionKey.FromBase64("k1", master));
        return tarol.UseNpgsqlKeyStore().AddFiles().UseNpgsqlBlobStore();
    }
}
