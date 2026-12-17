using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ArchiSteamFarm;

namespace ASFNotifier;

// config/plugins/ASFNotifier.json, the ASF-PluginConfig settings file (storage standard v1): { "formatVersion": 1, "global": { }, "bots": { "<bot>": { } } }.
// The only place the plugin reads its settings from, with or without ASF-PluginConfig installed. An ASFNotifier key left in
// ASF.json or in a bot's config is ignored
internal static class SettingsFile {
	internal const string ConfigKey = "ASFNotifier";

	private const int FormatVersion = 1;
	internal const string FileName = "ASFNotifier.json";

	private static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

	internal static string DefaultPath => Path.Combine(SharedInfo.ConfigDirectory, "plugins", FileName);

	// bot null is the global scope. The file's value for the scope under the ASFNotifier key, or null when the file has none.
	// ignored is what ASF handed to the plugin: only used to warn about a key that no longer counts. Never log a value
	internal static IReadOnlyDictionary<string, JsonElement>? Resolve(string path, IReadOnlyDictionary<string, JsonElement>? ignored, string? bot, INotifierLog log, out bool fromFile) {
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(log);

		if (ignored?.ContainsKey(ConfigKey) == true) {
			// ASF.json is served by GET /Api/ASF, so a leftover token there stays exposed
			log.Warning($"{(bot == null ? "ASF.json" : $"Bot {bot}: the bot config")} has an {ConfigKey} key; it is ignored, the settings live only in config/plugins/{FileName}. Move its content there and delete the key");
		}

		if (Read(path, bot, log) is not { } value) {
			fromFile = false;

			return null;
		}

		fromFile = true;

		return new Dictionary<string, JsonElement>(1, StringComparer.Ordinal) { [ConfigKey] = value };
	}

	private static JsonElement? Read(string path, string? bot, INotifierLog log) {
		try {
			if (!File.Exists(path)) {
				return null;
			}

			byte[] bytes = File.ReadAllBytes(path);

			if (bytes.Length == 0) {
				return null;
			}

			// Notepad saves a UTF-8 byte order mark, which JsonDocument refuses
			ReadOnlyMemory<byte> json = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>) [0xEF, 0xBB, 0xBF]) ? bytes.AsMemory(3) : bytes;

			using JsonDocument document = JsonDocument.Parse(json, Options);
			JsonElement root = document.RootElement;

			if ((root.ValueKind != JsonValueKind.Object) || !root.TryGetMember("formatVersion", out JsonElement version) || (version.ValueKind != JsonValueKind.Number) || (version.GetDouble() != FormatVersion)) {
				log.Error($"{FileName} has a format this plugin does not know (expected \"formatVersion\": {FormatVersion}), the plugin has no settings from it");

				return null;
			}

			JsonElement scope;

			if (bot == null) {
				if (!root.TryGetMember("global", out scope)) {
					return null;
				}
			} else if (!root.TryGetMember("bots", out JsonElement bots) || (bots.ValueKind != JsonValueKind.Object) || !bots.TryGetMember(bot, out scope)) {
				return null;
			}

			return scope.Clone();
		} catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) {
			// The message of a JsonException carries a position, never a value
			log.Error($"{FileName} could not be read ({e.GetType().Name}), the plugin has no settings from it");

			return null;
		}
	}
}
