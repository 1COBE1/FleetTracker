using Microsoft.Maui.Controls.Shapes;
using MAUI.Models;

namespace MAUI.Controls;

/// <summary>The square for a stop: green with a check when done, yellow when next. The map draws the same one.</summary>
public class StopMark : Border
{
    public static readonly BindableProperty NumberProperty = BindableProperty.Create(
        nameof(Number), typeof(int), typeof(StopMark), 0, propertyChanged: (mark, _, _) => ((StopMark)mark).Draw());

    public static readonly BindableProperty StateProperty = BindableProperty.Create(
        nameof(State), typeof(StopState), typeof(StopMark), StopState.Pending, propertyChanged: (mark, _, _) => ((StopMark)mark).Draw());

    private readonly Label _number = new()
    {
        FontFamily = "OverpassBold",
        FontSize = 13,
        Padding = new Thickness(0, 2, 0, 0),
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center
    };

    public int Number { get => (int)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }
    public StopState State { get => (StopState)GetValue(StateProperty); set => SetValue(StateProperty, value); }

    public StopMark()
    {
        WidthRequest = HeightRequest = 24;
        StrokeThickness = 1.5;
        StrokeShape = new RoundRectangle { CornerRadius = 5 };
        VerticalOptions = LayoutOptions.Start;
        Draw();
    }

    private void Draw()
    {
        this.Paint(BackgroundColorProperty, State switch { StopState.Done => "Go", StopState.Next => "Next", _ => "Panel" });
        var edge = State switch { StopState.Done => "Go", StopState.Next => "Next", _ => "Idle" };
        this.SetAppTheme<Brush>(StrokeProperty, Palette.Get(edge), Palette.Get(edge + "Night"));

        if (State == StopState.Done)
        {
            Content = CreateCheck();
            return;
        }

        _number.Text = Number.ToString();
        if (State == StopState.Next) _number.TextColor = Palette.Get("OnNext");
        else _number.Paint(Label.TextColorProperty, "Ink");
        Content = _number;
    }

    private static Polyline CreateCheck()
    {
        var check = new Polyline
        {
            Points = [new(1, 5.5), new(4.5, 9), new(11, 1.5)],
            StrokeThickness = 2.4,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            WidthRequest = 12,
            HeightRequest = 11,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };
        check.SetAppTheme<Brush>(Shape.StrokeProperty, Palette.Get("OnGo"), Palette.Get("OnGoNight"));
        return check;
    }
}
