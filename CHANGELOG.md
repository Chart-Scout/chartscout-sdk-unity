# Changelog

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
