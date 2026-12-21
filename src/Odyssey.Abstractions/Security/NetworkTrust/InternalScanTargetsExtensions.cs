using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>Registers the internal scan targets a deployment has declared.</summary>
public static class InternalScanTargetsExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the ranges <see cref="InternalScanTargets.ConfigurationKey"/> names: an array, or one
        /// comma-separated value such as <c>10.20.0.5/32,10.30.0.0/24</c>, never both.
        /// </summary>
        /// <exception cref="ArgumentException">An entry is not an allowed CIDR range, or both forms are set.</exception>
        public IServiceCollection AddInternalScanTargets(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(configuration);

            var section = configuration.GetSection(InternalScanTargets.ConfigurationKey);
            var oneLine = section.Value?.Split(
                ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
            var listed = section.Get<string[]>() ?? [];

            if (oneLine.Length > 0 && listed.Length > 0)
            {
                throw new ArgumentException(
                    $"{InternalScanTargets.ConfigurationKey} is set both as one comma-separated value and as " +
                    "a list. Use one form, so no range is opened from a source you meant to replace.");
            }

            return services.AddInternalScanTargets([.. oneLine, .. listed]);
        }

        /// <summary>Parses and registers <paramref name="entries"/>, so a bad entry fails startup.</summary>
        /// <exception cref="ArgumentException">An entry is not an allowed CIDR range.</exception>
        /// <exception cref="InvalidOperationException">
        /// Another registration already listed different ranges for this deployment.
        /// </exception>
        internal IServiceCollection AddInternalScanTargets(IEnumerable<string>? entries)
        {
            var targets = InternalScanTargets.Parse(entries);
            var recorded = services
                .FirstOrDefault(descriptor => descriptor.ServiceType == typeof(InternalScanTargets))
                ?.ImplementationInstance as InternalScanTargets;

            if (recorded is null)
            {
                services.AddSingleton(targets);
            }
            else if (!recorded.Ranges.SequenceEqual(targets.Ranges))
            {
                throw new InvalidOperationException(
                    $"Internal scan targets are already registered as [{string.Join(", ", recorded.Ranges)}], " +
                    $"but this registration asks for [{string.Join(", ", targets.Ranges)}]. A deployment opens " +
                    "one set of ranges, so every registration must agree.");
            }

            return services;
        }
    }
}
