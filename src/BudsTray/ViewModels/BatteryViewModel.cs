using BudsTray.Core.Protocol;

namespace BudsTray.ViewModels;

public enum BatteryLevelKind { Unknown, Good, Low, Critical }

/// <summary>One battery ring: Left, Case or Right.</summary>
public sealed class BatteryViewModel(string label) : Observable
{
    private string _text = "--";
    private double _fraction;
    private BatteryLevelKind _level;
    private bool _charging;

    public string Label { get; } = label;
    public string Text { get => _text; private set => Set(ref _text, value); }
    public double Fraction { get => _fraction; private set => Set(ref _fraction, value); }
    public BatteryLevelKind Level { get => _level; private set => Set(ref _level, value); }
    public bool Charging { get => _charging; private set => Set(ref _charging, value); }

    public static BatteryLevelKind Classify(int percent) => percent switch
    {
        >= 40 => BatteryLevelKind.Good,
        >= 20 => BatteryLevelKind.Low,
        _ => BatteryLevelKind.Critical,
    };

    public void Update(BatteryLevel? level)
    {
        Text = level is { } l ? l.Percent.ToString() : "--";
        Fraction = level is { } f ? Math.Clamp(f.Percent / 100.0, 0, 1) : 0;
        Level = level is { } k ? Classify(k.Percent) : BatteryLevelKind.Unknown;
        Charging = level?.Charging == true;
    }
}
