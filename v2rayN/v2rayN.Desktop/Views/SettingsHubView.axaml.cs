using v2rayN.Desktop.ViewModels;

namespace v2rayN.Desktop.Views;

public partial class SettingsHubView : ReactiveUserControl<MainWindowViewModel>
{
    private MultipleDisposable? _themeBindings;
    private ThemeSettingViewModel? _themeVm;

    public event Action? CheckUpdateRequested;
    public event Action? BackupAndRestoreRequested;
    public event Action? UwpLoopbackRequested;

    public SettingsHubView()
    {
        InitializeComponent();

        cmbCurrentTheme.ItemsSource = Utils.GetEnumNames<ETheme>();
        cmbCurrentFontSize.ItemsSource = Enumerable.Range(Global.MinFontSize, Global.MinFontSizeCount).ToList();
        cmbCurrentLanguage.ItemsSource = Global.LanguageOptions;

        btnBackupAndRestore.Click += (_, _) => BackupAndRestoreRequested?.Invoke();
        btnCheckUpdate.Click += (_, _) => CheckUpdateRequested?.Invoke();
        btnSettingsSetUWP.Click += (_, _) => UwpLoopbackRequested?.Invoke();

        PopulateCoreWebsites();

        this.WhenActivated(disposables =>
        {
            BindThemeViewModel();
            disposables.Add(new ThemeCleanup(() =>
            {
                _themeBindings?.Dispose();
                _themeBindings = null;
            }));
        });
    }

    private sealed class ThemeCleanup(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }

    public void AttachThemeViewModel(ThemeSettingViewModel themeVm)
    {
        _themeVm = themeVm;
        BindThemeViewModel();
    }

    private void BindThemeViewModel()
    {
        if (_themeVm is null)
        {
            return;
        }

        _themeBindings?.Dispose();
        var d = new MultipleDisposable();
        _themeBindings = d;

        cmbCurrentTheme.SelectedValue = _themeVm.CurrentTheme;
        cmbCurrentFontSize.SelectedValue = _themeVm.CurrentFontSize;
        cmbCurrentLanguage.SelectedValue = _themeVm.CurrentLanguage;

        _themeVm.WhenAnyValue(x => x.CurrentTheme)
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(val => cmbCurrentTheme.SelectedValue = val)
            .DisposeWith(d);

        _themeVm.WhenAnyValue(x => x.CurrentFontSize)
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(val => cmbCurrentFontSize.SelectedValue = val)
            .DisposeWith(d);

        _themeVm.WhenAnyValue(x => x.CurrentLanguage)
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(val => cmbCurrentLanguage.SelectedValue = val)
            .DisposeWith(d);

        cmbCurrentTheme.GetObservable(ComboBox.SelectedValueProperty)
            .Subscribe(val =>
            {
                if (_themeVm != null && val is string s && _themeVm.CurrentTheme != s)
                {
                    _themeVm.CurrentTheme = s;
                }
            })
            .DisposeWith(d);

        cmbCurrentFontSize.GetObservable(ComboBox.SelectedValueProperty)
            .Subscribe(val =>
            {
                if (_themeVm != null && val is int sz && _themeVm.CurrentFontSize != sz)
                {
                    _themeVm.CurrentFontSize = sz;
                }
            })
            .DisposeWith(d);

        cmbCurrentLanguage.GetObservable(ComboBox.SelectedValueProperty)
            .Subscribe(val =>
            {
                if (_themeVm != null && val is string lang && _themeVm.CurrentLanguage != lang)
                {
                    _themeVm.CurrentLanguage = lang;
                }
            })
            .DisposeWith(d);
    }

    private void PopulateCoreWebsites()
    {
        var coreInfo = CoreInfoManager.Instance.GetCoreInfo();
        foreach (var it in coreInfo
            .Where(t => t.CoreType is not ECoreType.v2fly
                        and not ECoreType.hysteria))
        {
            var url = it.Url?.Replace(@"/releases", "");
            var btn = new Button
            {
                Margin = new Thickness(0, 0, 8, 8),
                Tag = url,
                Content = string.Format(ResUI.menuWebsiteItem, it.CoreType.ToString().Replace("_", " ")).UpperFirstChar(),
            };
            btn.Classes.Add("QuickAction");
            btn.Click += (_, _) => ProcUtils.ProcessStart(btn.Tag?.ToString());
            pnlCoreWebsites.Children.Add(btn);
        }
    }
}
