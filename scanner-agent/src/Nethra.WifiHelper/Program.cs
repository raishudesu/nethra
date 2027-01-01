using System.Security.Principal;

namespace Nethra.WifiHelper;

internal static class Program
{
    private const string Title = "Nethra Wi-Fi password helper";
    private static readonly string PairingFile = Path.Combine(AppContext.BaseDirectory, "pairing.bin");

    /// <summary>"pair URL" reads a pairing code from the standard input, for the installer. Without arguments the helper runs.</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        using var identity = WindowsIdentity.GetCurrent();
        // The helper needs no such rights, so they would only make a mistake in it worse.
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            return Fail("The helper does not run with administrator rights.");
        return args switch
        {
            [] => Run(),
            ["pair", var url] => PairAsync(url).GetAwaiter().GetResult(),
            _ => Fail("Unknown arguments."),
        };
    }

    private static async Task<int> PairAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var api) || !Pairing.IsAllowed(api))
            return Fail("The address must be https, or http on this PC.");
        try
        {
            using var http = NethraApi.CreateClient(api);
            if (await new NethraApi(http).PairAsync((Console.ReadLine() ?? "").Trim()) is not { } key)
                return Fail("The pairing code is wrong, used or expired. Get a new one in the settings of Nethra.");
            new Pairing(api, key).Save(PairingFile);
            return 0;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return Fail($"Nethra does not answer at {api}.");
        }
    }

    private static int Run()
    {
        using var mutex = new Mutex(false, @"Local\NethraWifiHelper", out var isFirst);
        // Without a pairing there is nothing to do. Quiet, because Windows starts this at every sign-in.
        if (!isFirst || Pairing.Load(PairingFile) is not { } pairing)
            return 0;

        using var stop = new CancellationTokenSource();
        using var menu = new ContextMenuStrip();
        using var icon = new NotifyIcon { Icon = SystemIcons.Shield, Text = Title, Visible = true, ContextMenuStrip = menu };
        menu.Items.Add("Stop until the next sign-in", null, (_, _) => stop.Cancel());

        // Windows Forms wants all calls on its own thread.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var window = SynchronizationContext.Current!;
        using var http = NethraApi.CreateClient(pairing.Api, pairing.Key);
        var handler = new RequestHandler(new SavedNetworks(), TimeProvider.System, name => window.Post(_ => icon.ShowBalloonTip(
            10_000, "Wi-Fi password shown in Nethra", $"Network: {name ?? "name not readable"}. If this was not you, turn the feature off in Nethra and change your Nethra password.",
            ToolTipIcon.Warning), null));
        var worker = new Worker(new NethraApi(http), handler, status => window.Post(_ => icon.Text = $"{Title}\n{status}", null));
        _ = Task.Run(async () =>
        {
            try
            {
                await worker.RunAsync(stop.Token);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                window.Post(_ => Application.ExitThread(), null);
            }
        });
        Application.Run();
        icon.Visible = false;
        return 0;
    }

    private static int Fail(string message)
    {
        // Goes to the installer. Started in another way, there is no console and nobody sees it.
        Console.WriteLine(message);
        return 1;
    }
}
