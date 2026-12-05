using Odyssey.Npm.Discovery;
using Odyssey.NuGet.Discovery;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Discovery;

namespace Odyssey.OpenCli.Commands.Discover;

/// <summary>Builds a fresh <see cref="FeedResolver"/> for each run, so its per-directory cache lasts one run.</summary>
internal sealed class FeedResolverFactory(
    OdysseyWorkspace workspace, NuGetConfigReader nuGetConfigReader, NpmConfigReader npmConfigReader)
{
    public FeedResolver Create() => new(workspace.RepositoryRoot, nuGetConfigReader, npmConfigReader);
}
