// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Identity.Passwords;

namespace Stratos.MediaServer.Identity;

/// <summary>Registers the server identity and the Data Protection key ring that encrypts it.</summary>
internal static class IdentityServiceCollectionExtensions
{
    /// <summary>The name of the key ring folder below the data directory.</summary>
    internal const string KeyRingDirectoryName = "keys";

    /// <summary>
    /// The Data Protection application name. It is a constant so that the key file still decrypts after the
    /// server's binaries move to another path (the default is derived from that path).
    /// </summary>
    private const string ApplicationName = "Stratos";

    /// <summary>
    /// Registers <see cref="IServerIdentity"/> and keeps the Data Protection key ring in <c>{DataDir}/keys</c>.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>
    /// The key ring is stored without a further layer of encryption: what protects it is the permission
    /// mode of its folder (docs/admin/server-identity.md). Data Protection never deletes a key from the ring,
    /// so a key file written years ago still decrypts.
    /// </remarks>
    public static IServiceCollection AddStratosIdentity(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName(ApplicationName);
        services.AddOptions<KeyManagementOptions>()
            .Configure<IOptions<StratosOptions>, ILoggerFactory>((keyManagement, stratos, loggers) =>
            {
                var directory = Path.Combine(stratos.Value.DataDir, KeyRingDirectoryName);
                PrivateStorage.EnsureDirectory(directory, loggers.CreateLogger<ServerIdentity>());
                keyManagement.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(directory), loggers);
            });

        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<IPinHasher, KeyedPinHasher>();
        services.AddSingleton<SecondFactors.TotpService>();
        services.AddSingleton<Stratos.Core.Auth.SecondFactors.ISecondFactorVerifier>(provider => provider.GetRequiredService<SecondFactors.TotpService>());
        services.AddSingleton<ServerIdentity>();
        services.AddSingleton<IServerIdentity>(provider => provider.GetRequiredService<ServerIdentity>());
        return services;
    }
}
