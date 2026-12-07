// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>
/// The kinds of job the enabled plugins handle, with their limits, read once from the registered
/// <see cref="IBackgroundJobHandler"/>s (plugins change only with a restart, D-03).
/// </summary>
public sealed class BackgroundJobKinds
{
    /// <summary>How many attempts a job of an unknown kind gets (its plugin may come back).</summary>
    public const int DefaultMaxAttempts = 3;

    private readonly Dictionary<string, BackgroundJobKind> _kinds;

    /// <summary>Reads the kinds from the handlers.</summary>
    /// <param name="scopes">Creates the scope the handlers are resolved in.</param>
    /// <param name="options">The queue's options, for the configured concurrency per kind.</param>
    /// <exception cref="InvalidOperationException">Thrown when two handlers claim the same kind, or a kind is not valid.</exception>
    public BackgroundJobKinds(IServiceScopeFactory scopes, BackgroundJobOptions options)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(options);

        using var scope = scopes.CreateScope();
        _kinds = new(StringComparer.Ordinal);
        foreach (var handler in scope.ServiceProvider.GetServices<IBackgroundJobHandler>())
        {
            if (!IsValidKind(handler.Kind))
            {
                throw new InvalidOperationException($"The job handler {handler.GetType().FullName} names a kind that is not valid: '{handler.Kind}'.");
            }

            var concurrency = options.Concurrency.TryGetValue(handler.Kind, out var configured) ? configured : handler.MaxConcurrency;
            if (!_kinds.TryAdd(handler.Kind, new BackgroundJobKind(handler.Kind, Math.Max(1, concurrency), Math.Max(1, handler.MaxAttempts), handler.IsAnalysis)))
            {
                throw new InvalidOperationException($"Two job handlers claim the kind '{handler.Kind}'.");
            }
        }
    }

    /// <summary>Gets the kinds.</summary>
    public IReadOnlyCollection<BackgroundJobKind> All => _kinds.Values;

    /// <summary>Gets how many attempts a job of a kind gets.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The handler's number, or <see cref="DefaultMaxAttempts"/> for a kind no handler claims.</returns>
    public int MaxAttempts(string kind) => _kinds.TryGetValue(kind, out var found) ? found.MaxAttempts : DefaultMaxAttempts;

    /// <summary>Tells whether a kind is an analysis kind: its jobs wait for the schedule, a pause, and transcodes.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><c>true</c> when a handler claims the kind and marks it as analysis.</returns>
    public bool IsAnalysis(string kind) => _kinds.TryGetValue(kind, out var found) && found.IsAnalysis;

    /// <summary>Tells whether a text is a valid job kind: 1 to 100 lowercase letters, digits, '.' and '-', starting with a letter.</summary>
    /// <param name="kind">The text.</param>
    /// <returns><c>true</c> when it is.</returns>
    public static bool IsValidKind(string? kind) =>
        kind is { Length: > 0 and <= BackgroundJobRequest.MaxKindLength }
        && char.IsAsciiLetterLower(kind[0])
        && kind.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '.' or '-');
}

/// <summary>One kind of job and its limits.</summary>
/// <param name="Name">The kind.</param>
/// <param name="MaxConcurrency">How many of its jobs run at the same time.</param>
/// <param name="MaxAttempts">How many attempts a job gets.</param>
/// <param name="IsAnalysis">Whether its jobs wait while a transcode runs, while paused, and outside the schedule windows.</param>
public sealed record BackgroundJobKind(string Name, int MaxConcurrency, int MaxAttempts, bool IsAnalysis);
