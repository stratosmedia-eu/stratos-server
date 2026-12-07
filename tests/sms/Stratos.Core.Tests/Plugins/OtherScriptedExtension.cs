// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Tests.Plugins;

/// <summary>A second extension type, for tests that need two independent circuits.</summary>
/// <param name="behavior">What the extension does when called.</param>
internal sealed class OtherScriptedExtension(Func<CancellationToken, Task<string>> behavior) : ScriptedExtension(behavior);
