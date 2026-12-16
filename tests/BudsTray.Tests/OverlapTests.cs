using BudsTray.Core.Features;
using BudsTray.ViewModels;

namespace BudsTray.Tests;

/// <summary>Final-review fixes: overlapping commands must never send a write the user didn't ask for.</summary>
public class OverlapTests
{
    private static int Writes(FakeBuds buds, ushort id) =>
        buds.SentWith(0xF2).Count(f => ((f.Payload[2] << 8) | f.Payload[3]) == id);

    [Fact]
    public async Task EqChosenWhileAnotherCommandRuns_IsWrittenOnce()
    {
        var buds = FlyoutViewModelTests.AllSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        buds.Silence(SettingIds.LowLatency); // the Game mode write hangs until the command times out
        var vm = new FlyoutViewModel(c, a => a());
        vm.Refresh();

        // A bound dropdown hands every value pushed into it back as a selection: mimic that.
        var echoes = new List<Task>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is "" or null or nameof(FlyoutViewModel.EqSelected)) echoes.Add(vm.SetEqAsync(vm.EqSelected));
        };

        var slow = vm.ToggleTileAsync(vm.Tiles[0]);
        await vm.SetEqAsync(vm.EqChoices.Single(x => x.Name == "Treble boost")); // the user's pick
        await slow;
        await Task.WhenAll(echoes.ToArray());

        Assert.Equal(1, Writes(buds, SettingIds.EqPreset));
        Assert.Equal([0x06], buds.Configs[SettingIds.EqPreset]);
        Assert.Equal("Treble boost", vm.EqSelected?.Name);
    }

    [Fact]
    public async Task SameLevelCommittedTwice_IsWrittenOnce()
    {
        var buds = FlyoutViewModelTests.AllSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        var vm = new FlyoutViewModel(c, a => a());
        vm.Refresh();
        await Task.WhenAll(vm.CommitLevelAsync(12), vm.CommitLevelAsync(12)); // mouse-up, then lost capture
        Assert.Equal(1, Writes(buds, SettingIds.Noise));
    }

    [Fact]
    public async Task GestureEcho_WhileBusy_DoesNotWrite()
    {
        var buds = FlyoutViewModelTests.AllSettings();
        await using var c = await FlyoutViewModelTests.Connected(buds);
        buds.Silence(SettingIds.LowLatency);
        var vm = new FlyoutViewModel(c, a => a());
        vm.Refresh();
        var row = vm.GestureRows[0];
        var slow = vm.ToggleTileAsync(vm.Tiles[0]);
        await vm.SetGestureAsync(row, row.Choices.First(x => x != row.Selected));
        await vm.SetGestureAsync(row, row.Selected); // the dropdown echoing the value it is shown
        await slow;
        Assert.Equal(1, Writes(buds, SettingIds.Touch));
    }
}
