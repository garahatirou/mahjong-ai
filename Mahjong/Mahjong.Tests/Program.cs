if (args is ["--module-host", var hostPath])
{
    ModuleTests.Run(Path.GetFullPath(hostPath));
    return;
}
if (args is ["--fault-player", var behavior])
{
    FaultPlayer.Run(behavior);
    return;
}
if (args.FirstOrDefault() == "--scripts")
{
    ScriptTests.Run(args.ElementAtOrDefault(1), args.ElementAtOrDefault(2));
    return;
}
if (args is ["--embedded"])
{
    EmbeddedTests.Run();
    return;
}
#if !NETFRAMEWORK
if (args.FirstOrDefault() == "--android-settings")
{
    EmbeddedTests.RunAndroidSettings(args.ElementAtOrDefault(1));
    return;
}
if (args is ["--android-ai"])
{
    EmbeddedTests.CheckAiManagement();
    ModuleTests.CheckConnections();
    return;
}
if (args.FirstOrDefault() == "--android-replay")
{
    ReplayTests.CheckAndroidTimeline(args.ElementAtOrDefault(1));
    ReplayTests.Run();
    return;
}
if (args.FirstOrDefault() == "--android-archive")
{
    ArchiveTests.Run(args.ElementAtOrDefault(1)).GetAwaiter().GetResult();
    return;
}
if (args.FirstOrDefault() == "--android-display")
{
    DisplayTests.Run(args.ElementAtOrDefault(1));
    return;
}
if (args is ["--android-audio"])
{
    AudioTests.Run();
    return;
}
if (args is ["--android-strong"])
{
    EmbeddedTests.CheckStrong();
    return;
}
if (args is ["--android-fault"])
{
    EmbeddedTests.CheckFaults();
    return;
}
if (args.FirstOrDefault() == "--android-series")
{
    EmbeddedTests.CheckSeries(args.ElementAtOrDefault(1));
    return;
}
#endif
if (args.FirstOrDefault() is "--stress" or "--stress-rules" or "--stress-single")
{
    Environment.ExitCode = await StressTests.Run(args.Skip(1).ToArray(), args[0] != "--stress", args[0] == "--stress-single");
    return;
}

var wall = Tiles.Wall(new Random(123));
if (wall.Length != 136 || Tiles.Counts(wall).Any(n => n != 4) || wall.Count(c => c[0] == '0') != 3 ||
    !wall.SequenceEqual(Tiles.Wall(new Random(123)))) throw new Exception("wall");
foreach (var hand in new[] { "1m 2m 3m 1p 2p 3p 1s 2s 3s 1z 1z 1z 0p 5p", "1m 9m 1p 9p 1s 9s 1z 2z 3z 4z 5z 6z 7z 7z", "1m 1m 4m 4m 7p 7p 2s 2s 9s 9s 1z 1z 2z 2z" })
{
    var codes = hand.Split(' ');
    var counts = Tiles.Counts(codes);
    if (Tiles.Shanten(counts) != -1) throw new Exception(hand);
    counts[Tiles.Index(codes.Last())]--;
    if (Tiles.Shanten(counts) != 0 || !Tiles.Improvements(counts, 0).Contains(Tiles.Index(codes.Last()))) throw new Exception("wait");
}
Console.WriteLine("Wall and hand tests passed");
ScoringTests.Run();
CallTests.Run();
RiichiTests.Run();
DrawTests.Run();
OptionTests.Run();
WaremeTests.Run();
CombinedRuleTests.Run();
ReplayTests.Run();
ModuleTests.CheckConnections();
HumanTests.Run();
EmbeddedTests.Run();
ModuleTests.Run();
