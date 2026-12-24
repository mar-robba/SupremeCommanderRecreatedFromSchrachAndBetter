using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Rts.Gpu;

namespace Rts.Gpu.Tests;

/// <summary>The choice of the card, with invented cards, and what a machine that lacks something is told.</summary>
public class AdapterTests
{
    static GpuAdapterInfo Card(int index, GpuKind kind, params string[] missing) => new(index, "card " + index, kind, "1.3.0", "driver", missing);

    static string Refusal(IReadOnlyList<GpuAdapterInfo> cards, int? wanted = null, GpuKind? kind = null) =>
        Assert.Throws<GpuUnavailableException>(() => GpuAdapter.Choose(cards, wanted, kind)).Message;

    [Fact]
    public void TheStrongestUsableCardIsChosen()
    {
        GpuAdapterInfo[] cards = [Card(0, GpuKind.Cpu), Card(1, GpuKind.Integrated), Card(2, GpuKind.Discrete), Card(3, GpuKind.Discrete, "Vulkan 1.3")];
        Assert.Equal(2, GpuAdapter.Choose(cards, null, null));
        Assert.Equal(1, GpuAdapter.Choose(cards[..2], null, null));
        Assert.Equal(0, GpuAdapter.Choose(cards, null, GpuKind.Cpu));
        Assert.Equal(1, GpuAdapter.Choose(cards, 1, null));
    }

    [Fact]
    public void ARefusalNamesTheCardAndWhatIsMissing()
    {
        GpuAdapterInfo[] cards = [Card(0, GpuKind.Integrated, "Vulkan 1.3"), Card(1, GpuKind.Discrete, "dynamic rendering", "a graphics queue")];
        Assert.Contains("card 1 (Vulkan 1.3.0, driver driver) lacks: dynamic rendering, a graphics queue", Refusal(cards, wanted: 1));
        Assert.Contains("card 0", Refusal(cards));
        Assert.Contains("dynamic rendering", Refusal(cards));
        Assert.Contains("no graphics card number 5", Refusal(cards, wanted: 5));
        Assert.Contains("lacks: Vulkan 1.3", Refusal(cards, kind: GpuKind.Integrated));
        Assert.Equal("mesa-vulkan-drivers", PackageIn(Refusal(cards, kind: GpuKind.Cpu)));
        Assert.Contains("No graphics card answers", Refusal([]));
    }

    [Fact]
    public void TheCardsOfThisMachineAreListed() => Assert.Contains(GpuDevice.ListAdapters(), c => c.Kind == GpuKind.Cpu && c.Missing.Count == 0);

    [Fact]
    public void EveryFeatureThatIsEnabledIsAskedOfTheCard()
    {
        GpuAdapter.Required(out var core, out var f12, out var f13);
        Assert.Empty(GpuAdapter.Lacking(core, f12, f13));
        FieldInfo[] inCore = On(core), in12 = On(f12), in13 = On(f13);
        Assert.True(inCore.Length >= 2 && in12.Length >= 7 && in13.Length >= 2, $"{inCore.Length}, {in12.Length} and {in13.Length} features seen");
        foreach (FieldInfo feature in inCore) Assert.True(GpuAdapter.Lacking(Without(core, feature), f12, f13).Count == 1, feature.Name + " is enabled, a card without it is accepted");
        foreach (FieldInfo feature in in12) Assert.True(GpuAdapter.Lacking(core, Without(f12, feature), f13).Count == 1, feature.Name + " is enabled, a card without it is accepted");
        foreach (FieldInfo feature in in13) Assert.True(GpuAdapter.Lacking(core, f12, Without(f13, feature)).Count == 1, feature.Name + " is enabled, a card without it is accepted");

        static FieldInfo[] On<T>(T features) where T : struct =>
            typeof(T).GetFields().Where(f => f.FieldType.Name == "VkBool32" && !f.GetValue(features)!.Equals(Activator.CreateInstance(f.FieldType))).ToArray();

        static T Without<T>(T features, FieldInfo feature) where T : struct
        {
            object changed = features;
            feature.SetValue(changed, Activator.CreateInstance(feature.FieldType));
            return (T)changed;
        }
    }

    /// <summary>The package a red line of the gate names: found with the pattern of tools/test/check.py itself.</summary>
    static string PackageIn(string message)
    {
        string gate = File.ReadAllText(Path.Combine(CpuDevice.Root, "tools", "test", "check.py"));
        Match pattern = Regex.Match(gate, "findall\\(r\"(is missing: install [^\"]+)\"");
        Assert.True(pattern.Success, "check.py has no pattern for the missing package any more");
        return Regex.Match(message, pattern.Groups[1].Value).Groups[1].Value;
    }

    [Fact]
    public void WithoutTheLoaderItsPackageIsNamed() => Assert.Equal("libvulkan1", PackageIn(GpuInstance.LoaderMissing));

    // The loader reads the process' own environment, which .NET's SetEnvironmentVariable does not reach.
    [DllImport("libc")]
    static extern int setenv([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int overwrite);

    [DllImport("libc")]
    static extern int unsetenv([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [Theory]
    [InlineData("VK_DRIVER_FILES", "mesa-vulkan-drivers")]
    [InlineData("VK_LAYER_PATH", "vulkan-validationlayers")]
    public void WithoutADriverOrTheLayerThePackageIsNamed(string variable, string package)
    {
        string? before = Environment.GetEnvironmentVariable(variable);
        Assert.Equal(0, setenv(variable, "/nonexistent", 1));
        try
        {
            var refusal = Assert.ThrowsAny<GpuException>(() => new GpuDevice(new GpuOptions { Kind = GpuKind.Cpu, Validation = GpuValidation.Required }));
            Assert.Equal(package, PackageIn(refusal.Message));
        }
        finally
        {
            if (before != null) setenv(variable, before, 1);
            else unsetenv(variable);
        }
    }
}
