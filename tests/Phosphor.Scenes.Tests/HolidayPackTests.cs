using System.Reflection;
using Phosphor.Core;

namespace Phosphor.Scenes.Tests;

// Run against the compiled packs with -p:HolidayPackDir=<absolute path to scenes>.
public class HolidayPackTests
{
    [Theory]
    [InlineData("SnowGlobe")]
    [InlineData("WinterRail")]
    [InlineData("CandleArch")]
    [InlineData("RoofFlight")]
    [InlineData("MidnightBloom")]
    [InlineData("IceRink")]
    [InlineData("BellTower")]
    [InlineData("GiftWorks")]
    [InlineData("TinselTree")]
    [InlineData("FrostLace")]
    [InlineData("BaubleWaltz")]
    [InlineData("YuleHearth")]
    public void PackMeetsContractAndMovesInSilence(string pack)
    {
        var create = LoadPack(pack);
        SceneContract.VerifyAll(create, pack.ToLowerInvariant());
        var scene = SceneContract.Make(create, 160, 45, 42);
        SceneContract.Run(scene, 60);
        var first = SceneContract.Snap(scene, 160, 45);
        SceneContract.Run(scene, 105);
        var second = SceneContract.Snap(scene, 160, 45);
        Assert.False(first.Cells.SequenceEqual(second.Cells), $"{pack} is static without audio");
    }

    [Theory]
    [InlineData("TinselTree")]
    [InlineData("MidnightBloom")]
    public void BeatChangesLights(string pack)
    {
        var create = LoadPack(pack);
        var quiet = SceneContract.Make(create, 160, 45, 42);
        var loud = SceneContract.Make(create, 160, 45, 42);
        SceneContract.Run(quiet, 165);
        SceneContract.Run(loud, 164);
        Assert.IsAssignableFrom<IAudioReactive>(loud).OnAudio(AudioFrame.Silent with
            { Active = true, Beat = true, BeatPulse = 1 });
        SceneContract.Run(loud, 1);
        Assert.False(SceneContract.Snap(quiet, 160, 45).Cells.SequenceEqual(SceneContract.Snap(loud, 160, 45).Cells));
    }

    [Fact]
    public void BellTowerReadsLocalTime()
    {
        var tower = SceneContract.Make(LoadPack("BellTower"), 160, 45, 42);
        var clock = Assert.IsAssignableFrom<IDataScene>(tower);
        Assert.Contains("clock", clock.DataKeys);
        clock.OnData("clock", new ClockSnapshot(new DateTime(2026, 12, 31, 18, 30, 0)));
        var evening = SceneContract.Snap(tower, 160, 45);
        clock.OnData("clock", new ClockSnapshot(new DateTime(2027, 1, 1)));
        Assert.False(evening.Cells.SequenceEqual(SceneContract.Snap(tower, 160, 45).Cells));
    }

    private static Func<IScene> LoadPack(string pack)
    {
        string directory = typeof(HolidayPackTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "HolidayPackDir").Value!;
        string path = Path.Combine(directory, $"Phosphor.{pack}.Scene.dll");
        var assembly = Assembly.LoadFrom(path);
        Assert.Contains(assembly.GetCustomAttributes<AssemblyMetadataAttribute>(),
            attribute => attribute.Key == "Phosphor.SceneApi" && attribute.Value == "1");
        var type = Assert.Single(assembly.GetExportedTypes().Where(t => !t.IsAbstract && typeof(IScene).IsAssignableFrom(t)));
        return () => (IScene)Activator.CreateInstance(type)!;
    }
}
