namespace MAUI.Controls;

/// <summary>A list of cards with as many next to each other as fit.</summary>
public class CardGrid : CollectionView
{
    private const double CardWidth = 360;
    private readonly GridItemsLayout _columns = new(1, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = 12, VerticalItemSpacing = 12 };

    public CardGrid()
    {
        ItemsLayout = _columns;
        SizeChanged += (_, _) => _columns.Span = Math.Max(1, (int)(Width / CardWidth));
    }
}
