namespace MAUI.Controls;

/// <summary>A trip as a line with a square per stop. Green is behind the vehicle, yellow is where it goes next.</summary>
public class StopsTrack : Grid
{
    public static readonly BindableProperty TotalProperty = BindableProperty.Create(
        nameof(Total), typeof(int), typeof(StopsTrack), 0, propertyChanged: (track, _, _) => ((StopsTrack)track).Draw());

    public static readonly BindableProperty DoneProperty = BindableProperty.Create(
        nameof(Done), typeof(int), typeof(StopsTrack), 0, propertyChanged: (track, _, _) => ((StopsTrack)track).Draw());

    public int Total { get => (int)GetValue(TotalProperty); set => SetValue(TotalProperty, value); }
    public int Done { get => (int)GetValue(DoneProperty); set => SetValue(DoneProperty, value); }

    public StopsTrack()
    {
        HeightRequest = 14;
        ColumnSpacing = 3;
    }

    private void Draw()
    {
        Children.Clear();
        ColumnDefinitions.Clear();

        for (var stop = 1; stop <= Total; stop++)
        {
            if (stop > 1)
            {
                var line = new ContentView { HeightRequest = 3 };
                line.Paint(BackgroundColorProperty, stop <= Done ? "Go" : "Line");
                Append(line, GridLength.Star);
            }

            var square = new BoxView { WidthRequest = 13, HeightRequest = 13, CornerRadius = 3 };
            square.Paint(BoxView.ColorProperty, stop <= Done ? "Go" : stop == Done + 1 ? "Next" : "Idle");
            Append(square, GridLength.Auto);
        }
    }

    private void Append(View part, GridLength width)
    {
        part.VerticalOptions = LayoutOptions.Center;
        ColumnDefinitions.Add(new ColumnDefinition(width));
        this.Add(part, ColumnDefinitions.Count - 1);
    }
}
