// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.MediaServer.Discovery;

/// <summary>
/// A DNS name as its labels. A service instance name is one label that may contain dots and spaces
/// (<c>Living room._stratos._tcp.local</c>), so names are never split on dots after they are built.
/// </summary>
internal sealed class DnsName : IEquatable<DnsName>
{
    public const int MaxLabelBytes = 63;

    public DnsName(IReadOnlyList<string> labels) => Labels = labels;

    public IReadOnlyList<string> Labels { get; }

    /// <summary>Builds a name from dotted text whose labels contain no dots (service types, host names).</summary>
    public static DnsName Parse(string dotted) => new(dotted.TrimEnd('.').Split('.'));

    /// <summary>Puts one label in front (an instance name or a subtype before the service type).</summary>
    public DnsName Prepend(string label) => new([label, .. Labels]);

    /// <summary>Shortens a label to at most 63 bytes of UTF-8 without cutting a character.</summary>
    public static string FitLabel(string text)
    {
        var label = text.Trim();
        while (Encoding.UTF8.GetByteCount(label) > MaxLabelBytes)
        {
            label = label[..^(char.IsLowSurrogate(label[^1]) ? 2 : 1)];
        }

        return label;
    }

    // DNS compares names without regard to ASCII case (RFC 6762 §16).
    public bool Equals(DnsName? other) =>
        other is not null
        && other.Labels.Count == Labels.Count
        && Labels.Zip(other.Labels).All(pair => string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));

    public override bool Equals(object? obj) => Equals(obj as DnsName);

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (var label in Labels)
        {
            hash.Add(label, StringComparer.OrdinalIgnoreCase);
        }

        return hash.ToHashCode();
    }

    public override string ToString() => string.Join('.', Labels);
}
