namespace Odyssey.Abstractions;

/// <summary>
/// A part one ecosystem supplies, found by <see cref="EcosystemKeyedExtensions"/>' <c>ByEcosystem</c>.
/// </summary>
public interface IEcosystemKeyed
{
    /// <summary>The ecosystem key, such as <c>nuget</c>.</summary>
    string Ecosystem { get; }
}
