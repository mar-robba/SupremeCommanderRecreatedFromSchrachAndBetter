using Rts.Gpu;

namespace Rts.Gpu.Tests;

/// <summary>The choice of the card, with invented cards.</summary>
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
        Assert.Contains("mesa-vulkan-drivers", Refusal(cards, kind: GpuKind.Cpu));
        Assert.Contains("No graphics card answers", Refusal([]));
    }

    [Fact]
    public void TheCardsOfThisMachineAreListed() => Assert.Contains(GpuDevice.ListAdapters(), c => c.Kind == GpuKind.Cpu && c.Missing.Count == 0);
}
