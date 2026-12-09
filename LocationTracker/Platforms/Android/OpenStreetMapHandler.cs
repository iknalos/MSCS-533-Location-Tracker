using System.Globalization;
using System.Text;
using Android.Content;
using Android.Webkit;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Maps;
using AWebView = Android.Webkit.WebView;
using IMap = Microsoft.Maui.Maps.IMap; // not Microsoft.Maui.ApplicationModel.IMap (opens the Maps app)

namespace LocationTracker.Platforms.Droid;

/// <summary>
/// Android handler for the .NET MAUI <see cref="IMap"/> that draws the map with OpenStreetMap
/// tiles instead of Google Maps, so no Google Maps API key is needed.
///
/// The app keeps using the normal MAUI Maps API: the page holds a <c>Map</c> (our HeatMap),
/// adds <c>Circle</c>, <c>Polyline</c> and <c>Polygon</c> elements to <c>MapElements</c>, and calls
/// <c>MoveToRegion</c>. This handler translates those calls into JavaScript for a bundled
/// Leaflet page (Resources/Raw/osm-map.html) shown in an Android WebView.
/// </summary>
public class OpenStreetMapHandler : ViewHandler<IMap, AWebView>
{
    private const string PageUrl = "file:///android_asset/osm-map.html";

    /// <summary>MAUI property → map update.</summary>
    public static readonly IPropertyMapper<IMap, OpenStreetMapHandler> PropertyMapper =
        new PropertyMapper<IMap, OpenStreetMapHandler>(ViewMapper)
        {
            [nameof(IMap.Elements)] = (handler, _) => handler.ScheduleRender(),
            [nameof(IMap.IsShowingUser)] = (handler, map) => handler.UpdateShowingUser(map.IsShowingUser),
            [nameof(IMap.IsScrollEnabled)] = (handler, _) => handler.UpdateInteraction(),
            [nameof(IMap.IsZoomEnabled)] = (handler, _) => handler.UpdateInteraction(),
        };

    /// <summary>MAUI command → map action.</summary>
    public static readonly CommandMapper<IMap, OpenStreetMapHandler> MapCommandMapper =
        new(ViewCommandMapper)
        {
            [nameof(IMap.MoveToRegion)] = (handler, _, arg) =>
            {
                if (arg is MapSpan span)
                {
                    handler.MoveToRegion(span);
                }
            },
        };

    private readonly List<string> _pendingScripts = new();
    private bool _pageReady;
    private bool _renderScheduled;
    private bool _listeningForUser;

    public OpenStreetMapHandler()
        : base(PropertyMapper, MapCommandMapper)
    {
    }

    protected override AWebView CreatePlatformView()
    {
        var webView = new AWebView(Context);
        webView.Settings.JavaScriptEnabled = true;
        webView.Settings.DomStorageEnabled = true; // lets the WebView cache map tiles
        // The OSM tile policy asks apps to identify themselves in the User-Agent.
        webView.Settings.UserAgentString += " LocationTracker-MSCS533/1.0";
        webView.SetWebViewClient(new MapPageClient(this));
        webView.SetWebChromeClient(new ConsoleToLogcat());
        webView.LoadUrl(PageUrl);
        return webView;
    }

