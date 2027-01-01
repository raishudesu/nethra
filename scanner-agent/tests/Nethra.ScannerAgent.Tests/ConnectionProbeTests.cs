using System.Net;
using System.Net.Sockets;

namespace Nethra.ScannerAgent.Tests;

public sealed class ConnectionProbeTests
{
    [Fact]
    public async Task Asks_for_recursion_and_takes_only_the_answer_to_its_own_question()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var answer = ConnectionProbe.AskDnsAsync([(IPEndPoint)server.Client.LocalEndPoint!], CancellationToken.None);
        var question = await server.ReceiveAsync();
        Assert.Equal(1, question.Buffer[2]);

        var old = Answer(question.Buffer, code: 2);
        old[0] ^= 0xFF;
        await server.SendAsync(old, question.RemoteEndPoint);
        await server.SendAsync(new byte[3], question.RemoteEndPoint);
        await server.SendAsync(Answer(question.Buffer, code: 0), question.RemoteEndPoint);
        Assert.NotNull(await answer);
    }

    [Fact]
    public async Task A_server_failure_is_no_answer_and_the_next_server_is_asked()
    {
        using var broken = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var working = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var both = ConnectionProbe.AskDnsAsync([(IPEndPoint)broken.Client.LocalEndPoint!, (IPEndPoint)working.Client.LocalEndPoint!], CancellationToken.None);
        await ReplyAsync(broken, 2);
        await ReplyAsync(working, 0);
        Assert.NotNull(await both);

        var one = ConnectionProbe.AskDnsAsync([(IPEndPoint)broken.Client.LocalEndPoint!], CancellationToken.None);
        await ReplyAsync(broken, 2);
        Assert.Null(await one);
        Assert.Null(await ConnectionProbe.AskDnsAsync([], CancellationToken.None));
    }

    [Fact]
    public async Task Silence_is_no_answer()
    {
        using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        Assert.Null(await ConnectionProbe.AskDnsAsync([(IPEndPoint)silent.Client.LocalEndPoint!], CancellationToken.None));
    }

    private static async Task ReplyAsync(UdpClient server, byte code)
    {
        var question = await server.ReceiveAsync();
        await server.SendAsync(Answer(question.Buffer, code), question.RemoteEndPoint);
    }

    private static byte[] Answer(byte[] question, byte code)
    {
        byte[] answer = [.. question];
        answer[2] |= 0x80;
        answer[3] = code;
        answer[7] = (byte)(code == 0 ? 1 : 0);
        return answer;
    }
}
