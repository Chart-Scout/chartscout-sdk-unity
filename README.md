# ChartScout SDK for Unity

Usage counts, crash reports, remote settings and cross-promotion for your app, from [ChartScout](https://chartscout.com).
Add the package, start it with your ChartScout ID, and your app's page in ChartScout shows daily active devices,
sessions, your own events and crashes, lets you change settings without a new build, and promotes your other apps.

Nothing it sends identifies the device or the person, so it is kids-safe by default. Works on iOS, Android, Meta Quest,
Windows, Mac, Linux and WebGL, with Unity 2021.3 or later.

## Install

In Unity: **Window > Package Manager > + > Add package from git URL** and enter

```
https://github.com/Chart-Scout/chartscout-sdk-unity.git
```

## Start

Copy your ChartScout ID from the app's **Usage & crashes** page in ChartScout (Set up tab) and start ChartScout as early
as you can, once:

```csharp
ChartScout.Init("csa_k3v9q2m8x4w7r1t6p5z0");
```

Anywhere works, for example the first scene's `Awake`, or before any scene loads:

```csharp
using UnityEngine;

static class StartChartScout
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Start() => ChartScout.Init("csa_k3v9q2m8x4w7r1t6p5z0");
}
```

Calling `Init` again does nothing. For testing you can pass options:

```csharp
ChartScout.Init("csa_...", new ChartScoutOptions { DebugLogging = true });
```

## Testing doesn't count

Play mode in the Unity Editor is marked as development: ChartScout answers as usual (remote settings, and the
app shows as heard from on its Set up tab) but keeps none of the usage or crashes, so your own testing never
counts. To do the same for development builds, set `Development`; `Debug.isDebugBuild` is one way to decide:

```csharp
ChartScout.Init("csa_...", new ChartScoutOptions { Development = Debug.isDebugBuild });
```

It is off by default, so only builds you mark are left out. Development runs also keep their own data on the
device, apart from the real app's, so a test run never uses up the device's "new install" or "active today".

## PC VR and the background

Play time counts only while the app is in the foreground, and an app that ends in the foreground without closing is
reported as having closed unexpectedly. On phones and Quest the background is when the app is paused. On desktop and
WebGL losing window focus counts too, except while an XR headset is in use: in PC VR the desktop window often never
has focus.

An app that knows better, like a PC VR app following its OpenXR session's focus, can ignore window focus and say
itself when it goes to the background and comes back:

```csharp
ChartScout.Init("csa_...", new ChartScoutOptions { IgnoreWindowFocus = true });

// When the headset session loses or regains focus (main thread):
ChartScout.SetForeground(false);
ChartScout.SetForeground(true);
```

## Count events

```csharp
ChartScout.Track("level_complete");
```

Names are 1 to 40 of `A-Z a-z 0-9 _ . : -`. ChartScout shows how many times each was counted per day.

## Remote settings

Make settings on the app's page in ChartScout (a switch, a number, text or JSON, with rules for platforms and app
versions). The SDK fetches them when the app starts and keeps them on the device, so the last ones are ready at
once on the next start.

```csharp
bool holiday = ChartScout.GetBool("show_holiday_theme", false);
int maxHints = (int)ChartScout.GetNumber("max_hints", 3);
string welcome = ChartScout.GetString("welcome_text", "Welcome!");
string layoutJson = ChartScout.GetJson("layout"); // raw JSON text, or null

ChartScout.SettingsChanged += () =>
{
    // New settings arrived and differ from the stored ones (called on the main thread).
    holidayTheme.SetActive(ChartScout.GetBool("show_holiday_theme", false));
};
```

When there is no such setting (or none has arrived yet), you get the fallback. Settings are for values and
switches of features already in your app, never for new code.

## Cross-promotion

Show your other apps (or a website) in this one. Set up the promos on the app's **Usage & crashes** page in
ChartScout, **Cross-promo** tab. They come with each answer and are kept on the device, so the last ones are ready at
once on the next start, offline too.

```csharp
ChartScoutPromo promo = ChartScout.PickPromo(); // random by weight; null when there are none
if (promo != null)
{
    ChartScout.LoadPromoImage(promo, texture =>
    {
        if (texture == null) return;            // no image (offline and never loaded)
        promoImage.texture = texture;           // a RawImage, promo.Width x promo.Height points
        promoButton.gameObject.SetActive(true);
        ChartScout.PromoShown(promo.Id);        // once each time it appears
    });
    promoButton.onClick.AddListener(() =>
        ParentalGate.Show(() =>                 // your app's own gate: kids apps need one before any link out
        {
            Application.OpenURL(promo.Url);
            ChartScout.PromoTapped(promo.Id);
        }));
}
```

