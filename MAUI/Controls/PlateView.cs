using Microsoft.Maui.Controls.Shapes;

namespace MAUI.Controls;

/// <summary>A number plate. It is what identifies a vehicle on every page.</summary>
public class PlateView : Border
{
    public static readonly BindableProperty TextProperty = BindableProperty.Create(
        nameof(Text), typeof(string), typeof(PlateView), string.Empty,
        propertyChanged: (plate, _, text) => ((PlateView)plate)._text.Text = (string)text);

    public static readonly BindableProperty FontSizeProperty = BindableProperty.Create(
        nameof(FontSize), typeof(double), typeof(PlateView), 15d,
        propertyChanged: (plate, _, _) => ((PlateView)plate).Resize());

    private readonly BoxView _strip = new() { Color = Palette.Get("PlateStrip") };
    private readonly Label _text = new()
    {
        FontFamily = "OverpassBold",
        TextColor = Palette.Get("PlateInk"),
        VerticalOptions = LayoutOptions.Center
    };

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    public PlateView()
    {
        BackgroundColor = Palette.Get("PlateFace");
        Stroke = Palette.Get("PlateInk");
        StrokeThickness = 1;
        HorizontalOptions = LayoutOptions.Start;
        VerticalOptions = LayoutOptions.Center;

        Content = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)],
            Children = { _strip, _text }
        };
        Grid.SetColumn(_text, 1);
        Resize();
    }

    private void Resize()
    {
        _text.FontSize = FontSize;
        // Overpass sits a little high, so there is more space above it than below
        _text.Padding = new Thickness(FontSize * .5, FontSize * .28, FontSize * .55, FontSize * .06);
        _strip.WidthRequest = Math.Round(FontSize * .5);
        StrokeShape = new RoundRectangle { CornerRadius = FontSize * .25 };
    }
}
