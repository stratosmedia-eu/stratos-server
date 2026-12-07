// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Identity;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Setup;

/// <summary>
/// The one-time setup code of a server without an admin account (DECISIONS.md D-16): whoever can read the
/// server's log or its data directory may claim the server from another machine.
/// </summary>
/// <param name="options">Gives the data directory.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">Receives the code, which is the point: the log is one of the two places to read it.</param>
/// <remarks>
/// Every start of the server creates a new code, valid for <see cref="Lifetime"/>; restarting the server is how to
/// get another one. The code is also written to <c>{DataDir}/setup-code.txt</c> (readable by the server's account
/// only) with the time it stops working, and the file is deleted when the setup is done. Twelve characters from an
/// alphabet without look-alikes are 60 bits; callers from other machines are rate-limited on top.
/// </remarks>
internal sealed partial class SetupCode(IOptions<StratosOptions> options, TimeProvider time, ILogger<SetupCode> logger)
{
    /// <summary>The name of the file below the data directory.</summary>
    public const string FileName = "setup-code.txt";

    private const string Alphabet = SetupLink.CodeAlphabet;
    private const int Length = SetupLink.CodeLength;
    private const int GroupLength = 4;

    private readonly Lock _gate = new();
    private string? _code;
    private DateTimeOffset _expiresAt;

    /// <summary>Gets how long a code works after the server created it.</summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(30);

    /// <summary>Gets the full path of the file that holds the code.</summary>
    public string FilePath => Path.Combine(options.Value.DataDir, FileName);

    /// <summary>Gets when the code of this start stops working, creating the code first when there is none yet.</summary>
    public DateTimeOffset ExpiresAt => GetOrCreate().ExpiresAt;

    /// <summary>
    /// Gets the code of this start without dashes, for the setup link (AUTH-08), creating it first when there is none
    /// yet; empty once the setup is done.
    /// </summary>
    public string Code => GetOrCreate().Code;

    /// <summary>Gets a value indicating whether the code of this start no longer works; only a restart gives a new one.</summary>
    public bool IsExpired => time.GetUtcNow() >= ExpiresAt;

    /// <summary>Writes the code and how long it works to the log, creating it first when this start has none yet.</summary>
    public void Announce()
    {
        var (code, expiresAt) = GetOrCreate();
        LogSetupCode(logger, Format(code), (int)Lifetime.TotalMinutes, expiresAt, FilePath);
    }

    /// <summary>Checks a code a caller sent, in constant time. Case, dashes, and spaces do not matter.</summary>
    /// <param name="candidate">The code as it came in, or <c>null</c> for none.</param>
    /// <returns><c>true</c> when it is the code of this start and that code still works.</returns>
    public bool Matches(string? candidate)
    {
        if (candidate is null || candidate.Length > Length * 2)
        {
            return false;
        }

        var (code, expiresAt) = GetOrCreate();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Normalize(candidate)), Encoding.UTF8.GetBytes(code))
            && time.GetUtcNow() < expiresAt;
    }

    /// <summary>Deletes the code once the setup is done. Calling it again does nothing.</summary>
    public void Retire()
    {
        lock (_gate)
        {
            // An unguessable value that matches nothing a caller can send, so that no new code is created afterwards.
            _code = string.Empty;
            _expiresAt = DateTimeOffset.MinValue;
            File.Delete(FilePath);
        }
    }

    private static string Normalize(string text) =>
        string.Concat(text.Where(character => character != '-' && !char.IsWhiteSpace(character))).ToUpperInvariant();

    private static string Format(string code) =>
        string.Join('-', Enumerable.Range(0, Length / GroupLength).Select(group => code.Substring(group * GroupLength, GroupLength)));

    private (string Code, DateTimeOffset ExpiresAt) GetOrCreate()
    {
        lock (_gate)
        {
            if (_code is not null)
            {
                return (_code, _expiresAt);
            }

            // A code of an earlier start is worth nothing from now on, whatever the file says.
            var code = RandomNumberGenerator.GetString(Alphabet, Length);
            var expiresAt = time.GetUtcNow() + Lifetime;
            Directory.CreateDirectory(options.Value.DataDir);
            File.Delete(FilePath);
            PrivateStorage.WriteNewFile(FilePath, Encoding.UTF8.GetBytes(
                $"{Format(code)}{Environment.NewLine}Valid until {expiresAt:yyyy-MM-dd HH:mm} UTC. Restart the server for a new code.{Environment.NewLine}"));
            _expiresAt = expiresAt;
            return (_code = code, expiresAt);
        }
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "This server has no admin account yet. Set it up in a browser at /admin or with Stratos Server Manager. From another machine you need the setup code {SetupCode}. It is valid for {Minutes} minutes (until {ExpiresAt:HH:mm} UTC); restart the server for a new one. The code is also in {Path}.")]
    private static partial void LogSetupCode(ILogger logger, string setupCode, int minutes, DateTimeOffset expiresAt, string path);
}
