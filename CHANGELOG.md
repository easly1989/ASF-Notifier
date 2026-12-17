# Changelog

## Unreleased

- Breaking: the settings are read only from `config/plugins/ASFNotifier.json`, with or without ASF-PluginConfig installed. The `ASFNotifier` key of `ASF.json` and of the bot configs is no longer used as a fallback; one left there logs a warning and is ignored. Move its content under `global` (or `bots.<name>`) in the file. The README's configuration section and Quick start describe the file.

## 2.0.0.0

- Breaking: ASF 6 is no longer supported. The plugin is built against ASF 7.0.0.12 and the .NET 11 SDK; its callbacks take the `CancellationToken` ASF 7 passes, and `!notifytest` access checks use `EBotUserAccess`.
- Fixed: the embedded `config.schema.json` used `additionalProperties`, which ASF-PluginConfig does not accept, so the host ignored the schema and showed no form for this plugin. A test now checks every keyword of the schema against the list the host accepts.
- The README opens with the plugin icon and shows the settings as the forms ASF-PluginConfig builds.

## 1.2.0.0

- Settings can be kept in `config/plugins/ASFNotifier.json` (ASF-PluginConfig storage standard v1, `formatVersion: 1`). A scope in the file replaces the legacy `ASFNotifier` key of `ASF.json` or of the bot config whole; errors log and fall back to the legacy keys, and a legacy key that is ignored logs a warning.
- The plugin embeds a JSON Schema (`config.schema.json`) so a settings editor can build a form.
- The token and the command users stay in the environment; the environment token wins.

Earlier versions are listed on the [releases page](https://github.com/easly1989/ASF-Notifier/releases).
