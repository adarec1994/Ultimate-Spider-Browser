using Godot;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;

public partial class MaximumGraphics : RefCounted
{
    public void Configure(Window window, SubViewport view, CityWorld city)
    {
        var options = new GraphicsOptions(window, true);
        options.Prepare(city);
        options.Watch(view, city);
    }
}
