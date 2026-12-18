using OpenVSRO.Certification;
using OpenVSRO.Certification.Data;

// CertificationServer.exe [path\to\Certification.xml] [--check]
//
// Without a path the configuration is looked up as Config\Certification.xml and Certification.xml
// next to the executable, then in the current directory. --check loads the configuration, the
// certification tables and the silk hash key, prints a summary and exits without listening.

const string LogName = "Program";

if (args.Any(a => a is "-h" or "--help" or "/?"))
{
    Console.WriteLine("usage: CertificationServer.exe [Certification.xml] [--check]");
    return 0;
}
bool check = args.Contains("--check");
string? pathArg = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
Log.BaseDirectory = AppContext.BaseDirectory;
Log.ConsoleEnabled = true;

if (CertificationConfig.Find(pathArg) is not { } path)
{
    Log.Fatal(LogName, "Config\\Certification.xml not found (pass the path as argument)");
    return 1;
}
CertificationConfig cfg;
try
{
    cfg = CertificationConfig.Load(path);
}
catch (ConfigException e)
{
    Log.Fatal(LogName, $"Failed to deserialize config {path}: {e.Message}");
    return 1;
}
Log.Info(LogName, "config: " + Path.GetFullPath(path));

if (check)
{
    using SqlDatabase db = new(cfg.CertificationConnectionString, cfg.CertificationOdbcDriver);
    Topology topo;
    try
    {
        topo = CertificationDb.LoadTopology(db, cfg.CertificationModule);
        foreach (string w in topo.FinishLoad())
            Log.Fatal("CertificationManager", w);
    }
    catch (Exception e) when (e is OdbcException or TopologyException)
    {
        Log.Fatal("CertificationManager", $"loading {db.Name} failed: {e.Message}");
        return 1;
    }
    Console.WriteLine($"ODBC driver: {db.Driver}");
    Console.WriteLine($"loaded {db.Name}: {topo.Summary}");
    ServerBody body = topo.CertBody!;
    ServerMachine machine = topo.CertMachine!;
    Console.WriteLine($"certification body #{body.Id} on {cfg.ListenIP ?? machine.PrivateIP}:{cfg.ListenPort ?? body.BindPort} " +
                      $"(machine {machine.Name})");
    Console.WriteLine($"security mode: {cfg.SecurityMode}");
    if (cfg.Billing is { } b)
    {
        string? key = new CertificationHost(cfg).LoadSilkKey(b);
        Console.WriteLine($"billing on {b.IP}:{b.Port}, account DB {ConnectionStrings.DatabaseName(b.ConnectionString)}, " +
                          $"silk hash key {(key != null ? $"loaded ({key.Length} characters)" : "missing")}");
    }
    return 0;
}

await using CertificationHost host = new(cfg);
try
{
    await host.StartAsync();
}
catch (HostStartException)
{
    return 1;
}

Log.Info(LogName, "Press ESC to exit...");
TaskCompletionSource exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    exit.TrySetResult();
};
_ = Task.Run(async () =>
{
    while (!exit.Task.IsCompleted)
    {
        try
        {
            if (!Console.IsInputRedirected && Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Escape)
                exit.TrySetResult();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        await Task.Delay(50);
    }
});
await exit.Task;
await host.StopAsync();
return 0;
