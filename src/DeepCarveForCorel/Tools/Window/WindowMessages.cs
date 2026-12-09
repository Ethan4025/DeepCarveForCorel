using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>The Size and position block of a view (inches and degrees, relative to the anchor).</summary>
    internal sealed class WindowSize
    {
        public double? w, h, x, y, rot;
        public bool fromMiddle;
        public int anchor = WindowUnits.DefaultAnchor;
    }

    /// <summary>
    /// The messages the DeepCarve window's host sends to its page (build plan 4.2), as plain JSON objects. Pure: the
    /// self-test round-trips each one through Newtonsoft and checks the keys. Every number is rounded and never NaN.
    /// </summary>
    internal static class WindowMessages
    {
        public static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Include,
            FloatParseHandling = FloatParseHandling.Double,
        };

        /// <summary>{type:"view", seq, kind, foot, locked, lockedWhy, size, data} (the page keeps its own open tab per kind)</summary>
        public static JObject View(long seq, string kind, string foot, bool locked, string lockedWhy, WindowSize size, object data)
        {
            return new JObject
            {
                ["type"] = "view",
                ["seq"] = seq,
                ["kind"] = kind,
                ["foot"] = foot ?? "",
                ["locked"] = locked,
                ["lockedWhy"] = lockedWhy,
                ["size"] = size == null ? null : JObject.FromObject(new
                {
                    w = WindowUnits.Json(size.w), h = WindowUnits.Json(size.h), x = WindowUnits.Json(size.x), y = WindowUnits.Json(size.y),
                    rot = WindowUnits.Json(size.rot, 2), size.fromMiddle, size.anchor
                }),
                ["data"] = data == null ? new JObject() : JToken.FromObject(data),
            };
        }

        /// <summary>{type:"patch", seq, kind, data}: the slow parts of a view, a moment later.</summary>
        public static JObject Patch(long seq, string kind, object data) =>
            new JObject { ["type"] = "patch", ["seq"] = seq, ["kind"] = kind, ["data"] = data == null ? new JObject() : JToken.FromObject(data) };

        public static JObject Reply(string id, object result) =>
            new JObject { ["type"] = "reply", ["id"] = id, ["ok"] = true, ["result"] = result == null ? null : JToken.FromObject(result) };

        public static JObject Fail(string id, string error, bool stop = true, bool stale = false, bool locked = false)
        {
            var o = new JObject { ["type"] = "reply", ["id"] = id, ["ok"] = false, ["error"] = error, ["stop"] = stop };
            if (stale) o["stale"] = true;
            if (locked) o["locked"] = true;
            return o;
        }

        public static JObject Busy(bool on, string why = null) => new JObject { ["type"] = "busy", ["on"] = on, ["why"] = why };

        /// <summary>True when the token holds a NaN or infinite number anywhere (the page must never get one).</summary>
        public static bool HasBadNumber(JToken t)
        {
            if (t == null) return false;
            if (t.Type == JTokenType.Float)
            {
                var d = t.Value<double>();
                return double.IsNaN(d) || double.IsInfinity(d);
            }
            return t.Children().Any(HasBadNumber);
        }

        /// <summary>The keys every message of a type must carry.</summary>
        public static readonly Dictionary<string, string[]> Required = new Dictionary<string, string[]>
        {
            ["start"] = new[] { "type", "units", "lists", "captions", "remember" },
            ["view"] = new[] { "type", "seq", "kind", "foot", "locked", "size", "data" },
            ["patch"] = new[] { "type", "seq", "kind", "data" },
            ["reply"] = new[] { "type", "id", "ok" },
            ["busy"] = new[] { "type", "on" },
        };

        /// <summary>The keys a message is missing (empty when it has them all).</summary>
        public static List<string> Missing(JObject m)
        {
            var type = (string)m?["type"];
            if (type == null || !Required.TryGetValue(type, out var keys)) return new List<string> { "type" };
            return keys.Where(k => m.Property(k) == null).ToList();
        }
    }
}
