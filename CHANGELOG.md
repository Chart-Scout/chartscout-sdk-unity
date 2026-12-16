# Changelog

## [1.2.0] - 2026-12-16

Session records and the type of device, following the additions of 2026-12-16 to version 1 of the ChartScout SDK
protocol. Nothing to change in your app; data waiting from 1.1.0 is kept.

- Each session is sent as a record of its own: a random ID, when it started, the app and OS version, seconds in the
  foreground, how many events, and the first 500 events with the seconds since it started. The ID is made when the
  session starts, from nothing about the device, and thrown away with it. Sent for kids-safe apps too. At most 20
  sessions wait on the device (the oldest go).
- The type of device (phone, tablet, headset, TV, computer or other) is sent with every request, for kids-safe apps
  too; the exact model still never is for those.
- Coming back after 30 minutes or more in the background now sends at once, like an app start.
- Crashes carry the ID of the session they happened in, never for kids-safe apps.

## [1.1.0] - 2026-12-12

Cross-promotion, following the additions of 2026-12-12 to version 1 of the ChartScout SDK protocol.

- `ChartScoutOptions.Store`: where this build is sold (`appstore`, `googleplay`, `amazon`, `samsung`, `meta`, `steam`,
  `other`), sent on every request. By default `appstore` on iOS and macOS, `googleplay` on Android, `meta` on Meta
  Quest, `other` elsewhere; in the Editor it follows the build target. An unknown value is ignored.
- The app's promos and links come with each answer and are kept on the device with the settings, ready at once on the
  next start and offline: `GetPromos`, `PickPromo` (random by weight), `PromoImageUrl`, `GetLink` and the
  `PromosChanged` event.
- `LoadPromoImage`: downloads a promo's image for the screen (or a given scale) and keeps it in the app's cache
  folder (`Application.temporaryCachePath`), out of the iCloud backup on iOS.
- `PromoShown` and `PromoTapped` count each promo per day (at most 20 promos a day). The SDK never opens a link: the
  app opens it, after its parental gate in a kids app.
- Needs Unity's built-in UnityWebRequestTexture module (added as a dependency).

PC VR and storage:

- On desktop, losing window focus no longer counts as going to the background while an XR headset is in use (in PC
  VR the desktop window often never has focus, so play time was undercounted and unexpected closes went
  unreported). Needs Unity's built-in VR module (added as a dependency).
- `ChartScoutOptions.IgnoreWindowFocus` and `ChartScout.SetForeground(bool)`: ignore window focus and say yourself
  when the app goes to the background and comes back, for example from an OpenXR session's focus.
- Stored data is kept per ChartScout ID, in `persistentDataPath/ChartScout/<ChartScout ID>/`, and development runs (the Editor,
  `Development`) keep theirs in its `dev` folder: apps with the same company and product names no longer share
  counts, and test runs no longer use up a device's "new install" or "active today". Data from earlier SDKs moves
  into the ChartScout ID's folder on its first real run. Promo images are cached per ChartScout ID too.

## [1.0.1] - 2026-12-11

- An Apple privacy manifest (`Runtime/Plugins/iOS/PrivacyInfo.xcprivacy`): no tracking; crash data and product
  interaction, not linked to the user, for analytics. The SDK's own code calls none of Apple's required-reason APIs.

## [1.0.0] - 2026-12-11

First release, following version 1 of the ChartScout SDK protocol.

- `ChartScout.Init(appId, options)`: starts the SDK; safe to call twice.
- Usage counts per day and app version: active devices (day, week, month), new installs, days since install,
  sessions and foreground time.
- `ChartScout.Track(name)`: counts your app's own events.
- Crash reports: unhandled exceptions, `ChartScout.ReportError`, and apps that ended in the foreground unseen.
- Remote settings: `GetBool`, `GetNumber`, `GetString`, `GetJson` and the `SettingsChanged` event.
- Kids-safe apps send no device model and no event trail.
- Editor sessions, and builds marked with `ChartScoutOptions.Development`, are sent as development: ChartScout
  answers but keeps no usage or crashes from them.
- Everything is saved on the device first and sent when ChartScout can be reached.
