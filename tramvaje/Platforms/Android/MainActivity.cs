using Android.App;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View; // Důležité: Přidán jmenný prostor pro WindowCompat

namespace tramvaje
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            // === OPRAVA PRO SPODNÍ LIŠTU (S8 a další) ===
            // Příkaz 'true' zajistí, že se aplikace "vejde" do systémových oken
            // a nebude se roztahovat pod stavovou nebo navigační lištu.
            WindowCompat.SetDecorFitsSystemWindows(Window, true);
        }
    }
}