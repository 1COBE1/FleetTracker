namespace MAUI.Controls;

/// <summary>
/// The box around an Entry or a Picker. It looks the same on every platform, so the lines that each platform
/// draws itself are removed, and the box shows which field is in use.
/// </summary>
public class Field : Border
{
    static Field()
    {
        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping(nameof(Field), (handler, _) =>
        {
#if ANDROID
            handler.PlatformView.Background = null;
#elif IOS || MACCATALYST
            handler.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None;
#endif
        });

        foreach (var property in new[] { nameof(Picker.Title), nameof(Picker.TitleColor) })
        {
            Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping(property, (handler, picker) =>
            {
#if ANDROID
                handler.PlatformView.Background = null;
#elif IOS || MACCATALYST
                handler.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None;
#elif WINDOWS
                // Windows shows the title above the list; the other platforms show it inside, until something is chosen
                handler.PlatformView.HeaderTemplate = null;
                handler.PlatformView.Header = null;
                handler.PlatformView.PlaceholderText = picker.Title;
#endif
            });
        }
    }

    public Field() => ShowFocus(false);

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName != nameof(Content) || Content is null) return;

        Content.Focused += (_, _) => ShowFocus(true);
        Content.Unfocused += (_, _) => ShowFocus(false);
    }

    private void ShowFocus(bool isFocused) => this.SetAppTheme<Brush>(StrokeProperty,
        Palette.Get(isFocused ? "Go" : "Idle"), Palette.Get(isFocused ? "GoNight" : "IdleNight"));
}
