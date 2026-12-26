using System.ComponentModel;
using MAUI.Models;
using MAUI.ViewModels;

namespace MAUI.Views;

public partial class TripReplayPage : ContentPage, IQueryAttributable
{
    private readonly TripReplayViewModel _vm;

    // Slider coordination flags
    private bool _updatingSlider;   // true while we push a programmatic value → suppresses ValueChanged
    private bool _dragActive;       // true between DragStarted and DragCompleted
    private bool _wasPlaying;       // playback state captured when user starts interacting

    public TripReplayPage(TripReplayViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;

        ReplayMap.Ready += () => _vm.ShowMoment(fit: true);
        _vm.OnShowMoment += ReplayMap.ShowTrip;
        _vm.OnVehicleMoved += ReplayMap.Move;
        _vm.OnTripUpdated += ReplayMap.UpdateTrip;
        _vm.OnLogScrollRequested += OnLogScrollRequested;
        _vm.PropertyChanged += OnVmPropertyChanged;
    }

    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("tripId", out var value) && Guid.TryParse(value?.ToString(), out var tripId))
            await _vm.LoadTripAsync(tripId);
    }

    // ──── Slider coordination ────────────────────────────────────────────

    // When the VM's Progress changes during playback, push it to the slider.
    // Skip during a drag so we don't fight the user's thumb.
    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TripReplayViewModel.Progress)) return;
        if (_dragActive) return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            _updatingSlider = true;
            ReplaySlider.Value = _vm.Progress;
            _updatingSlider = false;
        });
    }

    // User starts dragging the thumb — pause and remember state
    private void OnSliderDragStarted(object? sender, EventArgs e)
    {
        _dragActive = true;
        _wasPlaying = _vm.IsPlaying;
        _vm.Pause();
    }

    // User releases the thumb after a drag
    private async void OnSliderDragCompleted(object? sender, EventArgs e)
    {
        _dragActive = false;
        await SeekAndResumeAsync(ReplaySlider.Value);
    }

    // Fires for every value change — both programmatic and user-initiated.
    // Catches plain clicks on the track where DragStarted/DragCompleted may
    // never fire (Windows MAUI behaviour).
    private async void OnSliderValueChanged(object? sender, ValueChangedEventArgs e)
    {
        // Ignore programmatic updates and changes during a drag (DragCompleted handles those)
        if (_updatingSlider || _dragActive) return;

        // This is a plain click on the slider track
        _wasPlaying = _vm.IsPlaying;
        _vm.Pause();
        await SeekAndResumeAsync(e.NewValue);
    }

    private async Task SeekAndResumeAsync(double value)
    {
        _vm.SeekTo(value);

        // Push the seeked value to the slider so it stays in sync
        _updatingSlider = true;
        ReplaySlider.Value = _vm.Progress;
        _updatingSlider = false;

        if (_wasPlaying)
            await _vm.PlayAsync();
    }

    // ──── Event log ──────────────────────────────────────────────────────

    private void OnLogScrollRequested(ReplayEventLogItem item)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                EventLogView.ScrollTo(item, position: ScrollToPosition.Center, animate: false);
            }
            catch { }
        });
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.Pause();
    }
}
