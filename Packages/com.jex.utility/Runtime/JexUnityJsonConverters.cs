using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Jex.Utility.Save
{
    internal static class JexUnityJsonConverters
    {
        private static JsonSerializer CreateSerializer(JsonSerializerSettings userSettings)
        {
            var serializer = JsonSerializer.Create(userSettings);
            serializer.Converters.Add(UnityValueTypeConverter.Instance);
            return serializer;
        }

        internal static string Serialize(object value, JsonSerializerSettings userSettings)
        {
            var serializer = CreateSerializer(userSettings);
            serializer.Formatting = Formatting.None;
            using var stringWriter = new StringWriter(CultureInfo.InvariantCulture);
            using var jsonWriter = new JsonTextWriter(stringWriter)
            {
                Formatting = Formatting.None
            };
            serializer.Serialize(jsonWriter, value);
            jsonWriter.Flush();
            return stringWriter.ToString();
        }

        internal static T Deserialize<T>(string raw, JsonSerializerSettings userSettings)
        {
            var serializer = CreateSerializer(userSettings);
            serializer.CheckAdditionalContent = true;
            using var stringReader = new StringReader(raw);
            using var jsonReader = new JsonTextReader(stringReader);
            return serializer.Deserialize<T>(jsonReader);
        }

        internal static JToken ToToken(object value, JsonSerializerSettings userSettings)
        {
            var serializer = CreateSerializer(userSettings);
            return JToken.FromObject(value, serializer);
        }

        internal static T FromToken<T>(JToken token, JsonSerializerSettings userSettings)
        {
            var serializer = CreateSerializer(userSettings);
            return token.ToObject<T>(serializer);
        }

        private sealed class UnityValueTypeConverter : JsonConverter
        {
            internal static readonly UnityValueTypeConverter Instance = new();

            public override bool CanConvert(Type objectType)
            {
                var targetType = Nullable.GetUnderlyingType(objectType) ?? objectType;
                return targetType == typeof(Vector2)
                       || targetType == typeof(Vector3)
                       || targetType == typeof(Vector4)
                       || targetType == typeof(Quaternion)
                       || targetType == typeof(Color)
                       || targetType == typeof(Color32);
            }

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                if (value == null)
                {
                    writer.WriteNull();
                    return;
                }

                switch (value)
                {
                    case Vector2 v:
                        WriteFloats(writer, "x", v.x, "y", v.y);
                        break;
                    case Vector3 v:
                        WriteFloats(writer, "x", v.x, "y", v.y, "z", v.z);
                        break;
                    case Vector4 v:
                        WriteFloats(writer, "x", v.x, "y", v.y, "z", v.z, "w", v.w);
                        break;
                    case Quaternion q:
                        WriteFloats(writer, "x", q.x, "y", q.y, "z", q.z, "w", q.w);
                        break;
                    case Color c:
                        WriteFloats(writer, "r", c.r, "g", c.g, "b", c.b, "a", c.a);
                        break;
                    case Color32 c:
                        writer.WriteStartObject();
                        writer.WritePropertyName("r");
                        writer.WriteValue(c.r);
                        writer.WritePropertyName("g");
                        writer.WriteValue(c.g);
                        writer.WritePropertyName("b");
                        writer.WriteValue(c.b);
                        writer.WritePropertyName("a");
                        writer.WriteValue(c.a);
                        writer.WriteEndObject();
                        break;
                    default:
                        throw new JsonSerializationException($"Unsupported Unity type '{value.GetType().Name}'.");
                }
            }

            public override object ReadJson(
                JsonReader reader,
                Type objectType,
                object existingValue,
                JsonSerializer serializer)
            {
                var targetType = Nullable.GetUnderlyingType(objectType) ?? objectType;
                if (reader.TokenType == JsonToken.Null)
                {
                    if (targetType != objectType) return null;
                    throw new JsonSerializationException($"Cannot convert null to {targetType.Name}.");
                }

                if (reader.TokenType != JsonToken.StartObject)
                    throw new JsonSerializationException($"Expected JSON object for {targetType.Name}.");

                var obj = JObject.Load(reader);
                var name = targetType.Name;

                if (targetType == typeof(Vector2))
                    return new Vector2(ReadFloat(obj, "x", name), ReadFloat(obj, "y", name));

                if (targetType == typeof(Vector3))
                    return new Vector3(ReadFloat(obj, "x", name), ReadFloat(obj, "y", name), ReadFloat(obj, "z", name));

                if (targetType == typeof(Vector4))
                    return new Vector4(
                        ReadFloat(obj, "x", name),
                        ReadFloat(obj, "y", name),
                        ReadFloat(obj, "z", name),
                        ReadFloat(obj, "w", name));

                if (targetType == typeof(Quaternion))
                    return new Quaternion(
                        ReadFloat(obj, "x", name),
                        ReadFloat(obj, "y", name),
                        ReadFloat(obj, "z", name),
                        ReadFloat(obj, "w", name));

                if (targetType == typeof(Color))
                    return new Color(
                        ReadFloat(obj, "r", name),
                        ReadFloat(obj, "g", name),
                        ReadFloat(obj, "b", name),
                        ReadFloat(obj, "a", name));

                if (targetType == typeof(Color32))
                    return new Color32(
                        ReadByte(obj, "r", name),
                        ReadByte(obj, "g", name),
                        ReadByte(obj, "b", name),
                        ReadByte(obj, "a", name));

                throw new JsonSerializationException($"Unsupported Unity type '{name}'.");
            }

            private static void WriteFloats(JsonWriter writer, string k0, float v0, string k1, float v1)
            {
                writer.WriteStartObject();
                writer.WritePropertyName(k0);
                writer.WriteValue(v0);
                writer.WritePropertyName(k1);
                writer.WriteValue(v1);
                writer.WriteEndObject();
            }

            private static void WriteFloats(JsonWriter writer, string k0, float v0, string k1, float v1, string k2,
                float v2)
            {
                writer.WriteStartObject();
                writer.WritePropertyName(k0);
                writer.WriteValue(v0);
                writer.WritePropertyName(k1);
                writer.WriteValue(v1);
                writer.WritePropertyName(k2);
                writer.WriteValue(v2);
                writer.WriteEndObject();
            }

            private static void WriteFloats(JsonWriter writer, string k0, float v0, string k1, float v1, string k2,
                float v2, string k3, float v3)
            {
                writer.WriteStartObject();
                writer.WritePropertyName(k0);
                writer.WriteValue(v0);
                writer.WritePropertyName(k1);
                writer.WriteValue(v1);
                writer.WritePropertyName(k2);
                writer.WriteValue(v2);
                writer.WritePropertyName(k3);
                writer.WriteValue(v3);
                writer.WriteEndObject();
            }

            private static float ReadFloat(JObject obj, string prop, string typeName)
            {
                if (!obj.TryGetValue(prop, StringComparison.Ordinal, out var token)) return 0f;
                if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)
                    throw new JsonSerializationException($"Expected numeric value for '{prop}' in {typeName}.");

                return token.Value<float>();
            }

            private static byte ReadByte(JObject obj, string prop, string typeName)
            {
                if (!obj.TryGetValue(prop, StringComparison.Ordinal, out var token)) return 0;
                if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)
                    throw new JsonSerializationException($"Expected numeric value for '{prop}' in {typeName}.");

                return Convert.ToByte(token.Value<double>(), CultureInfo.InvariantCulture);
            }
        }
    }
}
