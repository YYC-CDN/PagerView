// Produced by MrBungle
// 2026-12-10

using Microsoft.NET.HostModel;
// args: <host exe to patch in place> <PE with win32 resources>
Console.WriteLine("supported: " + ResourceUpdater.IsSupportedOS());
using (var u = new ResourceUpdater(args[0]))
{
    u.AddResourcesFromPEImage(args[1]);
    u.Update();
}
Console.WriteLine("ok");
