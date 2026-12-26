using FleetTracker.Driving;

namespace MAUI
{
    public partial class App : Application
    {
        private const string ThemeKey = "theme";

        private readonly DriveTracker _tracker;
        private Task? _restoring;

        public App(DriveTracker tracker)
        {
            InitializeComponent();
            _tracker = tracker;
            _tracker.EndedElsewhere += OnDriveEndedElsewhere;
            Connectivity.Current.ConnectivityChanged += (_, e) =>
            {
                if (e.NetworkAccess != NetworkAccess.None) _tracker.OnNetworkAvailable();
            };
            UserAppTheme = (AppTheme)Preferences.Default.Get(ThemeKey, (int)AppTheme.Unspecified);
        }

        /// <summary>Day or night colors. They follow the system until someone chooses the other ones.</summary>
        public void SwitchTheme()
        {
            var other = RequestedTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
            UserAppTheme = other == PlatformAppTheme ? AppTheme.Unspecified : other;
            Preferences.Default.Set(ThemeKey, (int)UserAppTheme);
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var shell = new AppShell(_tracker);
            shell.Loaded += async (_, _) => await ReturnToDriveAsync();
            var window = new Window(shell)
            {
                Title = "FleetTracker",
                TitleBar = new TitleBar { Title = "FleetTracker" }      // on Windows and Mac
            };
#if WINDOWS
            WinUI.SignTitleBar.FollowTheme(window);
#endif
            return window;
        }

        /// <summary>A driver who opens the app in the middle of a trip wants to see that trip.</summary>
        private async Task ReturnToDriveAsync()
        {
            await (_restoring ??= _tracker.RestoreAsync());
            if (_tracker.Current is not null && Shell.Current.CurrentPage is not Views.DrivePage)
                await Shell.Current.GoToAsync("drive");
        }

        private void OnDriveEndedElsewhere() => MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (Shell.Current.CurrentPage is Views.DrivePage) await Shell.Current.GoToAsync("..");
            await Shell.Current.DisplayAlertAsync("Trip ended",
                "This trip was ended somewhere else. Your location is no longer shared.", "OK");
        });
    }
}
