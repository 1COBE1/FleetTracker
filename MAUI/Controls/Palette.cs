namespace MAUI.Controls;

/// <summary>The colors of Resources/Styles/Colors.xaml, for the controls that are written in C#.</summary>
public static class Palette
{
    public static Color Get(string name) => (Color)Application.Current!.Resources[name];

    /// <summary>Keeps a property at a color's day or night version, whichever applies.</summary>
    public static void Paint(this VisualElement element, BindableProperty property, string name)
        => element.SetAppThemeColor(property, Get(name), Get(name + "Night"));
}
