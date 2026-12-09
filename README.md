# Location Tracker (.NET MAUI)

A multiplatform .NET MAUI app that tracks the user's location, saves every position to a local
SQLite database, and shows the saved positions as a **heat map** on top of a map. Places where the
user spent more time are drawn hotter (blue → cyan → green → yellow → red).

MSCS-533-M20 Software Engineering and Multiplatform App Development, final project.

| Permission request | Live tracking | Heat map after the walk |
| :---: | :---: | :---: |
| <img src="docs/screenshots/permission.png" width="250" alt="Location permission dialog"> | <img src="docs/screenshots/tracking.png" width="250" alt="Tracking with the path growing"> | <img src="docs/screenshots/heatmap.png" width="250" alt="Heat map from Harvard Square to MIT"> |

The Word deliverable (manifest, code excerpts and screenshots) is in
[`docs/Solanki_MSCS-533-M20_Location_Tracker.docx`](docs/Solanki_MSCS-533-M20_Location_Tracker.docx).

## Features

- **Location tracking** with `Geolocation.StartListeningForegroundAsync` (best accuracy, one update
  every 5 seconds). Fixes worse than 100 m are dropped so the heat map is not smeared by noise.
- **Runtime permission flow** (`Permissions.LocationWhenInUse`), with a message if permission is
  denied or location services are switched off.
- **SQLite storage** with `sqlite-net-pcl`: one `location_points` row per fix (latitude, longitude,
  accuracy, UTC timestamp). Data survives app restarts and can be cleared from the UI.
- **Heat map control** `HeatMap`, a subclass of the .NET MAUI Maps `Map` control. It bins the
  points into a grid, colors each cell by how many points it holds, and draws the cells as
  semi-transparent `Circle` map elements plus a `Polyline` for the path.
- **Live updates**: each new fix is saved and added to the heat map right away.
- **Legend, status bar, Start/Stop and Clear buttons**.

## How the heat map is built

`Controls/HeatMapBuilder.cs` holds the plain C# algorithm, so it can be unit tested without a device:

1. Every point is projected onto a flat grid around the points' mean latitude (equirectangular
   projection, accurate enough at city scale).
2. Points are counted per grid cell. The cell size adapts to the data: about 1/35 of the tracked
   area's longer side, clamped to 10 m to 2 km, so a walk around the block and a drive across a
   city both look right. It can also be fixed with the `CellSizeMeters` property.
3. Intensity is `log(count) / log(maxCount)`. The log scale stops one long stop (such as home)
   from making every other place look cold.
4. Intensity is mapped to a five-stop color ramp, and each cell becomes a circle 1.6 cells wide so
   neighbors overlap into a smooth surface.

## Map rendering without an API key

The MAUI `Map` control draws with Google Maps on Android and Apple Maps on iOS. Google Maps on
Android needs a Google Cloud API key with billing. Without a key it draws an empty grey map, with no
tiles, no overlays and no user dot. To keep the project free and key-less:

- **The app still uses the .NET MAUI Maps API.** `HeatMap` extends
  `Microsoft.Maui.Controls.Maps.Map`, and the heat cells are standard `Circle`/`Polyline` map elements.
- **On Android**, `Platforms/Android/OpenStreetMapHandler.cs` is a custom MAUI handler
  (`ViewHandler<IMap, WebView>`) that replaces the Google one. It draws the same `IMap` with
  [Leaflet](https://leafletjs.com/) and [OpenStreetMap](https://www.openstreetmap.org/) tiles in an
  Android `WebView`. It maps `Elements`, `IsShowingUser`, `IsScrollEnabled`, `IsZoomEnabled` and
  the `MoveToRegion` command, so page code calls the normal MAUI Maps API. Leaflet is bundled in
  `Resources/Raw/leaflet`, so no CDN is needed.
- **On iOS** the stock MAUI handler (Apple Maps) is used. It needs no key.

The handler is registered in `MauiProgram.cs`. To go back to Google Maps, delete that one
`AddHandler` line and add a key to `AndroidManifest.xml`.

At startup, `UseMauiMaps()` still tries to initialize the Google Maps SDK and logs
`API key not found`. MAUI catches this exception and the app is not affected.

## Project structure

```
LocationTracker.sln
LocationTracker/
  MauiProgram.cs                 App setup, dependency injection, OSM handler registration
  MainPage.xaml(.cs)             Map, legend, status bar, Start/Stop and Clear
  Models/LocationPoint.cs        SQLite table for one saved position
  Services/LocationDatabase.cs   Async SQLite access (create, save, read, count, clear)
  Services/LocationTrackingService.cs  Permissions + foreground GPS listening
  Controls/HeatMap.cs            Map subclass that draws the heat map
  Controls/HeatMapBuilder.cs     Grid binning, intensity and color ramp
  Platforms/Android/AndroidManifest.xml   Location + internet permissions
  Platforms/Android/OpenStreetMapHandler.cs  Key-less map handler (Leaflet + OSM)
  Platforms/iOS/Info.plist       NSLocationWhenInUseUsageDescription
  Resources/Raw/osm-map.html     Leaflet page used by the Android handler
tools/
  simulate-route.ps1             Feeds a GPS route to the Android emulator
  demo-route.csv                 Harvard Square -> Central Square -> MIT walking route
```

## Build and run

Requirements: .NET 10 SDK with the MAUI workload (`dotnet workload install maui-android`), the
Android SDK and a JDK. Visual Studio 2026 with the ".NET Multi-platform App UI development"
workload installs all of these.

- **Visual Studio**: open `LocationTracker.sln`, pick an Android emulator or device, press F5.
- **Command line**:

  ```powershell
  dotnet build LocationTracker/LocationTracker.csproj -t:Run -f net10.0-android
  ```

- **iOS** (needs a Mac): add `net10.0-ios` to `<TargetFrameworks>` in `LocationTracker.csproj`.

## Testing on the emulator

An emulator has no real GPS, so `tools/simulate-route.ps1` feeds it a walking route with
`adb emu geo fix`. The script splits the route into 20 m steps and stays for 60 s, 90 s and 120 s
at Harvard Square, Central Square and MIT, so those three places come out hottest.

1. Start the app and tap **Start tracking** (allow location access).
2. Run `.\tools\simulate-route.ps1 -RoundTrip` and watch the heat map grow.

On a real phone, just tap **Start tracking** and walk around.

## Permissions (manifest)

Android (`Platforms/Android/AndroidManifest.xml`): `ACCESS_FINE_LOCATION`,
`ACCESS_COARSE_LOCATION`, `INTERNET` (map tiles), `ACCESS_NETWORK_STATE`. The GPS hardware
features are declared with `required="false"`, so the app can still be installed on devices
without GPS. iOS (`Info.plist`): `NSLocationWhenInUseUsageDescription`.

Only foreground tracking is used. The app records only while it is open, so it does not need
background location permission.

## Credits

- [Leaflet](https://leafletjs.com/) 1.9.4, BSD 2-Clause license, bundled unchanged.
- Map data and tiles © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright),
  used under the [tile usage policy](https://operations.osmfoundation.org/policies/tiles/)
  (the app identifies itself with its own User-Agent and shows the attribution).
- Demo route geometry from the OpenStreetMap routing service (routing.openstreetmap.de).
- [sqlite-net-pcl](https://github.com/praeclarum/sqlite-net) for SQLite access.
