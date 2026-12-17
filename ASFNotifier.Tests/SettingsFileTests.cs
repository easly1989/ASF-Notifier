using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASFNotifier.Tests;

#pragma warning disable CA1812 // MSTest uses this class during runtime
[TestClass]
internal sealed class SettingsFileTests {
	private const string FileSecret = "syt_FILE_SECRET_1111";
	private const string LegacySecret = "syt_LEGACY_SECRET_2222";

	private static string FileJson(string global = "{\"Matrix\": {\"HomeserverUrl\": \"https://file.example.org\", \"RoomId\": \"!file:example.org\"}}", string bots = "{\"bot1\": {\"Enabled\": false}}") =>
		"{\"formatVersion\": 1, \"global\": " + global + ", \"bots\": " + bots + "}";

	private static Dictionary<string, JsonElement> Legacy(string json = "{\"ASFNotifier\": {\"Matrix\": {\"HomeserverUrl\": \"https://legacy.example.org\", \"AccessToken\": \"" + LegacySecret + "\"}}, \"Other\": 1}") =>
		JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? throw new InvalidOperationException(nameof(json));

	private static string? Homeserver(IReadOnlyDictionary<string, JsonElement>? properties) =>
		properties?["ASFNotifier"].GetProperty("Matrix").GetProperty("HomeserverUrl").GetString();

	private static string WriteTemp(byte[] content) {
		string directory = Directory.CreateTempSubdirectory("asfnotifier-settings").FullName;
		string path = Path.Combine(directory, "ASFNotifier.json");
		File.WriteAllBytes(path, content);

		return path;
	}

	private static string WriteTemp(string content) => WriteTemp(Encoding.UTF8.GetBytes(content));

	private static IReadOnlyDictionary<string, JsonElement>? Resolve(string path, IReadOnlyDictionary<string, JsonElement>? legacy, string? bot, FakeLog log, out bool fromFile) {
		try {
			return SettingsFile.Resolve(path, legacy, bot, log, out fromFile);
		} finally {
			Directory.Delete(Path.GetDirectoryName(path)!, true);
		}
	}

	[TestMethod]
	internal void MissingFileGivesNothingSilently() {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = SettingsFile.Resolve(Path.Combine(Path.GetTempPath(), "asfnotifier-missing", "ASFNotifier.json"), null, null, log, out bool fromFile);

		Assert.IsFalse(fromFile);
		Assert.IsNull(result);
		Assert.IsEmpty(log.All.ToList());
	}

	[TestMethod]
	internal void EmptyFileGivesNothing() {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = Resolve(WriteTemp(""), null, null, log, out bool fromFile);

		Assert.IsFalse(fromFile);
		Assert.IsNull(result);
		Assert.IsEmpty(log.Errors);
	}

	[TestMethod]
	internal void ByteOrderMarkIsAccepted() {
		FakeLog log = new();
		byte[] json = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(FileJson())];

		IReadOnlyDictionary<string, JsonElement>? result = Resolve(WriteTemp(json), null, null, log, out bool fromFile);

