using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiffViewer.Models;
using DiffViewer.Utility;
using DiffViewer.ViewModels;

namespace DiffViewer.Services;

/// <summary>Reads or updates persisted settings through the running-window command channel.</summary>
internal static class WindowSettingsCommand
{
    private static readonly NullabilityInfoContext Nullability = new();

    public static object Execute(string[] args, ISettingsService settings, MainViewModel? main)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(settings);

        if (args.Length < 2 || !string.Equals(args[0], "settings", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected: settings get [key] or settings set <key> <value>.", nameof(args));

        var operation = args[1];
        if (string.Equals(operation, "get", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length > 3)
                throw new ArgumentException("Expected: settings get [key].", nameof(args));

            var document = JsonNode.Parse(SettingsJsonSerializer.Serialize(settings.Current))!.AsObject();
            return args.Length == 2 ? document : GetSetting(document, args[2]);
        }

        if (string.Equals(operation, "set", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 4)
                throw new ArgumentException("Expected: settings set <key> <value>.", nameof(args));

            var currentJson = JsonNode.Parse(SettingsJsonSerializer.Serialize(settings.Current))!.AsObject();
            var key = ResolveKey(currentJson, args[2]);
            if (string.Equals(key, "schemaVersion", StringComparison.Ordinal))
                throw new ArgumentException("schemaVersion is read-only.", nameof(args));

            var property = FindProperty(key);
            var value = ParseValue(property, args[3]);
            NormalizeStructuredValue(property, value);
            var candidate = (JsonObject)currentJson.DeepClone();
            candidate[key] = value?.DeepClone();
            var updated = SettingsJsonSerializer.Deserialize(candidate);
            if (property.Name == nameof(AppSettings.WindowState) && candidate[key] is JsonObject windowState)
            {
                if (updated.WindowState is null || !HasBoolean(windowState, "isMaximized"))
                    throw InvalidValue(property.Name, args[3]);
            }
            else if (IsStructuredSetting(property))
            {
                var normalized = JsonNode.Parse(SettingsJsonSerializer.Serialize(updated))!.AsObject()[key];
                if (!JsonNode.DeepEquals(candidate[key], normalized))
                    throw InvalidValue(property.Name, args[3]);
            }
            settings.Update(current =>
            {
                var next = current with { };
                property.SetValue(next, property.GetValue(updated));
                return next;
            });

            if (main is not null && ReferenceEquals(main.SettingsService, settings) && key == "displayMode")
                main.FileList.DisplayMode = settings.Current.DisplayMode;

            var savedJson = JsonNode.Parse(SettingsJsonSerializer.Serialize(settings.Current))!.AsObject();
            return (object?)savedJson[key] ?? JsonSerializer.SerializeToElement<object?>(null);
        }

        throw new ArgumentException("Expected: settings get [key] or settings set <key> <value>.", nameof(args));
    }

    private static object GetSetting(JsonObject document, string requestedKey)
    {
        var key = ResolveKey(document, requestedKey);
        return (object?)document[key] ?? JsonSerializer.SerializeToElement<object?>(null);
    }

    private static string ResolveKey(JsonObject document, string requestedKey)
    {
        var match = document.Select(pair => pair.Key)
            .FirstOrDefault(key => string.Equals(key, requestedKey, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ArgumentException($"Unknown settings key '{requestedKey}'.", nameof(requestedKey));
    }

    private static PropertyInfo FindProperty(string jsonKey)
    {
        return typeof(AppSettings).GetProperty(jsonKey, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
            ?? throw new ArgumentException($"Unknown settings key '{jsonKey}'.", nameof(jsonKey));
    }

    private static JsonNode? ParseValue(PropertyInfo property, string rawValue)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type == typeof(string))
        {
            if (string.Equals(rawValue, "null", StringComparison.OrdinalIgnoreCase))
            {
                if (Nullability.Create(property).ReadState != NullabilityState.Nullable)
                    throw InvalidValue(property.Name, rawValue);
                return null;
            }

            try
            {
                if (JsonNode.Parse(rawValue) is JsonValue parsed && parsed.TryGetValue<string>(out var decoded))
                    return JsonValue.Create(decoded);
            }
            catch (JsonException)
            {
                // Plain strings are accepted without JSON quotes.
            }
            return JsonValue.Create(rawValue);
        }

        if (type.IsEnum)
        {
            var enumText = ReadText(rawValue);
            if (!Enum.TryParse(type, enumText, ignoreCase: true, out var parsedEnum)
                || parsedEnum is null || !Enum.IsDefined(type, parsedEnum))
                throw InvalidValue(property.Name, rawValue);
            return JsonValue.Create(parsedEnum.ToString());
        }

        if (type == typeof(bool))
        {
            if (!bool.TryParse(rawValue, out var parsedBool)) throw InvalidValue(property.Name, rawValue);
            return JsonValue.Create(parsedBool);
        }

        if (type == typeof(int))
        {
            if (!int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedInt))
                throw InvalidValue(property.Name, rawValue);
            if (property.Name == nameof(AppSettings.TabWidth))
                parsedInt = Math.Clamp(parsedInt, 1, 16);
            return JsonValue.Create(parsedInt);
        }

        if (type == typeof(long))
        {
            if (!long.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedLong))
                throw InvalidValue(property.Name, rawValue);
            if (property.Name == nameof(AppSettings.LargeFileThresholdBytes))
                parsedLong = Math.Clamp(parsedLong, 1L * 1024 * 1024, 2048L * 1024 * 1024);
            return JsonValue.Create(parsedLong);
        }

        if (type == typeof(double))
        {
            if (!double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDouble)
                || !double.IsFinite(parsedDouble))
                throw InvalidValue(property.Name, rawValue);
            if (property.Name == nameof(AppSettings.FontSize))
                parsedDouble = Math.Clamp(parsedDouble, 6.0, 72.0);
            if (property.Name == nameof(AppSettings.FileListPaneWidthPixels))
                parsedDouble = FileListLayout.ClampWidth(parsedDouble);
            return JsonValue.Create(parsedDouble);
        }

