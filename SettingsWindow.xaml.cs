using System.Windows;
using System.Windows.Controls;
using OurDock.Models;
using OurDock.Services;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace OurDock;

public partial class SettingsWindow : Window
{
    private readonly DockConfig _config;
    private readonly Action _onConfigChanged;
    private bool _isInitializing = true;

    public SettingsWindow(DockConfig config, Action onConfigChanged)
    {
        InitializeComponent();
        _config = config;
        _onConfigChanged = onConfigChanged;

        LoadValues();
        _isInitializing = false;
    }

    private void LoadValues()
    {
        AutoHideCombo.SelectedIndex = (int)_config.AutoHideMode;
        PositionCombo.SelectedIndex = (int)_config.Position;
        MultiDisplayCombo.SelectedIndex = (int)_config.MultiDisplayMode;
        BackdropCombo.SelectedIndex = (int)_config.BackdropStyle;
        AnimationCombo.SelectedIndex = (int)_config.AnimationStyle;

        IconSizeSlider.Value = Math.Clamp(_config.IconSize, 20, 64);
        OpacitySlider.Value = Math.Clamp(_config.DockOpacity, 0.25, 1.0);
        BottomOffsetSlider.Value = Math.Clamp(_config.BottomOffset, 0, 28);
        ShowEndTaskCheckBox.IsChecked = _config.ShowEndTaskInMenu;
        ShowStartButtonCheckBox.IsChecked = _config.ShowStartButton;
        ShowTopBarCheckBox.IsChecked = _config.ShowTopBar;
        ShowBadgesCheckBox.IsChecked = _config.ShowNotificationBadges;
        HideTaskbarCheckBox.IsChecked = _config.HideWindowsTaskbar;
        RunAtStartupCheckBox.IsChecked = StartupService.IsEnabled();

        UpdateLogoLabels();
        UpdateValueLabels();
        RefreshPinnedList();
    }

    private void UpdateLogoLabels()
    {
        AppLogoPathText.Text = string.IsNullOrWhiteSpace(_config.CustomAppLogoPath)
            ? "Default (OurDock)"
            : System.IO.Path.GetFileName(_config.CustomAppLogoPath);

        StartLogoPathText.Text = string.IsNullOrWhiteSpace(_config.CustomStartLogoPath)
            ? "Default (Windows)"
            : System.IO.Path.GetFileName(_config.CustomStartLogoPath);
    }

    private void RefreshPinnedList(int selectIndex = -1)
    {
        PinnedListBox.ItemsSource = null;
        PinnedListBox.ItemsSource = _config.PinnedApps;
        if (selectIndex >= 0 && selectIndex < _config.PinnedApps.Count)
            PinnedListBox.SelectedIndex = selectIndex;
    }

    private void UpdateValueLabels()
    {
        IconSizeValueText.Text = $"{IconSizeSlider.Value:0} px";
        OpacityValueText.Text = $"{OpacitySlider.Value * 100:0}%";
        BottomOffsetValueText.Text = $"{BottomOffsetSlider.Value:0} px";
    }

