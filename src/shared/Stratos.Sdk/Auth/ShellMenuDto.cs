// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// What the shell's top bar and side rail show, and in which order (CLI-UI-10). The same shape is read (resolved for the
/// signed-in profile) and written (at the profile, account or server scope).
/// </summary>
/// <param name="Top">The top bar's entries, in order. An entry is <c>home</c>, <c>search</c>, <c>libraries</c>, <c>collections</c>, <c>downloads</c>, <c>notifications</c>, <c>settings</c> or <c>library:{id}</c>.</param>
/// <param name="Rail">The side rail's entries, in the same form. An entry is in one list only; <c>home</c> and <c>settings</c> are always in one of them.</param>
/// <param name="Source">When read: where the lists come from, <c>profile</c>, <c>account</c>, <c>server</c> or <c>factory</c> (the shipped default). Ignored when written.</param>
public sealed record ShellMenuDto(IReadOnlyList<string> Top, IReadOnlyList<string> Rail, string? Source = null);