    /// <summary>
    /// A map takes all the space it is given. Asking the WebView for its own size with an unbounded
    /// height would switch it into "wrap content" mode, where the page's layout height becomes 0.
    /// </summary>
    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        const double fallback = 300; // only used if a parent offers unlimited space
        return new Size(
            double.IsInfinity(widthConstraint) ? fallback : widthConstraint,
            double.IsInfinity(heightConstraint) ? fallback : heightConstraint);
    }

    protected override void DisconnectHandler(AWebView platformView)
    {
        StopUserUpdates();
        platformView.StopLoading();
        base.DisconnectHandler(platformView);
    }

    /// <summary>Runs a script now if the page has loaded, otherwise once it has.</summary>
    private void RunScript(string script)
    {
        if (_pageReady)
        {
            PlatformView?.EvaluateJavascript(script, null);
        }
        else
        {
            _pendingScripts.Add(script);
        }
    }

    private void OnPageReady()
    {
        _pageReady = true;
        foreach (var script in _pendingScripts)
        {
            PlatformView?.EvaluateJavascript(script, null);
        }

        _pendingScripts.Clear();
    }

    // HeatMap.Redraw replaces every element at once, which raises one change per element.
    // Rendering once on the next UI-loop pass draws the finished set instead of every step.
    private void ScheduleRender()
    {
        if (_renderScheduled || PlatformView is null)
        {
            return;
        }

        _renderScheduled = true;
        PlatformView.Post(() =>
        {
            _renderScheduled = false;
            RenderElements();
        });
    }

    private void RenderElements()
    {
        if (VirtualView is null)
        {
            return;
        }

        var json = new StringBuilder("[");
        foreach (var element in VirtualView.Elements)
        {
            if (AppendElement(json, element))
            {
                json.Append(',');
            }
        }

        if (json[^1] == ',')
        {
            json.Length--;
        }

        json.Append(']');
        RunScript($"render({json});");
    }

    /// <summary>Writes one MAUI map element as a small JSON object for the page's render() function.</summary>
    private static bool AppendElement(StringBuilder json, IMapElement element)
    {
        string stroke = CssColor(element.Stroke);
        string width = Number(element.StrokeThickness);

        switch (element)
        {
            case ICircleMapElement circle:
                json.Append($"{{\"t\":\"c\",\"lat\":{Number(circle.Center.Latitude)},\"lon\":{Number(circle.Center.Longitude)}," +
                            $"\"r\":{Number(circle.Radius.Meters)},\"f\":\"{CssColor(circle.Fill)}\",\"s\":\"{stroke}\",\"w\":{width}}}");
                return true;

            case IGeoPathMapElement path:
                bool filled = path is IFilledMapElement;
                json.Append($"{{\"t\":\"{(filled ? "g" : "l")}\",\"p\":[");
                json.AppendJoin(',', path.Select(l => $"[{Number(l.Latitude)},{Number(l.Longitude)}]"));
                json.Append("]");
                if (path is IFilledMapElement area)
                {
                    json.Append($",\"f\":\"{CssColor(area.Fill)}\"");
                }

                json.Append($",\"s\":\"{stroke}\",\"w\":{width}}}");
                return true;

            default:
                return false; // element types this handler does not draw
        }
    }

    private void MoveToRegion(MapSpan span)
    {
        double halfLat = span.LatitudeDegrees / 2, halfLon = span.LongitudeDegrees / 2;
        var c = span.Center;
        RunScript($"fit({Number(c.Latitude - halfLat)},{Number(c.Longitude - halfLon)},{Number(c.Latitude + halfLat)},{Number(c.Longitude + halfLon)});");
    }

    private void UpdateInteraction()
    {
        if (VirtualView is null)
        {
            return;
        }

        RunScript($"setInteraction({Bool(VirtualView.IsScrollEnabled)},{Bool(VirtualView.IsZoomEnabled)});");
    }

    // The stock handler gets the user's position from Google's map; here it comes from MAUI Geolocation.
    private async void UpdateShowingUser(bool show)
    {
        if (!show)
        {
            StopUserUpdates();
            RunScript("clearUser();");
            return;
        }

        if (!_listeningForUser)
        {
            Geolocation.LocationChanged += OnUserLocationChanged;
            _listeningForUser = true;
        }

        try
        {
            if (await Geolocation.GetLastKnownLocationAsync() is { } here)
            {
                ShowUser(here);
            }
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Warn("LocationTracker", $"No last known location: {ex.Message}");
        }
    }

    private void OnUserLocationChanged(object? sender, GeolocationLocationChangedEventArgs e) =>
        PlatformView?.Post(() => ShowUser(e.Location));

    private void ShowUser(Location location) =>
        RunScript($"setUser({Number(location.Latitude)},{Number(location.Longitude)});");

    private void StopUserUpdates()
    {
        if (_listeningForUser)
        {
            Geolocation.LocationChanged -= OnUserLocationChanged;
            _listeningForUser = false;
        }
    }

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string Bool(bool value) => value ? "true" : "false";

    /// <summary>MAUI Paint → CSS "rgba(r,g,b,a)". Only solid colors are supported.</summary>
    private static string CssColor(Paint? paint)
    {
        if (paint is not SolidPaint { Color: { } color })
        {
            return "transparent";
        }

        color.ToRgba(out byte r, out byte g, out byte b, out byte a);
        return string.Create(CultureInfo.InvariantCulture, $"rgba({r},{g},{b},{a / 255.0:0.###})");
    }

    /// <summary>Copies the map page's JavaScript console messages to logcat (tag "LocationTracker").</summary>
    private sealed class ConsoleToLogcat : WebChromeClient
    {
        public override bool OnConsoleMessage(ConsoleMessage? message)
        {
            if (message is not null)
            {
                global::Android.Util.Log.Info("LocationTracker", $"map page: {message.Message()} (line {message.LineNumber()})");
            }

            return true;
        }
    }

    /// <summary>Signals when the page is loaded and opens links (the map attribution) in the browser.</summary>
    private sealed class MapPageClient : WebViewClient
    {
        private readonly OpenStreetMapHandler _handler;

        public MapPageClient(OpenStreetMapHandler handler) => _handler = handler;

        public override void OnPageFinished(AWebView? view, string? url)
        {
            base.OnPageFinished(view, url);
            _handler.OnPageReady();
        }

        public override bool ShouldOverrideUrlLoading(AWebView? view, IWebResourceRequest? request)
        {
            if (request?.Url is { } uri && view?.Context is { } context)
            {
                var intent = new Intent(Intent.ActionView, uri);
                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
            }

            return true; // never navigate the map page itself away
        }
    }
}
