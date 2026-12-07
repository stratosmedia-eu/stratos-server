// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The body of <c>GET /api/v1/system/bandwidth</c> (SSM-10.2): what the server sends to players now. Server admins on the
/// administration port; numbers only.
/// </summary>
/// <param name="BytesPerSecond">The total sent per second, averaged over the last few seconds (streaming sessions and direct play).</param>
/// <param name="Streams">The open streaming sessions and what each receives.</param>
/// <param name="DirectPlayBytesPerSecond">Of the total, what went to direct play, which has no session to attribute it to.</param>
public sealed record ServerBandwidthDto(long BytesPerSecond, IReadOnlyList<StreamBandwidthDto> Streams, long DirectPlayBytesPerSecond);

/// <summary>What one streaming session receives.</summary>
/// <param name="SessionId">The streaming session.</param>
/// <param name="ItemId">The item it plays.</param>
/// <param name="BytesPerSecond">Bytes sent per second, averaged over the last few seconds.</param>
/// <param name="BytesSent">Bytes sent since the session opened.</param>
public sealed record StreamBandwidthDto(Guid SessionId, Guid ItemId, long BytesPerSecond, long BytesSent);
