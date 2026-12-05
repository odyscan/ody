using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>Derives screening from two facts: who named the host, and the install's tenancy.</summary>
public static class TenancyExtensions
{
    extension(HostNamedBy namedBy)
    {
        /// <summary>
        /// How strictly a host named this way is screened under <paramref name="tenancy"/>. Anything not
        /// named here gets <see cref="ScreeningLevel.PublicOnly"/>.
        /// </summary>
        public ScreeningLevel ScreeningUnder(Tenancy tenancy) => namedBy switch
        {
            HostNamedBy.Operator => ScreeningLevel.Floor,
            HostNamedBy.Tenant when tenancy is Tenancy.SingleTenant => ScreeningLevel.Floor,
            HostNamedBy.Tenant when tenancy is Tenancy.MultiTenant => ScreeningLevel.PublicOrListed,
            _ => ScreeningLevel.PublicOnly,
        };
    }

    extension(ScreeningLevel level)
    {
        /// <summary>Whether a connection to <paramref name="address"/> is refused at this level.</summary>
        /// <remarks>
        /// The floor is checked first at every level, so a listed range cannot reopen the cloud metadata
        /// addresses inside it.
        /// </remarks>
        public bool Refuses(IPAddress address, InternalScanTargets targets)
        {
            ArgumentNullException.ThrowIfNull(address);
            ArgumentNullException.ThrowIfNull(targets);

            if (address.IsAlwaysRefused())
                return true;

            if (level is ScreeningLevel.Floor)
                return false;

            return address.IsInternalAddress()
                && !(level is ScreeningLevel.PublicOrListed && targets.Contains(address));
        }
    }

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Records the install's tenancy. Registrations may repeat it, but two that disagree throw, so
        /// registration order cannot pick a security setting.
        /// </summary>
        /// <exception cref="InvalidOperationException">Another registration recorded a different tenancy.</exception>
        public IServiceCollection AddTenancy(Tenancy tenancy)
        {
            if (!Enum.IsDefined(tenancy))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tenancy), tenancy,
                    $"Tenancy must be {nameof(Tenancy.MultiTenant)} or {nameof(Tenancy.SingleTenant)}.");
            }

            var settings = new TenancySettings(tenancy);
            var recorded = services
                .FirstOrDefault(descriptor => descriptor.ServiceType == typeof(TenancySettings))
                ?.ImplementationInstance as TenancySettings;

            if (recorded is null)
            {
                services.AddSingleton(settings);
            }
            else if (recorded.Tenancy != settings.Tenancy)
            {
                throw new InvalidOperationException(
                    $"Tenancy is already registered as {recorded.Tenancy}, but this registration asks for " +
                    $"{settings.Tenancy}. A deployment serves one organization or many, so every " +
                    "registration must agree.");
            }

            return services;
        }
    }

    extension(IServiceProvider provider)
    {
        /// <summary>
        /// The registered tenancy, or <see cref="Tenancy.MultiTenant"/>, so an install that forgets
        /// <c>AddTenancy</c> is too strict rather than open.
        /// </summary>
        public Tenancy ResolveTenancy() =>
            provider.GetService<TenancySettings>()?.Tenancy ?? Tenancy.MultiTenant;
    }
}
