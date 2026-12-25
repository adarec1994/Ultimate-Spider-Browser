using System.Threading.Tasks;
using Godot;

namespace SpiderBrowser.Online;

internal static class Router
{
    private const string Name = "Ultimate Spider-Browser";
    private const int Lease = 4 * 60 * 60;
    private static Task s_work = Task.CompletedTask;

    public static void Open(int port) => After(upnp =>
    {
        if (upnp.AddPortMapping(port, port, Name, "UDP", Lease) != (int)Upnp.UpnpResult.Success) upnp.AddPortMapping(port, port, Name, "UDP");
    });

    public static void Close(int port) => After(upnp => upnp.DeletePortMapping(port, "UDP"));

    private static void After(System.Action<Upnp> work) => s_work = s_work.ContinueWith(_ =>
    {
        using var upnp = new Upnp();
        if (upnp.Discover() == (int)Upnp.UpnpResult.Success && upnp.GetGateway()?.IsValidGateway() == true) work(upnp);
    }, TaskScheduler.Default);
}
