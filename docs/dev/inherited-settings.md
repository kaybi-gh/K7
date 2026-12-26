# Inherited settings

How a value of the server, an account or a kind of device wins over the others.

The video player, music player, playback policy and track selection settings have a default on the server that accounts override one setting at a time (`InheritedSettingsSections`, `IInheritedSettingsService` in `Server/Application/Common/Settings`). The effective set is a stack: built-in values, server, server for the library, account, account for the library. Each layer holds only what it decides.

- The JSON stored for an account (or a shared profile, for the playback policies) names its choices and nothing else. No row means no choice. Never deserialize it alone: missing settings would show the built-in values instead of the ones of the server. Go through the service.
- A choice is recorded because the account made it, not because it differs from the server. It stays when the server default becomes equal to it, until `FollowServer` or a reset.
- `PATCH /api/users/me/preferences/{section}` takes the changed settings (`SettingsPatchDto`). Client pages build it with `SettingsPatchBuilder` from the last saved form (`Save...Async` in `UserPreferencesServiceExtensions`). The `PUT` with a complete set stays for older apps: what differs from the effective set counts as chosen.
- `GET /api/users/me/preferences/overrides` lists the choices with what each one replaces, `GET /api/users/{id}/preferences/overrides` the same for an administrator (no write counterpart, on purpose). Pages cascade `SettingOverrides`; a `K7SettingRow` or `K7SettingBlock` with a `SettingId` then shows its mark.
- The interface settings (`InterfaceSettingNames`: language, theme, corners, media pages, players, cards, navigation, home) are saved by their own endpoints, most of them as a whole. The `interface` section only lists them with the others (`InterfaceChoicesReader`, `AppearanceChoices`) and gives them back: its `PATCH` takes `followServer` and refuses values. A row names its choice with `OverrideId`; a page that is personal as a whole shows a `SettingPageOverride`, and its choice carries in `Details` each setting that differs (`AppearanceDifferences`, `CustomNavDifferences`, `HomeLayoutDifferences`). Names an account gave are left out for administrators.
- `LinkedProperties` are recorded together (equalizer preset and bands).
- `InheritedSettingsMigrator` ran once on the complete copies of older versions (`ServerSettingKeys.UserSettingsStoreChoicesOnly`).
- To add a setting, add it to the DTO and to `InheritedSettingTexts` (name, page and format in the list of customized settings; a test fails without it). To add a section, add it to `InheritedSettingsSections.All`.

Music settings reach the player of a device at sign-in (`AudioPlayerSettingsApplier`, called by `MusicSessionPersistenceService`). The device keeps the last ones for offline starts. A change made on another device is not pushed: it is heard at the next start.

The equalizer, the preamp and the limiter are chosen per device (`DeviceSoundSettings`, stored under `PreferenceKeys.DEVICE_SOUND`), for every account of the device. They lie over the effective settings, so the server default, or what an account chose in an older version, stays the starting point until the device chooses. The music settings page writes them on the device and never sends them to the server.

Appearance has its own rule, by group (`MediaPagesOwn`, `AudioPlayerOwn`, ...).