The SDK never opens a link itself. `LoadPromoImage` picks the image for the screen (or pass a scale: 1, 2 or 4) and
keeps it on the device; the texture is yours to `Destroy`. `GetPromos()` gives all of them,
`GetLink("rateThisAppURL")` one of the app's links, and `PromosChanged` tells you when new ones arrive.

The promos are those for the store the build is sold in: by default the App Store on iOS and macOS, Google Play on
Android and Meta on Quest. For a build sold elsewhere, set `Store` (`appstore`, `googleplay`, `amazon`, `samsung`,
`meta`, `steam` or `other`):

```csharp
// An Android build for the Amazon Appstore
ChartScout.Init("csa_...", new ChartScoutOptions { Store = "amazon" });
```

## Crashes and errors

Unhandled exceptions are reported on their own, and so is an app that ended while in the foreground without
closing (a native crash, the system ending it for memory, or a freeze). To report something your app caught:

```csharp
try { LoadSave(); }
catch (Exception e) { ChartScout.ReportError(e); }

ChartScout.ReportError("Save file was empty");
ChartScout.ReportError(e, fatal: true); // the app can't go on
```

## Sending

ChartScout sends once when a session starts (the app starts, or comes back after 30 minutes or more), when it goes to the background if there is something new, and when
it crashes. Everything is saved on the device first and kept until ChartScout has it, so nothing is lost offline.
`ChartScout.Flush()` sends now, but you rarely need it. No call ever throws into your app.

What's waiting is kept in `Application.persistentDataPath/ChartScout/<ChartScout ID>/` (development runs in its `dev`
folder), so two apps with the same company and product names never mix their counts. Data kept by SDKs before 1.1.0
straight in `ChartScout/` moves into the ChartScout ID's folder on its first real run, so players aren't counted as new
installs again.

## What it collects

- **Usage, per day and app version:** whether the device was active that day, week and month, whether it is a new
  install, days since it was installed, sessions, seconds in the foreground, counts of your events, and how often
  each promo was shown and tapped.
- **Sessions:** for each, a random ID, when it started, the app and OS version, seconds in the foreground, and its
  events in order with the seconds since it started (the first 500; later ones are only counted).
- **Crashes and errors:** when, the app version, the exception type, message and stack trace, the session it happened
  in and the last 20 event names before it.
- **The device:** platform, type (phone, tablet, headset...), OS version and model, and the store the build is sold in.

A session's ID is made when the session starts, from nothing about the device, and thrown away with it. It only puts
that session's pieces together.

What it doesn't collect: no device ID, advertising ID, install ID or user ID, and no location. The IP address is not
kept. Don't put personal
data in event names or error messages.

**Kids-safe apps send less:** mark the app kids-safe on its page in ChartScout and the SDK sends no device model
(only the type of device), and no event trail or session ID with a crash, and ChartScout keeps no country for it. Usage
and session records are sent for kids-safe apps too. Until the SDK has heard from ChartScout it behaves as
kids-safe.

## Store privacy forms

What to declare for ChartScout (add whatever your app collects itself):

- **App Store privacy label:** Crash Data and Product Interaction, for Analytics. Not linked to the user, not used
  for tracking.
- **Google Play data safety:** Crash logs (App info and performance) and App interactions (App activity), for
  Analytics. Collected, not shared, encrypted in transit; none of it is tied to a user or used for tracking.

**Apple privacy manifest:** the package carries one (`Runtime/Plugins/iOS/PrivacyInfo.xcprivacy`): no tracking,
Crash Data and Product Interaction, not linked, for Analytics, and no required-reason APIs. If your Unity version
doesn't copy a package's manifest into the Xcode project, add those two collected data types to your app's own
`Assets/Plugins/PrivacyInfo.xcprivacy`.

## Development

`Tests~` (Unity ignores it) builds the Runtime sources against small UnityEngine stand-ins and tests the parts
that don't need Unity:

```
dotnet run --project Tests~/ChartScout.Tests
```

## License

MIT. See [LICENSE](LICENSE).
