namespace MAUI.Controls;

/// <summary>A number with its unit, and what it is above it.</summary>
public class Figure : VerticalStackLayout
{
    public static readonly BindableProperty CaptionProperty = BindableProperty.Create(
        nameof(Caption), typeof(string), typeof(Figure), string.Empty,
        propertyChanged: (figure, _, text) => ((Figure)figure)._caption.Text = (string)text);

    public static readonly BindableProperty ValueProperty = BindableProperty.Create(
        nameof(Value), typeof(string), typeof(Figure), string.Empty,
        propertyChanged: (figure, _, text) => ((Figure)figure)._value.Text = (string)text);

    public static readonly BindableProperty UnitProperty = BindableProperty.Create(
        nameof(Unit), typeof(string), typeof(Figure), string.Empty,
        propertyChanged: (figure, _, text) => ((Figure)figure)._unit.Text = (string)text);

    public static readonly BindableProperty IsOnSignProperty = BindableProperty.Create(
        nameof(IsOnSign), typeof(bool), typeof(Figure), false,
        propertyChanged: (figure, _, _) => ((Figure)figure).PaintOnSign());

    private readonly Label _caption = new() { FontSize = 13 };
    private readonly Label _value = new() { FontFamily = "OverpassBold", FontSize = 22 };
    private readonly Label _unit = new() { FontSize = 13, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 0, 3) };

    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public bool IsOnSign { get => (bool)GetValue(IsOnSignProperty); set => SetValue(IsOnSignProperty, value); }

    public Figure()
    {
        _caption.Paint(Label.TextColorProperty, "Mute");
        _unit.Paint(Label.TextColorProperty, "Mute");
        Children.Add(_caption);
        Children.Add(new HorizontalStackLayout { Spacing = 4, Children = { _value, _unit } });
    }

    private void PaintOnSign()
    {
        _caption.TextColor = _unit.TextColor = Palette.Get("OnSignMute");
        _value.TextColor = Palette.Get("OnSign");
    }
}
