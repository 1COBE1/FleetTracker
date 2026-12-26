using Android.App;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View;

namespace MAUI
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        // The clock and icons are on the sign, which is green day and night, so they have to be white
        protected override void OnResume()
        {
            base.OnResume();
            WindowCompat.GetInsetsController(Window!, Window!.DecorView)!.AppearanceLightStatusBars = false;
        }
    }
}
