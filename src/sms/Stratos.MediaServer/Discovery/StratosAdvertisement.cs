// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Stratos.MediaServer.Discovery;

/// <summary>
/// What the server announces by DNS-SD (CLI-CORE-03, SSM-02.4, SSM-R1): the service <c>_stratos._tcp</c> with the
/// server's name as the instance and the native API's port. While unclaimed it also carries the subtype
/// <c>_unclaimed</c> and a TXT record with its ID and version for the setup (D-16); once claimed, only name and port
/// (the TXT record is <c>txtvers=1</c> alone). Never a setup code, account, profile or path.
/// </summary>
internal sealed class StratosAdvertisement
{
    public const string ServiceType = "_stratos._tcp.local";
    public const string UnclaimedSubtype = "_unclaimed";

    /// <summary>TTL of records about the host (SRV, A), RFC 6762 §10.</summary>
    public const uint HostTtl = 120;

    /// <summary>TTL of the other records (PTR, TXT), RFC 6762 §10.</summary>
    public const uint OtherTtl = 4500;

    private static readonly DnsName _service = DnsName.Parse(ServiceType);
    private static readonly DnsName _unclaimed = DnsName.Parse($"{UnclaimedSubtype}._sub.{ServiceType}");
    private static readonly DnsName _servicesMeta = DnsName.Parse("_services._dns-sd._udp.local");

    // Built once, so the same record answers several questions and is sent once (record equality compares the RDATA array by reference).
    private readonly DnsName _instance;
    private readonly MdnsRecord _meta;
    private readonly MdnsRecord _servicePointer;
    private readonly MdnsRecord _unclaimedPointer;
    private readonly MdnsRecord _srv;
    private readonly MdnsRecord _txt;
    private readonly IReadOnlyList<MdnsRecord> _addressRecords;
    private readonly DnsName _host;

    public StratosAdvertisement(Guid serverId, string serverName, string version, ushort port, IReadOnlyList<IPAddress> addresses, bool claimed)
    {
        var label = DnsName.FitLabel(serverName);
        _instance = _service.Prepend(label.Length == 0 ? "Stratos" : label);

        // A host name of our own (not the machine's), so it cannot clash with the system's responder and names no person.
        _host = DnsName.Parse($"stratos-{serverId.ToString("N", CultureInfo.InvariantCulture)[..12]}.local");
        IsClaimed = claimed;
        IReadOnlyList<string> txt = claimed
            ? ["txtvers=1"]
            : ["txtvers=1", $"id={serverId:D}", $"ver={version}", "claimed=0", "proto=http"];
        _meta = new MdnsRecord(_servicesMeta, MdnsWire.TypePtr, CacheFlush: false, OtherTtl, MdnsWire.PtrData(_service));
        _servicePointer = new MdnsRecord(_service, MdnsWire.TypePtr, CacheFlush: false, OtherTtl, MdnsWire.PtrData(_instance));
        _unclaimedPointer = new MdnsRecord(_unclaimed, MdnsWire.TypePtr, CacheFlush: false, OtherTtl, MdnsWire.PtrData(_instance));
        _srv = new MdnsRecord(_instance, MdnsWire.TypeSrv, CacheFlush: true, HostTtl, MdnsWire.SrvData(port, _host));
        _txt = new MdnsRecord(_instance, MdnsWire.TypeTxt, CacheFlush: true, OtherTtl, MdnsWire.TxtData(txt));
        _addressRecords = [.. addresses
            .Where(address => address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
            .Select(address => new MdnsRecord(
                _host,
                address.AddressFamily == AddressFamily.InterNetwork ? MdnsWire.TypeA : MdnsWire.TypeAaaa,
                CacheFlush: true,
                HostTtl,
                address.GetAddressBytes()))];
    }

    public bool IsClaimed { get; }

    public DnsName Instance => _instance;

    /// <summary>Every record, for the announcement at start and after a change, or with TTL 0 as the goodbye (RFC 6762 §8.3, §10.1).</summary>
    public IReadOnlyList<MdnsRecord> All(bool goodbye = false)
    {
        IEnumerable<MdnsRecord> records = [_meta, _servicePointer, .. IsClaimed ? Array.Empty<MdnsRecord>() : [_unclaimedPointer], _srv, _txt, .. _addressRecords];
        return goodbye ? [.. records.Select(record => record with { Ttl = 0 })] : [.. records];
    }

    /// <summary>The answer to a query, or empty lists when nothing in it is about this server.</summary>
    public (IReadOnlyList<MdnsRecord> Answers, IReadOnlyList<MdnsRecord> Additional) Answer(IReadOnlyList<MdnsQuestion> questions)
    {
        var answers = new List<MdnsRecord>();
        var additional = new List<MdnsRecord>();
        foreach (var question in questions)
        {
            var any = question.Type == MdnsWire.TypeAny;
            if (question.Name.Equals(_servicesMeta) && (any || question.Type == MdnsWire.TypePtr))
            {
                answers.Add(_meta);
            }
            else if ((question.Name.Equals(_service) || (!IsClaimed && question.Name.Equals(_unclaimed))) && (any || question.Type == MdnsWire.TypePtr))
            {
                answers.Add(question.Name.Equals(_service) ? _servicePointer : _unclaimedPointer);
                additional.AddRange([_srv, _txt, .. _addressRecords]);
            }
            else if (question.Name.Equals(_instance))
            {
                if (any || question.Type == MdnsWire.TypeSrv)
                {
                    answers.Add(_srv);
                    additional.AddRange(_addressRecords);
                }

                if (any || question.Type == MdnsWire.TypeTxt)
                {
                    answers.Add(_txt);
                }
            }
            else if (question.Name.Equals(_host))
            {
                answers.AddRange(_addressRecords.Where(record => any || record.Type == question.Type));
            }
        }

        // An additional record that is also an answer is sent once (RFC 6762 §12).
        return (answers.Distinct().ToArray(), additional.Except(answers).Distinct().ToArray());
    }
}
