using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>Registers the internal scan targets a deployment has declared.</summary>
public static class InternalScanTargetsExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Registers the ranges <see cref="InternalScanTargets.ConfigurationKey"/> names.</summary>
        /// <exception cref="ArgumentException">
        /// An entry is not an allowed CIDR range, or the key holds one value.
        /// </exception>
        public IServiceCollection AddInternalScanTargets(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(configuration);

            var section = configuration.GetSection(InternalScanTargets.ConfigurationKey);

            if (!string.IsNullOrEmpty(section.Value))
            {
                throw new ArgumentException(
                    $"{InternalScanTargets.ConfigurationKey} is a list of CIDR ranges, not one value. Write " +
                    "it as an array, or number the environment variable, for example " +
                    "Odyssey__InternalScanTargets__0.",
                    nameof(configuration));
            }

            return services.AddInternalScanTargets(section.Get<string[]>());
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
