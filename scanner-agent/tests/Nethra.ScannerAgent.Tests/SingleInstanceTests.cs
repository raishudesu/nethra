namespace Nethra.ScannerAgent.Tests;

public sealed class SingleInstanceTests
{
    [Fact]
    public void Only_one_agent_per_api_runs_at_a_time()
    {
        var api = $"http://{Guid.NewGuid():N}.test:5080";

        using (var first = SingleInstance.TryAcquire(api))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryAcquire(api + "/"));
            using var otherApi = SingleInstance.TryAcquire(api + "1");
            Assert.NotNull(otherApi);
        }

        using var afterExit = SingleInstance.TryAcquire(api);
        Assert.NotNull(afterExit);
    }
}
