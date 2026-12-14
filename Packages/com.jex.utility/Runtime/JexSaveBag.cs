using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Jex.Utility.Logging;
using UnityEngine.Scripting;

namespace Jex.Utility.Save
{
    [JsonConverter(typeof(JexSaveBagConverter))]
    public sealed class JexSaveBag
    {
        private readonly Dictionary<string, JToken> _entries = new(StringComparer.Ordinal);

        public int Count => _entries.Count;

        public bool HasKey(string key)
        {
            return IsValidKey(key) && _entries.ContainsKey(key);
        }

        public void GetKeys(List<string> destination)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));

            destination.Clear();
            foreach (var key in _entries.Keys)
                destination.Add(key);
        }

        public bool TryGet<T>(string key, out T value)
        {
            value = default;

            if (!IsValidKey(key))
            {
                JexLog.Error(JexSaveManager.LogTag, $"Invalid save key '{key}'.");
                return false;
            }

            if (JexSaveManager.IsUnityObjectType<T>())
            {
                JexLog.Error(JexSaveManager.LogTag,
                    $"Cannot read UnityEngine.Object type '{typeof(T).Name}' for key '{key}'.");
                return false;
            }

            if (!_entries.TryGetValue(key, out var token))
                return false;

            if (token == null || token.Type == JTokenType.Null)
            {
                JexLog.Warning(JexSaveManager.LogTag, $"Save entry '{key}' is null.");
                return false;
            }

            try
            {
                var result = JexUnityJsonConverters.FromToken<T>(token, JexSaveManager.UserJsonSettings);
                if (result == null)
                {
                    JexLog.Warning(JexSaveManager.LogTag, $"Save entry '{key}' deserialized to null.");
                    return false;
                }

                value = result;
                return true;
            }
            catch (Exception ex)
            {
                JexLog.Warning(JexSaveManager.LogTag, $"Failed to deserialize save entry '{key}': {ex.Message}");
                return false;
            }
        }

        public T Get<T>(string key, T defaultValue = default)
        {
            return TryGet<T>(key, out var value) ? value : defaultValue;
        }

        public bool Set<T>(string key, T value)
        {
            if (!IsValidKey(key))
            {
                JexLog.Error(JexSaveManager.LogTag, $"Invalid save key '{key}'.");
                return false;
            }

            if (JexSaveManager.IsUnityObject(value))
            {
                JexLog.Error(JexSaveManager.LogTag, $"Cannot save UnityEngine.Object for key '{key}'.");
                return false;
            }

            if (value == null)
            {
                JexLog.Error(JexSaveManager.LogTag, $"Cannot set null value for key '{key}'; use Remove instead.");
                return false;
            }

            try
            {
                _entries[key] = JexUnityJsonConverters.ToToken(value, JexSaveManager.UserJsonSettings);
                return true;
            }
            catch (Exception ex)
            {
                JexLog.Exception(ex);
                return false;
            }
        }

        public bool Remove(string key)
        {
            return IsValidKey(key) && _entries.Remove(key);
        }

        public void Clear()
        {
            _entries.Clear();
        }

        private static bool IsValidKey(string key)
        {
            return !string.IsNullOrWhiteSpace(key) && key.Trim() == key;
        }

        [Preserve]
        private sealed class JexSaveBagConverter : JsonConverter<JexSaveBag>
        {
            public override void WriteJson(JsonWriter writer, JexSaveBag value, JsonSerializer serializer)
            {
                if (value == null)
                {
                    writer.WriteNull();
                    return;
                }

                writer.WriteStartObject();
                foreach (var entry in value._entries)
                {
                    writer.WritePropertyName(entry.Key);
                    entry.Value.WriteTo(writer);
                }

                writer.WriteEndObject();
            }

            public override JexSaveBag ReadJson(
                JsonReader reader,
                Type objectType,
                JexSaveBag existingValue,
                bool hasExistingValue,
                JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null)
                    return null;

                if (reader.TokenType != JsonToken.StartObject)
                    throw new JsonSerializationException("Expected JSON object for JexSaveBag.");

                var previousDateHandling = reader.DateParseHandling;
                reader.DateParseHandling = DateParseHandling.None;
                try
                {
                    var obj = JObject.Load(reader);
                    var bag = new JexSaveBag();
                    foreach (var prop in obj.Properties())
                    {
                        if (!IsValidKey(prop.Name))
                            throw new JsonSerializationException($"Invalid save key '{prop.Name}'.");

                        bag._entries[prop.Name] = prop.Value;
                    }

                    return bag;
                }
                finally
                {
                    reader.DateParseHandling = previousDateHandling;
                }
            }
        }
    }
}
