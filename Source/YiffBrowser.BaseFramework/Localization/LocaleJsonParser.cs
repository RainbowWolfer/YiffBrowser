using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.IO;

namespace YiffBrowser.BaseFramework.Localization;

public sealed record ParsedLocalePack(
	LanguageMetadata Metadata,
	Dictionary<string, string> Entries
);

public static class LocaleJsonParser {
	public static ParsedLocalePack Parse(string json, string? fallbackCode = null, bool strict = false) {
		if (string.IsNullOrWhiteSpace(json)) {
			throw new InvalidDataException("Locale JSON content is empty.");
		}

		JObject root;
		using (StringReader sr = new(json))
		using (JsonTextReader reader = new(sr) { DateParseHandling = DateParseHandling.None }) {
			JToken token = JToken.Load(reader, new JsonLoadSettings {
				DuplicatePropertyNameHandling = strict ? DuplicatePropertyNameHandling.Error : DuplicatePropertyNameHandling.Replace,
			});
			root = token as JObject ?? throw new InvalidDataException("Locale JSON root must be an object.");
		}

		LanguageMetadata metadata = new();
		if (root.TryGetValue("$meta", StringComparison.Ordinal, out JToken? metaToken)) {
			if (metaToken is JObject metaObj) {
				metadata = metaObj.ToObject<LanguageMetadata>() ?? new LanguageMetadata();
			} else if (strict) {
				throw new InvalidDataException("'$meta' must be a JSON object.");
			}
		}

		if (string.IsNullOrWhiteSpace(metadata.Code)) {
			if (!string.IsNullOrWhiteSpace(fallbackCode)) {
				metadata.Code = fallbackCode;
			} else {
				throw new InvalidDataException("Locale JSON is missing '$meta.code'.");
			}
		}

		Dictionary<string, string> entries = new(StringComparer.Ordinal);
		FlattenObject(root, prefix: string.Empty, isRoot: true, entries, strict);
		return new ParsedLocalePack(metadata, entries);
	}

	private static void FlattenObject(
		JObject obj,
		string prefix,
		bool isRoot,
		Dictionary<string, string> target,
		bool strict
	) {
		foreach (JProperty property in obj.Properties()) {
			if (isRoot && string.Equals(property.Name, "$meta", StringComparison.Ordinal)) {
				continue;
			}

			string fullKey = prefix.Length == 0 ? property.Name : $"{prefix}.{property.Name}";
			if (property.Value is JObject childObj) {
				FlattenObject(childObj, fullKey, isRoot: false, target, strict);
			} else if (property.Value.Type == JTokenType.String) {
				string value = property.Value.Value<string>() ?? string.Empty;
				if (strict && string.IsNullOrWhiteSpace(value)) {
					throw new InvalidDataException($"Localization entry '{fullKey}' must not be empty or whitespace.");
				}
				if (strict && target.ContainsKey(fullKey)) {
					throw new InvalidDataException($"Duplicate flattened localization key '{fullKey}'.");
				}
				target[fullKey] = value;
			} else if (strict) {
				throw new InvalidDataException($"Localization entry '{fullKey}' must be a string or object, found {property.Value.Type}.");
			}
		}
	}
}
