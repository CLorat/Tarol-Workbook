using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Images;

namespace Workbook.Tests;

/// <summary>The images the tests pull: all from the mirror on GHCR, never from Docker Hub (as Tarol Atlas's).</summary>
internal static class TestImages
{
    /// <summary>PostgreSQL, as deploy/workbook and the test site run it.</summary>
    public const string Postgres = "ghcr.io/clorat/mirror/postgres:17-alpine";

    /// <summary>Ryuk, Testcontainers' cleaner, at the version and digest Testcontainers 4.17.0 names.</summary>
    public const string Ryuk = "ghcr.io/clorat/mirror/testcontainers/ryuk:0.14.0@sha256:7c1a8a9a47c780ed0f983770a662f80deb115d95cce3e2daa3d12115b8cd28f0";

    /// <summary>Takes Ryuk from the mirror too; called before a test starts its first container.</summary>
    public static void UseMirror() => TestcontainersSettings.ResourceReaperImage = new DockerImage(Ryuk);
}
