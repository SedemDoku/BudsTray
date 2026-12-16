using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using BudsTray.Core.Features;
using BudsTray.ViewModels;

namespace BudsTray.Views;

/// <summary>What the flyout's "…" menu needs from the app.</summary>
public interface IFlyoutHost
{
    bool StartupEnabled { get; }
    void ToggleStartup();
    void Exit();
}

public partial class FlyoutView
{
    private static readonly Lazy<ResourceDictionary> IconDictionary =
        new(() => new ResourceDictionary { Source = new Uri("pack://application:,,,/BudsTray;component/Themes/Icons.xaml") });

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private FlyoutViewModel? _vm;

    public FlyoutView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            _vm?.DismissToast();
        };
    }

    public static ResourceDictionary Icons => IconDictionary.Value;

    public IFlyoutHost? Host { get; set; }

    private FlyoutViewModel Vm => _vm ?? throw new InvalidOperationException("No view model");

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as FlyoutViewModel;
        if (_vm is null) return;
        _vm.PropertyChanged += OnVmChanged;
        ShowPage(animate: false);
        ShowConnection();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(FlyoutViewModel.Page):
                ShowPage(animate: true);
                break;
            case nameof(FlyoutViewModel.IsConnected):
                ShowConnection();
                break;
            case nameof(FlyoutViewModel.ToastTitle):
                ShowToast();
                break;
            case "" or null:
                ShowPage(animate: false);
                ShowConnection();
                break;
        }
    }

    private void ShowPage(bool animate)
    {
        StackPanel show = Vm.Page switch { FlyoutPage.Touch => TouchPage, FlyoutPage.More => MorePage, _ => MainPage };
        if (show.Visibility == Visibility.Visible) return;
        foreach (var page in new[] { MainPage, TouchPage, MorePage }) page.Visibility = page == show ? Visibility.Visible : Visibility.Collapsed;
        var sub = Vm.Page != FlyoutPage.Main;
        Footer.Visibility = sub ? Visibility.Collapsed : Visibility.Visible;
        Scroller.ScrollToTop();
        if (animate) Slide(show, sub ? 24 : -24, 160);
    }

    private void ShowConnection()
    {
        // A resource reference, not a one-time lookup, so the dot follows a live light/dark switch.
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, Vm.IsConnected ? "StatusGood" : "TextTertiary");
        Art.Opacity = Vm.IsConnected ? 1 : 0.45;
    }

    private void ShowToast()
    {
        _toastTimer.Stop();
        if (Vm.ToastTitle is null) return;
        Slide(Toast, 12, 200);
        _toastTimer.Start();
    }

    private void Slide(UIElement element, double from, int ms)
    {
        if (SystemParameters.ClientAreaAnimation is false) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(ms);
        if (element.RenderTransform is TranslateTransform move)
        {
            var axis = element == Toast ? TranslateTransform.YProperty : TranslateTransform.XProperty;
            move.BeginAnimation(axis, new DoubleAnimation(from, 0, duration) { EasingFunction = ease });
        }
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
    }

    // ---- handlers ----

    private async void OnNoiseOff(object sender, RoutedEventArgs e) => await Vm.SetNoiseModeAsync(SettingIds.NoiseOff);

    private async void OnTransparency(object sender, RoutedEventArgs e) => await Vm.SetNoiseModeAsync(SettingIds.NoiseTransparency);

    private async void OnAnc(object sender, RoutedEventArgs e) => await Vm.SetNoiseModeAsync(SettingIds.NoiseAnc);

    private async void OnLevelCommit(object sender, RoutedEventArgs e) => await Vm.CommitLevelAsync((int)Math.Round(Level.Value));

    private async void OnLevelKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
            await Vm.CommitLevelAsync((int)Math.Round(Level.Value));
    }

    private async void OnAdaptive(object sender, RoutedEventArgs e) =>
        await Vm.SetAdaptiveAsync(((CheckBox)sender).IsChecked == true);

    private async void OnTile(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is TileViewModel tile) await Vm.ToggleTileAsync(tile);
    }

    private void OnTileMenu(object sender, ContextMenuEventArgs e)
    {
        var button = (Button)sender;
        if (button.DataContext is not TileViewModel { Kind: TileKind.Spatial } || !Vm.IsConnected)
        {
            e.Handled = true;
            return;
        }
        var item = new MenuItem { Header = "Head tracking", IsCheckable = true, IsChecked = Vm.HeadTracking };
        item.Click += async (_, _) => await Vm.SetHeadTrackingAsync(item.IsChecked);
        button.ContextMenu.Items.Clear();
        button.ContextMenu.Items.Add(item);
    }

    private async void OnEq(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 1 && e.AddedItems[0] is Choice choice) await Vm.SetEqAsync(choice);
    }

    private async void OnScene(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 1 && e.AddedItems[0] is Choice choice) await Vm.SetSceneAsync(choice);
    }

    private async void OnGesture(object sender, SelectionChangedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GestureRowViewModel row && e.AddedItems.Count == 1 && e.AddedItems[0] is Choice choice)
            await Vm.SetGestureAsync(row, choice);
    }

    private void OnTouch(object sender, RoutedEventArgs e) => Vm.Page = FlyoutPage.Touch;

    private void OnBack(object sender, RoutedEventArgs e) => Vm.Page = FlyoutPage.Main;

    private void OnMoreSettings(object sender, RoutedEventArgs e) => Vm.Page = FlyoutPage.More;

    private async void OnAutoAnswer(object sender, RoutedEventArgs e) =>
        await Vm.SetAutoAnswerAsync(((CheckBox)sender).IsChecked == true);

    private async void OnAdaptiveSound(object sender, RoutedEventArgs e) =>
        await Vm.SetAdaptiveSoundAsync(((CheckBox)sender).IsChecked == true);

    private async void OnPersonalizedAnc(object sender, RoutedEventArgs e) =>
        await Vm.SetPersonalizedAncAsync(((CheckBox)sender).IsChecked == true);

    private async void OnFindLeft(object sender, RoutedEventArgs e) => await Vm.FindAsync(BudSide.Left);

    private async void OnFindRight(object sender, RoutedEventArgs e) => await Vm.FindAsync(BudSide.Right);

    private async void OnFindBoth(object sender, RoutedEventArgs e) => await Vm.FindAsync(BudSide.Both);

    private async void OnStopFind(object sender, RoutedEventArgs e) => await Vm.StopFindingAsync();

    private async void OnFitTest(object sender, RoutedEventArgs e) => await Vm.RunFitTestAsync();

    private void OnLeftBud(object sender, RoutedEventArgs e) => Vm.TouchSide = Side.Left;

    private void OnRightBud(object sender, RoutedEventArgs e) => Vm.TouchSide = Side.Right;

    private async void OnReconnect(object sender, RoutedEventArgs e) => await Vm.ReconnectAsync();

    private void OnMore(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MoreButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (Host is { } host)
        {
            var startup = new MenuItem { Header = "Start with Windows", IsCheckable = true, IsChecked = host.StartupEnabled };
            startup.Click += (_, _) => host.ToggleStartup();
            menu.Items.Add(startup);
        }
        var reconnect = new MenuItem { Header = "Reconnect" };
        reconnect.Click += async (_, _) => await Vm.ReconnectAsync();
        menu.Items.Add(reconnect);
        if (Host is { } h)
        {
            menu.Items.Add(new Separator());
            var exit = new MenuItem { Header = "Exit BudsTray" };
            exit.Click += (_, _) => h.Exit();
            menu.Items.Add(exit);
        }
        menu.IsOpen = true;
    }
}
