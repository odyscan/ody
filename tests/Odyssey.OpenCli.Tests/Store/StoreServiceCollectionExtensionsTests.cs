using Microsoft.Extensions.DependencyInjection;
using Odyssey.Orchestration.Discovery;
using Odyssey.Orchestration.Scanning;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class StoreServiceCollectionExtensionsTests
{
    [Test]
    public async Task AddOpenCliStore_RegistersWorkspaceAndLocalStore()
    {
        using var tempDir = TempDir.Create();
        var services = new ServiceCollection().AddLogging();

        services.AddOpenCliStore(tempDir.Path);

        await using var provider = services.BuildServiceProvider();
        var workspace = provider.GetRequiredService<OdysseyWorkspace>();
        var store = provider.GetRequiredService<ILocalStore>();

        await Assert.That(workspace.RepositoryRoot).IsEqualTo(Path.GetFullPath(tempDir.Path));
        await Assert.That(store).IsTypeOf<SqliteLocalStore>();
    }

    [Test]
    public async Task AddOpenCliStore_ResolvesTheScanStore()
    {
        using var tempDir = TempDir.Create();
        var services = new ServiceCollection().AddLogging();
        services.AddOpenCliStore(tempDir.Path);
        services.AddIntegrationDiscovery();

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        await Assert.That(scope.ServiceProvider.GetRequiredService<IScanStore>()).IsTypeOf<LocalScanStore>();
    }

    [Test]
    public async Task AddOpenCliStore_AfterTheScanEngines_KeepsAnswersInTheWorkspace()
    {
        using var tempDir = TempDir.Create();
        var services = new ServiceCollection().AddLogging();
        services.AddIntegrationScanner();
        services.AddOpenCliStore(tempDir.Path);

        await using var provider = services.BuildServiceProvider();

        await Assert.That(provider.GetRequiredService<ISavedAnswerStore>()).IsTypeOf<SavedAnswerStore>();
    }

    [Test]
    public async Task AddOpenCliStore_TheVersionStoreSeesTheLocalStoresIntegrations()
    {
        using var temp = TempWorkspace.Create("odyssey-di-shared");
        var services = new ServiceCollection().AddLogging();
        services.AddOpenCliStore(temp.Root);
        await using var provider = services.BuildServiceProvider();
        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);

        var entry = await provider.GetRequiredService<ILocalStore>().UpsertIntegrationAsync(
            new InventoryEntry
            {
                Id = Guid.NewGuid(),
                Ecosystem = "nuget",
                Identifier = "Polly",
                ResolvedVersion = "8.0.0",
                DiscoveredAt = now,
                UpdatedAt = now,
                ResolvedFeedUrl = "https://feed.test/v3/index.json",
            },
            CancellationToken.None);

        var versions = provider.GetRequiredService<IntegrationVersionStore>();
        await versions.GetOrCreateVersionIdAsync(entry.Id, "8.0.0", CancellationToken.None);

        await Assert.That(await versions.GetVersionStringsAsync(entry.Id, CancellationToken.None))
            .IsEquivalentTo(["8.0.0"])
            .Because("a version row holds a foreign key to its integration, so this write fails against any other database");
    }

    [Test]
    public async Task AddOpenCliStore_WorkspaceReplacedAfterwards_TheStoreOpensTheReplacement()
    {
        using var original = TempWorkspace.Create("odyssey-di-original");
        using var replacement = TempWorkspace.Create("odyssey-di-replacement");
        var services = new ServiceCollection().AddLogging();
        services.AddOpenCliStore(original.Root);
        services.AddSingleton(replacement.Workspace);

        await using var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<ILocalStore>().InitializeAsync(CancellationToken.None);

        await Assert.That(File.Exists(replacement.Workspace.DatabasePath)).IsTrue();
    }

    [Test]
    public async Task AddOpenCliStore_NullServices_Throws()
    {
        await Assert.That(() => StoreServiceCollectionExtensions.AddOpenCliStore(null!, "."))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AddOpenCliStore_BlankRoot_Throws()
    {
        await Assert.That(() => new ServiceCollection().AddOpenCliStore(""))
            .Throws<ArgumentException>();
    }

    private sealed class TempDir : IDisposable
    {
        public required string Path { get; init; }

        public static TempDir Create()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "odyssey-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return new TempDir { Path = path };
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
