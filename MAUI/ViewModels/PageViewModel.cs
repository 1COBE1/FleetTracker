using CommunityToolkit.Mvvm.ComponentModel;

namespace MAUI.ViewModels;

/// <summary>What every page needs while loading: a spinner, and something to say when there is nothing to show.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>For the middle of the page, when it is empty or couldn't be loaded.</summary>
    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    protected async Task LoadAsync(Func<Task> load)
    {
        IsLoading = true;
        Message = string.Empty;
        try
        {
            await load();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Message = e is HttpRequestException { StatusCode: not null }
                ? e.Message
                : DeviceInfo.Idiom == DeviceIdiom.Desktop
                    ? "The API can’t be reached. Start it, then open this page again."
                    : "The server can’t be reached. Check your connection, and the server address in the menu.";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
