namespace BudsTray.ViewModels;

/// <summary>One gesture on the touch page, for the side currently selected.</summary>
public sealed class GestureRowViewModel(byte gesture, string name, IReadOnlyList<Choice> choices) : Observable
{
    private Choice? _selected;

    public byte Gesture { get; } = gesture;
    public string Name { get; } = name;
    public IReadOnlyList<Choice> Choices { get; } = choices;
    public Choice? Selected { get => _selected; set => Set(ref _selected, value); }
}