		Assert.IsTrue(fromFile);
		Assert.AreEqual("https://file.example.org", Homeserver(result));
		Assert.IsEmpty(log.Errors);
	}

	[TestMethod]
	[DataRow("{\"formatVersion\": 2, \"global\": {}}")]
	[DataRow("{\"global\": {}}")]
	[DataRow("{\"formatVersion\": \"1\", \"global\": {}}")]
	[DataRow("[1]")]
	internal void UnknownFormatVersionLogsAndGivesNothing(string content) {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = Resolve(WriteTemp(content), null, null, log, out bool fromFile);

		Assert.IsFalse(fromFile);
		Assert.IsNull(result);
		Assert.HasCount(1, log.Errors);
	}

	[TestMethod]
	internal void BadJsonLogsAndGivesNothingWithoutLeakingContent() {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = Resolve(WriteTemp("{\"formatVersion\": 1, \"global\": {\"Matrix\": {\"AccessToken\": \"" + FileSecret + "\" oops"), null, null, log, out bool fromFile);

		Assert.IsFalse(fromFile);
		Assert.IsNull(result);
		Assert.HasCount(1, log.Errors);
		Assert.DoesNotContain(FileSecret, string.Join('\n', log.All), StringComparison.Ordinal);
	}

	[TestMethod]
	internal void GlobalScopeIsTheOnlySourceAndOtherAsfKeysAreDropped() {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = Resolve(WriteTemp(FileJson()), Legacy(), null, log, out bool fromFile);

		Assert.IsTrue(fromFile);
		Assert.IsNotNull(result);
		Assert.AreEqual("https://file.example.org", Homeserver(result));
		Assert.HasCount(1, result);
	}

	[TestMethod]
	internal void BotScopeReadsOnlyThatBot() {
		string path = WriteTemp(FileJson());

		try {
			FakeLog log = new();

			IReadOnlyDictionary<string, JsonElement>? result = SettingsFile.Resolve(path, null, "bot1", log, out bool fromFile);

			Assert.IsTrue(fromFile);
			Assert.IsNotNull(result);
			Assert.IsFalse(result["ASFNotifier"].GetProperty("Enabled").GetBoolean());
			Assert.IsEmpty(log.Warnings);

			// A bot the file does not list, and a bot scope never reads the global part
			IReadOnlyDictionary<string, JsonElement>? other = SettingsFile.Resolve(path, null, "bot2", log, out bool otherFromFile);

			Assert.IsFalse(otherFromFile);
			Assert.IsNull(other);
		} finally {
			Directory.Delete(Path.GetDirectoryName(path)!, true);
		}
	}

	[TestMethod]
	internal void MissingScopeGivesNothing() {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = Resolve(WriteTemp("{\"formatVersion\": 1}"), null, null, log, out bool fromFile);

		Assert.IsFalse(fromFile);
		Assert.IsNull(result);
		Assert.IsEmpty(log.All.ToList());
	}

	[TestMethod]
	internal void FileWithoutAsfJsonKeyDoesNotWarn() {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = Resolve(WriteTemp(FileJson()), null, null, log, out bool fromFile);

		Assert.IsTrue(fromFile);
		Assert.AreEqual("https://file.example.org", Homeserver(result));
		Assert.IsEmpty(log.All.ToList());
	}

	[TestMethod]
	internal void AsfJsonKeyIsIgnoredEvenWithoutAFileAndWarnsWithoutSecretValues() {
		FakeLog log = new();

		IReadOnlyDictionary<string, JsonElement>? result = SettingsFile.Resolve(Path.Combine(Path.GetTempPath(), "asfnotifier-missing", "ASFNotifier.json"), Legacy(), null, log, out bool fromFile);

		Assert.IsFalse(fromFile);
		Assert.IsNull(result);
		Assert.HasCount(1, log.Warnings);
		Assert.Contains("ignored", log.Warnings[0], StringComparison.Ordinal);
		Assert.DoesNotContain(LegacySecret, string.Join('\n', log.All), StringComparison.Ordinal);
	}

	[TestMethod]
	internal void ParseOfTheFileDoesNotWarnAboutIpcExposure() {
		FakeLog log = new();
		Dictionary<string, JsonElement> properties = Legacy("{\"ASFNotifier\": {\"Matrix\": {\"HomeserverUrl\": \"" + TestData.Homeserver + "\", \"RoomId\": \"" + TestData.RoomId + "\", \"AccessToken\": \"" + FileSecret + "\"}}}");

		NotifierSettings settings = NotifierSettings.Parse(properties, null, log);

		Assert.IsTrue(settings.IsConfigured);
		Assert.AreEqual(FileSecret, settings.AccessToken);
		Assert.IsEmpty(log.Warnings);
		Assert.DoesNotContain(FileSecret, string.Join('\n', log.All), StringComparison.Ordinal);
	}

	[TestMethod]
	internal void EnvironmentTokenWinsOverFileToken() {
		Dictionary<string, JsonElement> properties = Legacy("{\"ASFNotifier\": {\"Matrix\": {\"HomeserverUrl\": \"" + TestData.Homeserver + "\", \"RoomId\": \"" + TestData.RoomId + "\", \"AccessToken\": \"" + FileSecret + "\"}}}");

		NotifierSettings settings = NotifierSettings.Parse(properties, TestData.Token, new FakeLog());

		Assert.AreEqual(TestData.Token, settings.AccessToken);
	}

	[TestMethod]
	internal void SchemaEventsMatchConfigurableKinds() {
		using Stream stream = typeof(NotifierSettings).Assembly.GetManifestResourceStream("ASFNotifier.config.schema.json") ?? throw new InvalidOperationException("Schema resource not embedded");
		using JsonDocument schema = JsonDocument.Parse(stream);
		JsonElement root = schema.RootElement;

		Assert.AreEqual("ASFNotifier", root.GetProperty("configKey").GetString());
		Assert.AreEqual("file", root.GetProperty("storage").GetString());
		Assert.AreEqual(1, root.GetProperty("formatVersion").GetInt32());
		Assert.AreEqual("restart", root.GetProperty("reload").GetString());

		string[] expectedGlobal = [.. NotifierSettings.ConfigurableKinds.Keys.Order(StringComparer.Ordinal)];
		string[] expectedBot = [.. expectedGlobal.Where(static name => name != nameof(NotificationKind.AsfUpdated))];

		JsonElement global = root.GetProperty("global").GetProperty("properties");
		JsonElement bot = root.GetProperty("bot").GetProperty("properties");

		CollectionAssert.AreEqual(expectedGlobal, global.GetProperty("Events").GetProperty("properties").EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal).ToArray());
		CollectionAssert.AreEqual(expectedBot, bot.GetProperty("Events").GetProperty("properties").EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal).ToArray());
		Assert.IsTrue(global.GetProperty("Matrix").GetProperty("properties").GetProperty("AccessToken").GetProperty("writeOnly").GetBoolean());

		// Booleans carry no default, so the plugin default of section 6 stays authoritative
		foreach (JsonProperty property in global.GetProperty("Events").GetProperty("properties").EnumerateObject().Concat(bot.GetProperty("Events").GetProperty("properties").EnumerateObject())) {
			Assert.IsFalse(property.Value.TryGetProperty("default", out _), property.Name);
		}
	}

	// ASF-PluginConfig ignores a whole schema that uses a keyword it does not know (host README, "the schema contract")
	private static readonly string[] HostKeywords = ["type", "title", "description", "default", "enum", "minimum", "maximum", "format", "writeOnly", "properties", "required", "items"];

	[TestMethod]
	internal void SchemaUsesOnlyKeywordsTheHostKnows() {
		using Stream stream = typeof(NotifierSettings).Assembly.GetManifestResourceStream("ASFNotifier.config.schema.json") ?? throw new InvalidOperationException("Schema resource not embedded");
		using JsonDocument schema = JsonDocument.Parse(stream);
		JsonElement root = schema.RootElement;

		foreach (string part in (string[]) ["global", "bot"]) {
			CheckKeywords(root.GetProperty(part), part);
		}
	}

	private static void CheckKeywords(JsonElement node, string path) {
		foreach (JsonProperty keyword in node.EnumerateObject()) {
			CollectionAssert.Contains(HostKeywords, keyword.Name, $"{path}: unsupported keyword '{keyword.Name}'");

			if (keyword.Name == "properties") {
				foreach (JsonProperty child in keyword.Value.EnumerateObject()) {
					CheckKeywords(child.Value, $"{path}.{child.Name}");
				}
			}
		}
	}
}
