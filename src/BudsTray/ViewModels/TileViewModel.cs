namespace BudsTray.ViewModels;

public enum TileKind { GameMode, Spatial, TwoDevices, EarDetection }

/// <summary>One quick-settings tile. Created once and updated in place so the view keeps focus.</summary>
public sealed class TileViewModel(TileKind kind, string label, string iconKey) : Observable
{
    private string _status = "";
    private bool _isOn, _isEnabled, _isVisible, _isBusy;

    public TileKind Kind { get; } = kind;
    public string Label { get; } = label;
    public string IconKey { get; } = iconKey;
    public string Status { get => _status; set => Set(ref _status, value); }
    public bool IsOn { get => _isOn; set => Set(ref _isOn, value); }
    public bool IsEnabled { get => _isEnabled; set => Set(ref _isEnabled, value); }
    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }
    public bool IsBusy { get => _isBusy; set => Set(ref _isBusy, value); }
}
