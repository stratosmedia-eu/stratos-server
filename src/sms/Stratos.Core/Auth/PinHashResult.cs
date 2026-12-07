// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth;

/// <summary>What <see cref="IPinHasher.Hash"/> produces: the profile's wrapped PIN key and the hash made with it.</summary>
/// <param name="PinKey">The wrapped PIN key to store on the profile.</param>
/// <param name="PinHash">The hash of the PIN.</param>
public readonly record struct PinHashResult(string PinKey, string PinHash);
