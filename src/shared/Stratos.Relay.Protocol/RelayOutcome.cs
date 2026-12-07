// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Stratos.Relay.Protocol;

/// <summary>The result of a step a relay may refuse: a value, or the relay's (or this side's) error.</summary>
/// <typeparam name="T">The value's type.</typeparam>
/// <param name="Value">The value on success; otherwise <c>null</c>.</param>
/// <param name="Error">The refusal; otherwise <c>null</c>.</param>
public sealed record RelayOutcome<T>(T? Value, RelayError? Error)
    where T : class
{
    /// <summary>Gets whether the step succeeded.</summary>
    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Value is not null && Error is null;
}
