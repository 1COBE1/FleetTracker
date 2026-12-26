namespace MAUI
{
    public partial class App : Application
    {
        private const string ThemeKey = "theme";

        public App()
        {
            InitializeComponent();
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
            var window = new Window(new AppShell())
            {
                Title = "FleetTracker",
                TitleBar = new TitleBar { Title = "FleetTracker" }      // on Windows and Mac
            };
#if WINDOWS
            WinUI.SignTitleBar.FollowTheme(window);
#endif
            return window;
        }
    }
}
