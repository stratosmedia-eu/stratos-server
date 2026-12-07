// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Storage.Tests.Contracts;

namespace Stratos.Storage.Tests.Smb;

/// <summary>The common contract against the real share in <c>STRATOS_TEST_SMB</c>. Skipped when the variable is not set.</summary>
/// <param name="fixture">The real share.</param>
public sealed class SmbRealShareTests(SmbRealShareFixture fixture)
    : StorageProviderContract(fixture), IClassFixture<SmbRealShareFixture>;

/// <summary>The SMB location rules against the real share in <c>STRATOS_TEST_SMB</c>. Skipped when the variable is not set.</summary>
/// <param name="fixture">The real share.</param>
public sealed class SmbRealShareRootTests(SmbRealShareFixture fixture)
    : SmbRootContract(fixture), IClassFixture<SmbRealShareFixture>;
