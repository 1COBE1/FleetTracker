namespace MAUI.Controls;

/// <summary>A map and what belongs to it: side by side in a wide window, the map on top on a phone.</summary>
public class MapSplit : Grid
{
    private const double WideFrom = 820;
    private bool? _isWide;

    public MapSplit() => SizeChanged += (_, _) => Arrange();

    private void Arrange()
    {
        var isWide = Width >= WideFrom;
        if (Children.Count < 2 || _isWide == isWide) return;
        _isWide = isWide;

        ColumnDefinitions = isWide ? [new(GridLength.Star), new(400)] : [new(GridLength.Star)];
        RowDefinitions = isWide ? [new(GridLength.Star)] : [new(new GridLength(2, GridUnitType.Star)), new(new GridLength(3, GridUnitType.Star))];
        SetColumn((BindableObject)Children[1], isWide ? 1 : 0);
        SetRow((BindableObject)Children[1], isWide ? 0 : 1);
    }
}
