using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

public static class ConfiguredSourceExtensions
{
    extension(ConfiguredSource source)
    {
        /// <summary>The descriptor for a reader of the source's own registry, with the whole credential.</summary>
        public SourceDescriptor ToDetectorDescriptor() =>
            new(source.Type, source.Url, source.Credential, source.PackageId, source.SourceId);

        /// <summary>
        /// The detector's descriptor without the credential's custom header, which only version detection reads.
        /// Enrichers fetch from third-party hosts, such as GitHub or any changelog URL, so a user-chosen
        /// header name must not travel to them.
        /// </summary>
        internal SourceDescriptor ToEnricherDescriptor() =>
            source.ToDetectorDescriptor() with { Credential = source.Credential with { KeyHeader = null } };
    }
}
