using LolOptimizer.Core.Cleaning;
using LolOptimizer.Core.Logging;
using Xunit;

namespace LolOptimizer.Tests;

public sealed class FakeLog : IOperationLog
{
    public List<OperationEntry> Entries { get; } = new();
    public void Write(OperationEntry e) => Entries.Add(e);
    public void WriteDetail(string name, IEnumerable<string> lines) { }
    public IReadOnlyList<OperationEntry> ReadRecent(int max) => Entries;
}

public sealed class FakeBin : IRecycleBin
{
    public bool Emptied;
    public (long Bytes, long Items) Query() => (1000, 3);
    public bool Empty() { Emptied = true; return true; }
}

public sealed class TempRoot : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lolopt-test-" + Guid.NewGuid().ToString("N"));
    public TempRoot() => Directory.CreateDirectory(Path);
    public string Make(string rel, int size = 100, int ageDays = 5)
    {
        var full = System.IO.Path.Combine(Path, rel);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, new byte[size]);
        File.SetLastWriteTimeUtc(full, DateTime.UtcNow.AddDays(-ageDays));
        return full;
    }
    public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
}

public class CleaningTests
{
    private static (CleaningEngine engine, CleanCategory cat, FakeBin bin) Setup(TempRoot r, CleanTarget? target = null)
    {
        var t = target ?? new CleanTarget(r.Path, MinAgeDays: 1);
        var cat = new CleanCategory("t", "Test", "", true, new[] { t });
        var bin = new FakeBin();
        return (new CleaningEngine(new FakeLog(), new PathGuard(new[] { t.Root }), bin), cat, bin);
    }

    [Fact]
    public async Task Scan_SumsSizes_AndDoesNotDelete()
    {
        using var r = new TempRoot();
        var a = r.Make("a.tmp", 100); var b = r.Make("sub/b.tmp", 250);
        var (engine, cat, _) = Setup(r);
        var scan = await engine.ScanAsync(new[] { cat });
        Assert.Equal(350, scan.TotalBytes);
        Assert.True(File.Exists(a) && File.Exists(b));
    }

    [Fact]
    public async Task Scan_IgnoresRecentFiles()
    {
        using var r = new TempRoot();
        r.Make("old.tmp", 100, ageDays: 5); r.Make("new.tmp", 100, ageDays: 0);
        var (engine, cat, _) = Setup(r);
        var scan = await engine.ScanAsync(new[] { cat });
        Assert.Single(scan.Categories[0].Files);
    }

    [Fact]
    public async Task Scan_RespectsExtensionFilter()
    {
        using var r = new TempRoot();
        r.Make("a.log"); r.Make("b.txt");
        var (engine, cat, _) = Setup(r, new CleanTarget(r.Path, 1, true, new[] { ".log" }));
        var scan = await engine.ScanAsync(new[] { cat });
        Assert.Single(scan.Categories[0].Files);
    }

    [Fact]
    public async Task DryRun_DeletesNothing_ButReportsSpace()
    {
        using var r = new TempRoot();
        var a = r.Make("a.tmp", 100);
        var (engine, cat, _) = Setup(r);
        var scan = await engine.ScanAsync(new[] { cat });
        var report = await engine.CleanAsync(scan, new[] { "t" }, dryRun: true);
        Assert.True(File.Exists(a));
        Assert.Equal(100, report.BytesFreed);
    }

    [Fact]
    public async Task Clean_DeletesFiles_AndEmptySubfolders_ButKeepsRoot()
    {
        using var r = new TempRoot();
        var a = r.Make("sub/deep/a.tmp", 100);
        var (engine, cat, _) = Setup(r);
        var scan = await engine.ScanAsync(new[] { cat });
        var report = await engine.CleanAsync(scan, new[] { "t" }, dryRun: false);
        Assert.False(File.Exists(a));
        Assert.False(Directory.Exists(Path.Combine(r.Path, "sub")));
        Assert.True(Directory.Exists(r.Path));
        Assert.Equal(1, report.FilesDeleted);
    }

