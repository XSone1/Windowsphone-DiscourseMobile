using System;
using System.Collections.Generic;
using Windows.Data.Json;

namespace DiscourseMobile.Models
{
    public static class JsonHelper
    {
        public static JsonObject TryParseObject(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }
            JsonObject obj;
            if (JsonObject.TryParse(json, out obj))
            {
                return obj;
            }
            return null;
        }

        public static string GetString(JsonObject obj, string key, string fallback = "")
        {
            if (obj == null || !obj.ContainsKey(key))
            {
                return fallback;
            }
            IJsonValue val = obj[key];
            if (val == null || val.ValueType == JsonValueType.Null)
            {
                return fallback;
            }
            if (val.ValueType == JsonValueType.String)
            {
                return val.GetString();
            }
            if (val.ValueType == JsonValueType.Number)
            {
                return val.GetNumber().ToString();
            }
            if (val.ValueType == JsonValueType.Boolean)
            {
                return val.GetBoolean() ? "true" : "false";
            }
            return fallback;
        }

        public static int GetInt(JsonObject obj, string key, int fallback = 0)
        {
            if (obj == null || !obj.ContainsKey(key))
            {
                return fallback;
            }
            IJsonValue val = obj[key];
            if (val == null || val.ValueType == JsonValueType.Null)
            {
                return fallback;
            }
            if (val.ValueType == JsonValueType.Number)
            {
                return (int)val.GetNumber();
            }
            if (val.ValueType == JsonValueType.String)
            {
                int parsed;
                if (int.TryParse(val.GetString(), out parsed))
                {
                    return parsed;
                }
            }
            return fallback;
        }

        public static bool GetBool(JsonObject obj, string key, bool fallback = false)
        {
            if (obj == null || !obj.ContainsKey(key))
            {
                return fallback;
            }
            IJsonValue val = obj[key];
            if (val == null || val.ValueType == JsonValueType.Null)
            {
                return fallback;
            }
            if (val.ValueType == JsonValueType.Boolean)
            {
                return val.GetBoolean();
            }
            if (val.ValueType == JsonValueType.String)
            {
                bool parsed;
                if (bool.TryParse(val.GetString(), out parsed))
                {
                    return parsed;
                }
            }
            return fallback;
        }

        public static JsonObject GetObject(JsonObject obj, string key)
        {
            if (obj == null || !obj.ContainsKey(key))
            {
                return null;
            }
            IJsonValue val = obj[key];
            if (val != null && val.ValueType == JsonValueType.Object)
            {
                return val.GetObject();
            }
            return null;
        }

        public static JsonArray GetArray(JsonObject obj, string key)
        {
            if (obj == null || !obj.ContainsKey(key))
            {
                return null;
            }
            IJsonValue val = obj[key];
            if (val != null && val.ValueType == JsonValueType.Array)
            {
                return val.GetArray();
            }
            return null;
        }

        public static List<string> GetStringList(JsonObject obj, string key)
        {
            var result = new List<string>();
            JsonArray arr = GetArray(obj, key);
            if (arr == null)
            {
                return result;
            }
            foreach (IJsonValue item in arr)
            {
                if (item != null && item.ValueType == JsonValueType.String)
                {
                    result.Add(item.GetString());
                }
            }
            return result;
        }

        public static List<int> GetIntList(JsonObject obj, string key)
        {
            var result = new List<int>();
            JsonArray arr = GetArray(obj, key);
            if (arr == null)
            {
                return result;
            }
            foreach (IJsonValue item in arr)
            {
                if (item != null && item.ValueType == JsonValueType.Number)
                {
                    result.Add((int)item.GetNumber());
                }
            }
            return result;
        }

        public static string FormatRelativeTime(string isoString)
        {
            if (string.IsNullOrWhiteSpace(isoString))
            {
                return "";
            }
            DateTimeOffset dt;
            if (!DateTimeOffset.TryParse(isoString, out dt))
            {
                return isoString;
            }
            TimeSpan span = DateTimeOffset.UtcNow - dt.ToUniversalTime();
            if (span.TotalSeconds < 60)
            {
                return "刚刚";
            }
            if (span.TotalMinutes < 60)
            {
                return ((int)span.TotalMinutes) + " 分钟前";
            }
            if (span.TotalHours < 24)
            {
                return ((int)span.TotalHours) + " 小时前";
            }
            if (span.TotalDays < 30)
            {
                return ((int)span.TotalDays) + " 天前";
            }
            return dt.ToLocalTime().ToString("yyyy-MM-dd");
        }
    }
}
