using Odyssey.Abstractions;
using Odyssey.Npm;
using Odyssey.NuGet;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>The facts the NuGet and npm engines register, for a test that builds its subject by hand.</summary>
public static class BuiltInEcosystems
{
    public static IReadOnlyList<IEcosystem> All { get; } = [new NuGetEcosystem(), new NpmEcosystem()];

    public static Ecosystems Facts { get; } = new(All);
}
