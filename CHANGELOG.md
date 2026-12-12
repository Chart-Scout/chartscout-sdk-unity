# Changelog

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
