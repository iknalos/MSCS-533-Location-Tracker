using LocationTracker.Services;
using Microsoft.Extensions.Logging;

namespace LocationTracker;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiMaps() // .NET MAUI Maps component
            .ConfigureMauiHandlers(handlers =>
            {
#if ANDROID
                // On Android the stock map handler draws Google Maps, which needs a paid-account API key.
                // The HeatMap is drawn by our own handler with free OpenStreetMap tiles instead.
                // On iOS the stock handler (Apple Maps, no key needed) is used unchanged.
                handlers.AddHandler<Controls.HeatMap, Platforms.Droid.OpenStreetMapHandler>();
#endif
            })
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // One database and one tracker for the whole app; the page gets them by dependency injection.
        builder.Services.AddSingleton<LocationDatabase>();
        builder.Services.AddSingleton<LocationTrackingService>();
        builder.Services.AddTransient<MainPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
