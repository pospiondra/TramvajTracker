using Microsoft.Extensions.Logging;
// ZDE JSEM SMAZAL "using QuestPDF..."

namespace TramvajTracker;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // ZDE JSEM SMAZAL "QuestPDF.Settings.License..."

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}