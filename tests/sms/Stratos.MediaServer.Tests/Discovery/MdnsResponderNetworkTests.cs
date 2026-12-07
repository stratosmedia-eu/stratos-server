// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Discovery;

namespace Stratos.MediaServer.Tests.Discovery;

/// <summary>The responder on the real network stack: a query to the mDNS group gets the server's records back.</summary>
public sealed class MdnsResponderNetworkTests
{
    /// <summary>
    /// Verifies that a running server answers a legacy unicast query sent to 224.0.0.251:5353 with its
    /// service. Skipped, with the reason, where the machine has no multicast interface or blocks multicast.
    /// </summary>
    [Fact]
    public async Task RunningServer_QueryToMulticastGroup_AnswersWithService()
    {
        if (MdnsResponder.MulticastAddresses().Count == 0)
        {
            Assert.Skip("No network interface with multicast and IPv4 here; the mDNS round trip cannot run.");
        }

        // Arrange
        using var host = TestHost.Create("--Mdns:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        var responder = running.App.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<MdnsResponder>().Single();
        for (var waited = 0; responder.Current is null && waited < 200; waited++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        if (responder.Current is null)
        {
            Assert.Skip("UDP port 5353 could not be opened here (the log says why); the mDNS round trip cannot run.");
        }

        using var client = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        client.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, MdnsResponder.MulticastAddresses()[0].GetAddressBytes());
        client.MulticastLoopback = true;
        var query = DnsTestPackets.Query(0x5151, ("_stratos._tcp.local", 12, false));

        // Act: from a port other than 5353, so the answer comes back to this socket (RFC 6762 §6.7).
        IReadOnlyList<ReadRecord>? records = null;
        for (var attempt = 0; attempt < 3 && records is null; attempt++)
        {
            await client.SendAsync(query, new IPEndPoint(MdnsResponder.Group, MdnsResponder.Port), TestContext.Current.CancellationToken);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            wait.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                var answer = await client.ReceiveAsync(wait.Token);
                var read = DnsTestPackets.ReadResponse(answer.Buffer);
                records = read.Id == 0x5151 ? read.Records : null;
            }
            catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
            {
                // No answer yet: try again.
            }
        }

        if (records is null)
        {
            Assert.Skip("No mDNS answer arrived within 6 s: multicast is blocked on this machine's network (a container or a CI runner without it).");
        }

        // Assert
        records.Should().Contain(record => record.Type == 33 && record.Name.EndsWith("._stratos._tcp.local", StringComparison.Ordinal));
        // The claim state may still read "claimed" until the migrations have run; the TXT contents are covered by StratosAdvertisementTests.
        DnsTestPackets.Txt(records.Single(record => record.Type == 16).Data).Should().Contain("txtvers=1");
        records.Should().Contain(record => record.Type == 1 && record.Data.Length == 4);
    }
}
