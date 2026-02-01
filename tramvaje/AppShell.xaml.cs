using Microsoft.Maui.Controls;

namespace TramvajTracker
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();

            // Registrovat trasu pro MainPage pro případ, že by Shell používal Route
            Routing.RegisterRoute("MainPage", typeof(MainPage));
        }
    }
}
