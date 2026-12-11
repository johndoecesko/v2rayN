namespace v2rayN.Desktop.Views;

public partial class DashboardView : ReactiveUserControl<MainWindowViewModel>
{
    public event Action? NavigateToServersRequested;

    public event Action? NavigateToLogsRequested;

    public DashboardView()
    {
        InitializeComponent();

        if (Utils.IsNonWindows() && cmbSystemProxy.Items.IsReadOnly == false)
        {
            cmbSystemProxy.Items.RemoveAt(cmbSystemProxy.Items.Count - 1);
            btnQuickScan.IsVisible = false;
        }

        btnChooseServer.Click += (_, _) => NavigateToServersRequested?.Invoke();
        btnFaultOtherServer.Click += (_, _) => NavigateToServersRequested?.Invoke();
        btnFaultLogs.Click += (_, _) => NavigateToLogsRequested?.Invoke();

        this.WhenActivated(disposables =>
        {
            if (ViewModel is null)
            {
                return;
            }

            speedGraph.SetSamples(ViewModel.StatusBarViewModel.GetSpeedHistory());

            this.WhenAnyValue(v => v.ViewModel!.StatusBarViewModel.BlConnected)
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(UpdateConnectionVisuals)
                .DisposeWith(disposables);

            ViewModel.StatusBarViewModel.SpeedSampleReceived
                .AsObservable()
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(sample => speedGraph.PushSample(sample.ProxyDown, sample.ProxyUp))
                .DisposeWith(disposables);
        });
    }

    private void UpdateConnectionVisuals(bool connected)
    {
        glowRing.Classes.Set("Connected", connected);
        btnPower.Classes.Set("Connected", connected);
        badgeConnection.Classes.Set("Connected", connected);
        pnlSignalBars.Classes.Set("SignalActive", connected);
        dotConnected.IsVisible = connected;
        dotDisconnected.IsVisible = !connected;
        txtPowerAction.Text = connected ? ResUI.DashDisconnect : ResUI.DashConnect;
    }
}
