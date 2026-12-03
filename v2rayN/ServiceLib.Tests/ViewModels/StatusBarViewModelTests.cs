using ReactiveUI.Builder;
using ServiceLib.Tests.CoreConfig;
using ServiceLib.ViewModels;

namespace ServiceLib.Tests.ViewModels;

[NotInParallel]
public class StatusBarViewModelTests
{
    static StatusBarViewModelTests()
    {
        RxAppBuilder.CreateReactiveUIBuilder().WithCoreServices().BuildApp();
    }

    [Test]
    public async Task GetRoutingDisplayName_StripsVersionPrefixAndHandlesEdgeCases()
    {
        await StatusBarViewModel.GetRoutingDisplayName("V4-Российские сайты напрямую")
            .Should().BeEqualTo("Российские сайты напрямую");
        await StatusBarViewModel.GetRoutingDisplayName("V12-Global")
            .Should().BeEqualTo("Global");
        await StatusBarViewModel.GetRoutingDisplayName("Custom route")
            .Should().BeEqualTo("Custom route");
        await StatusBarViewModel.GetRoutingDisplayName(string.Empty)
            .Should().BeEqualTo(string.Empty);
        await StatusBarViewModel.GetRoutingDisplayName(null)
            .Should().BeEqualTo(string.Empty);
    }

    [Test]
    public async Task UpdateStatistics_PopulatesSpeedFieldsAndPublishesSample()
    {
        var config = CoreConfigTestFactory.CreateConfig();
        config.GuiItem.DisplayRealTimeSpeed = false;
        CoreConfigTestFactory.BindAppManagerConfig(config);

        var vm = new StatusBarViewModel(runInit: false);
        ServerSpeedItem? receivedSample = null;
        using var sub = vm.SpeedSampleReceived.AsObservable().Subscribe(new ActionObserver(sample => receivedSample = sample));

        var sample = new ServerSpeedItem
        {
            ProxyUp = 2048,
            ProxyDown = 1048576,
            DirectUp = 512,
            DirectDown = 4096,
        };

        await vm.UpdateStatistics(sample);

        await vm.ProxyUpBps.Should().BeEqualTo(2048);
        await vm.ProxyDownBps.Should().BeEqualTo(1048576);
        await vm.DirectUpBps.Should().BeEqualTo(512);
        await vm.DirectDownBps.Should().BeEqualTo(4096);
        await vm.ProxyUpDisplay.Should().BeEqualTo($"{Utils.HumanFy(2048)}/s");
        await vm.ProxyDownDisplay.Should().BeEqualTo($"{Utils.HumanFy(1048576)}/s");
        await vm.DirectUpDisplay.Should().BeEqualTo($"{Utils.HumanFy(512)}/s");
        await vm.DirectDownDisplay.Should().BeEqualTo($"{Utils.HumanFy(4096)}/s");
        await receivedSample.Should().NotBeNull();
        await receivedSample!.ProxyDown.Should().BeEqualTo(1048576);
        await vm.SpeedProxyDisplay.Should().BeNull();

        config.GuiItem.DisplayRealTimeSpeed = true;
        await vm.UpdateStatistics(sample);
        await vm.SpeedProxyDisplay.IsNotEmpty().Should().BeTrue();
    }

    [Test]
    public async Task InitialState_HasNoActiveServerAndStartsDisconnected()
    {
        var config = CoreConfigTestFactory.CreateConfig();
        config.SystemProxyItem.SysProxyType = ESysProxyType.ForcedClear;
        config.TunModeItem.EnableTun = false;
        CoreConfigTestFactory.BindAppManagerConfig(config);

        var vm = new StatusBarViewModel(runInit: false);

        await vm.BlConnected.Should().BeFalse();
        await vm.HasActiveServer.Should().BeFalse();
        await vm.ProxyUpDisplay.Should().BeEqualTo($"{Utils.HumanFy(0)}/s");
        await vm.ProxyDownDisplay.Should().BeEqualTo($"{Utils.HumanFy(0)}/s");
    }

    [Test]
    public async Task UpdateStatistics_RecordsRollingSpeedHistoryCappedAtSixty()
    {
        var config = CoreConfigTestFactory.CreateConfig();
        CoreConfigTestFactory.BindAppManagerConfig(config);

        var vm = new StatusBarViewModel(runInit: false);

        for (var i = 1; i <= 65; i++)
        {
            await vm.UpdateStatistics(new ServerSpeedItem
            {
                ProxyDown = i * 10,
                ProxyUp = i,
            });
        }

        var history = vm.GetSpeedHistory();
        await history.Count.Should().BeEqualTo(60);
        await history[0].DownKbps.Should().BeEqualTo(60);
        await history[0].UpKbps.Should().BeEqualTo(6);
        await history[^1].DownKbps.Should().BeEqualTo(650);
        await history[^1].UpKbps.Should().BeEqualTo(65);
    }

    private sealed class ActionObserver(Action<ServerSpeedItem> onNext) : IObserver<ServerSpeedItem>
    {
        public void OnCompleted() { }
        public void OnError(Exception error) { }
        public void OnNext(ServerSpeedItem value) => onNext(value);
    }
}
