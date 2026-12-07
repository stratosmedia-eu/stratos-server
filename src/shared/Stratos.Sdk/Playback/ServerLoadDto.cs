// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// How busy a server is. A client that can play a title from several servers uses it as one factor
/// when it picks the source (DECISIONS.md D-14).
/// </summary>
/// <param name="ActiveStreams">The number of streams the server is delivering right now.</param>
/// <param name="TranscodeSlotsFree">The number of further transcodes the server can start right now.</param>
public sealed record ServerLoadDto(int ActiveStreams, int TranscodeSlotsFree);
