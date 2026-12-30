using System.Net;
using System.Net.Sockets;

namespace Nethra.ScannerAgent;

/// <summary>Sends questions to a multicast group and collects the answers that devices send back to this socket.</summary>
internal static class MulticastProbe
{
    private const int MaxPacketLength = 9000;
    private const int MaxPackets = 4000;
    private const int MaxPacketsPerSource = 150;
    private static readonly TimeSpan RoundLength = TimeSpan.FromSeconds(1);

    /// <summary>In each round of one second, sends what <paramref name="questions"/> returns for it and passes every answer to <paramref name="onAnswer"/>.</summary>
    // The port is an ephemeral one. Windows Firewall lets answers to it in for a few seconds after each multicast question,
    // while port 5353 or 1900 would need a firewall rule and is shared with Windows and the browsers, which can take the answers.
    public static async Task RunAsync(
        LocalNetwork network, IPEndPoint group, int rounds, Func<int, IEnumerable<byte[]>> questions, Action<IPAddress, ReadOnlyMemory<byte>> onAnswer, CancellationToken cancellationToken)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 20 };
        socket.Bind(new IPEndPoint(network.Address, 0));
        socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, network.Address.GetAddressBytes());
        socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1);

        var hosts = NetworkSelection.Hosts(network.Subnet).ToHashSet();
        var packetsBySource = new Dictionary<IPAddress, int>();
        var buffer = new byte[MaxPacketLength];
        var packets = 0;
        for (var round = 0; round < rounds; round++)
        {
            using var roundEnd = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            roundEnd.CancelAfter(RoundLength);
            foreach (var question in questions(round).ToArray())
                await socket.SendToAsync(question, SocketFlags.None, group, cancellationToken);

            try
            {
                while (packets < MaxPackets)
                {
                    SocketReceiveFromResult received;
                    try
                    {
                        received = await socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), roundEnd.Token);
                    }
                    catch (SocketException ex) when (ex.SocketErrorCode is SocketError.MessageSize or SocketError.ConnectionReset)
                    {
                        // One oversized packet or one refused question must not end the discovery.
                        continue;
                    }

                    var source = ((IPEndPoint)received.RemoteEndPoint).Address;
                    if (!hosts.Contains(source))
                        continue;
                    var fromSource = packetsBySource[source] = packetsBySource.GetValueOrDefault(source) + 1;
                    if (fromSource > MaxPacketsPerSource)
                        continue;
                    packets++;
                    onAnswer(source, buffer.AsMemory(0, received.ReceivedBytes));
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The round is over.
            }
        }
    }
}