    private void AutoHideCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (AutoHideCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.AutoHideMode = (AutoHideMode)val;
            SaveAndNotify();
        }
    }

    private void AnimationCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (AnimationCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.AnimationStyle = (DockAnimationStyle)val;
            SaveAndNotify();
        }
    }

    private void PositionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (PositionCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.Position = (DockPosition)val;
            SaveAndNotify();
        }
    }

    private void MultiDisplayCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (MultiDisplayCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.MultiDisplayMode = (MultiDisplayMode)val;
            SaveAndNotify();
        }
    }

    private void BackdropCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (BackdropCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int val))
        {
            _config.BackdropStyle = (BackdropStyle)val;
            SaveAndNotify();
        }
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        _config.IconSize = IconSizeSlider.Value;
        _config.DockOpacity = OpacitySlider.Value;
        _config.BottomOffset = BottomOffsetSlider.Value;
        UpdateValueLabels();
        SaveAndNotify();
    }

    private void AddApp_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Applications & Shortcuts (*.exe;*.lnk)|*.exe;*.lnk|All Files (*.*)|*.*",
            Title = "Select Application to Pin to OurDock"
        };

        if (dialog.ShowDialog() != true) return;

        var (targetPath, args, name) = ShortcutResolver.Resolve(dialog.FileName);
        if (_config.PinnedApps.Any(p => string.Equals(p.ExecutablePath, targetPath, StringComparison.OrdinalIgnoreCase)))
            return;

        _config.PinnedApps.Add(new PinnedAppConfig
        {
            Name = name,
            ExecutablePath = targetPath,
            Arguments = args
        });

        RefreshPinnedList(_config.PinnedApps.Count - 1);
        SaveAndNotify();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx <= 0) return;

        (_config.PinnedApps[idx - 1], _config.PinnedApps[idx]) = (_config.PinnedApps[idx], _config.PinnedApps[idx - 1]);
        RefreshPinnedList(idx - 1);
        SaveAndNotify();
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx < 0 || idx >= _config.PinnedApps.Count - 1) return;

        (_config.PinnedApps[idx + 1], _config.PinnedApps[idx]) = (_config.PinnedApps[idx], _config.PinnedApps[idx + 1]);
        RefreshPinnedList(idx + 1);
        SaveAndNotify();
    }

    private void RemoveApp_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx < 0 || idx >= _config.PinnedApps.Count) return;

        _config.PinnedApps.RemoveAt(idx);
        RefreshPinnedList(Math.Min(idx, _config.PinnedApps.Count - 1));
        SaveAndNotify();
    }

    private void ShowEndTaskCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowEndTaskInMenu = ShowEndTaskCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowStartButtonCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowStartButton = ShowStartButtonCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowTopBarCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowTopBar = ShowTopBarCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void ShowBadgesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.ShowNotificationBadges = ShowBadgesCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void HideTaskbarCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _config.HideWindowsTaskbar = HideTaskbarCheckBox.IsChecked == true;
        SaveAndNotify();
    }

    private void RunAtStartupCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        bool enabled = RunAtStartupCheckBox.IsChecked == true;
        _config.RunAtStartup = enabled;
        StartupService.SetEnabled(enabled);
        SaveAndNotify();
    }

    private static string? PickImageFile(string title)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images & Icons (*.png;*.jpg;*.jpeg;*.ico;*.bmp)|*.png;*.jpg;*.jpeg;*.ico;*.bmp",
            Title = title
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void BrowseAppLogo_Click(object sender, RoutedEventArgs e)
    {
        var path = PickImageFile("Select Custom OurDock App / Tray Logo");
        if (path is null) return;
        _config.CustomAppLogoPath = path;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void ResetAppLogo_Click(object sender, RoutedEventArgs e)
    {
        _config.CustomAppLogoPath = string.Empty;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void BrowseStartLogo_Click(object sender, RoutedEventArgs e)
    {
        var path = PickImageFile("Select Custom Windows Start Button Logo");
        if (path is null) return;
        _config.CustomStartLogoPath = path;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void ResetStartLogo_Click(object sender, RoutedEventArgs e)
    {
        _config.CustomStartLogoPath = string.Empty;
        UpdateLogoLabels();
        SaveAndNotify();
    }

    private void ChangeAppIcon_Click(object sender, RoutedEventArgs e)
    {
        int idx = PinnedListBox.SelectedIndex;
        if (idx < 0 || idx >= _config.PinnedApps.Count) return;

        var path = PickImageFile($"Select Custom Icon for {_config.PinnedApps[idx].Name}");
        if (path is null) return;

        _config.PinnedApps[idx].CustomIconPath = path;
        SaveAndNotify();
    }

    private void SaveAndNotify()
    {
        ConfigManager.Save(_config);
        _onConfigChanged();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