    [Theory]
    [InlineData("Documents/tesis.docx")]
    [InlineData("Downloads/instalador.exe")]
    [InlineData("Replays/partida.rofl")]
    [InlineData("Config/game.cfg")]
    [InlineData("Vanguard/vgc.log")]
    [InlineData("settings.ini")]
    [InlineData("partida.rofl")]
    public async Task ProtectedFiles_AreNeverScannedNorDeleted(string rel)
    {
        using var r = new TempRoot();
        var f = r.Make(rel);
        var (engine, cat, _) = Setup(r);
        var scan = await engine.ScanAsync(new[] { cat });
        Assert.Empty(scan.Categories[0].Files);
        await engine.CleanAsync(scan, new[] { "t" }, dryRun: false);
        Assert.True(File.Exists(f));
    }

    [Fact]
    public async Task Clean_RevalidatesWithGuard_FileOutsideRootIsSkipped()
    {
        using var root = new TempRoot(); using var other = new TempRoot();
        var outside = other.Make("victim.tmp");
        var (engine, cat, _) = Setup(root);
        var scan = await engine.ScanAsync(new[] { cat });
        scan.Categories[0].Files.Add(new FileEntry(outside, 100, root.Path)); // entrada manipulada
        var report = await engine.CleanAsync(scan, new[] { "t" }, dryRun: false);
        Assert.True(File.Exists(outside));
        Assert.Equal(1, report.FilesSkipped);
    }

    [Fact]
    public async Task Clean_OnlyAffectsSelectedCategories()
    {
        using var r1 = new TempRoot(); using var r2 = new TempRoot();
        var f1 = r1.Make("a.tmp"); var f2 = r2.Make("b.tmp");
        var c1 = new CleanCategory("c1", "1", "", true, new[] { new CleanTarget(r1.Path) });
        var c2 = new CleanCategory("c2", "2", "", true, new[] { new CleanTarget(r2.Path) });
        var engine = new CleaningEngine(new FakeLog(), new PathGuard(new[] { r1.Path, r2.Path }), new FakeBin());
        var scan = await engine.ScanAsync(new[] { c1, c2 });
        await engine.CleanAsync(scan, new[] { "c1" }, dryRun: false);
        Assert.False(File.Exists(f1)); Assert.True(File.Exists(f2));
    }

    [Fact]
    public async Task RecycleBin_OnlyEmptiedWhenNotDryRun()
    {
        var cat = new CleanCategory("recycle-bin", "Papelera", "", false, Array.Empty<CleanTarget>(), IsRecycleBin: true);
        var bin = new FakeBin();
        var engine = new CleaningEngine(new FakeLog(), new PathGuard(Array.Empty<string>()), bin);
        var scan = await engine.ScanAsync(new[] { cat });
        Assert.Equal(1000, scan.TotalBytes);
        await engine.CleanAsync(scan, new[] { "recycle-bin" }, dryRun: true);
        Assert.False(bin.Emptied);
        await engine.CleanAsync(scan, new[] { "recycle-bin" }, dryRun: false);
        Assert.True(bin.Emptied);
    }
}

public class PathGuardTests
{
    [Fact]
    public void RejectsRoot_NotInWhitelist()
    {
        using var r = new TempRoot();
        var f = r.Make("a.tmp");
        Assert.False(new PathGuard(new[] { "/otra/raiz" }).IsDeletable(f, r.Path));
    }

    [Fact]
    public void RejectsPathTraversal()
    {
        using var r = new TempRoot();
        var guard = new PathGuard(new[] { r.Path });
        var sneaky = Path.Combine(r.Path, "..", "fuera.tmp");
        Assert.False(guard.IsDeletable(sneaky, r.Path));
    }

    [Fact]
    public void RejectsRootItself_AndSiblingWithSamePrefix()
    {
        using var r = new TempRoot();
        var guard = new PathGuard(new[] { r.Path });
        Assert.False(guard.IsDeletable(r.Path, r.Path));
        Assert.False(guard.IsDeletable(r.Path + "-hermano/a.tmp", r.Path));
    }

    [Fact]
    public void RejectsRoot_InsideBlockedFolder()
    {
        using var r = new TempRoot();
        var f = r.Make("a.tmp");
        var guard = new PathGuard(new[] { r.Path }, extraBlockedRoots: new[] { Path.GetDirectoryName(r.Path)! });
        Assert.False(guard.IsDeletable(f, r.Path));
    }
}