        if (string.Equals(rawValue, "null", StringComparison.OrdinalIgnoreCase)
            && Nullability.Create(property).ReadState == NullabilityState.Nullable)
            return null;

        try
        {
            return JsonNode.Parse(rawValue)
                ?? throw InvalidValue(property.Name, rawValue);
        }
        catch (JsonException)
        {
            throw InvalidValue(property.Name, rawValue);
        }
    }

    private static string ReadText(string rawValue)
    {
        try
        {
            if (JsonNode.Parse(rawValue) is JsonValue parsed && parsed.TryGetValue<string>(out var decoded))
                return decoded;
        }
        catch (JsonException)
        {
            // An unquoted enum name is the usual command form.
        }

        return rawValue;
    }

    private static bool IsStructuredSetting(PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return type == typeof(ColorSchemeChoice)
            || type == typeof(WindowStateSnapshot)
            || type == typeof(IReadOnlyList<string>)
            || type == typeof(IReadOnlyDictionary<RepoUrlKey, string>);
    }

    private static void NormalizeStructuredValue(PropertyInfo property, JsonNode? value)
    {
        if (property.PropertyType == typeof(ColorSchemeChoice) && value is JsonObject scheme
            && scheme["type"] is JsonValue typeValue && typeValue.TryGetValue<string>(out var schemeType)
            && string.Equals(schemeType, "preset", StringComparison.OrdinalIgnoreCase))
        {
            scheme["type"] = "preset";
            if (scheme["name"] is JsonValue nameValue && nameValue.TryGetValue<string>(out var name)
                && Enum.TryParse<ColorSchemePresetName>(name, true, out var preset)
                && Enum.IsDefined(preset))
                scheme["name"] = preset.ToString();
        }
        else if (property.PropertyType == typeof(ColorSchemeChoice) && value is JsonObject customScheme
            && customScheme["type"] is JsonValue customType
            && customType.TryGetValue<string>(out var customTypeName)
            && string.Equals(customTypeName, "custom", StringComparison.OrdinalIgnoreCase))
            customScheme["type"] = "custom";

        if (property.Name == nameof(AppSettings.WindowState) && value is JsonObject state)
        {
            if (!state.ContainsKey("isMaximized"))
                state["isMaximized"] = false;
        }
    }

    private static bool HasBoolean(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue<bool>(out _);

    private static ArgumentException InvalidValue(string property, string value) =>
        new($"Invalid value for setting '{property}': {value}");
}
