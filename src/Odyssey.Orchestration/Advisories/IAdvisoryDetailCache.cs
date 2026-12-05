using Odyssey.Abstractions.Advisories;

namespace Odyssey.Orchestration.Advisories;

/// <summary>
/// Optional cache of advisory detail by id, kept across runs. Detail rarely changes, so a host that scans
/// often can skip re-fetching it. Only successful fetches are stored, and which versions are affected is
/// never cached.
/// </summary>
public interface IAdvisoryDetailCache
{
    bool TryGet(string id, out SecurityAdvisory advisory);

    void Set(string id, SecurityAdvisory advisory);
}
