using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>Public area identity and bounded, anonymous channel geometry for the panel.</summary>
    public sealed class EntertainmentArea
    {
        [JsonProperty("id")] public string Id { get; }
        [JsonProperty("name")] public string Name { get; }
        [JsonProperty("lights", NullValueHandling = NullValueHandling.Ignore)] public int? Lights { get; }
        [JsonProperty("layout", NullValueHandling = NullValueHandling.Ignore)] public double[][] Layout { get; }
        /// <summary>
        /// One entry per light of the area, in channel order: for each of the light's
        /// segments, in segment order, the index into <see cref="Layout"/> of the channel
        /// that colours it. A plain bulb has one entry; a gradient light has one per segment.
        /// </summary>
        [JsonProperty("fixtures", NullValueHandling = NullValueHandling.Ignore)] public int[][] Fixtures { get; }

        /// <summary>
        /// The entertainment service of each fixture, in the same order. Kept on
        /// the TV only, so the menu can name a light by its index.
        /// </summary>
        [JsonIgnore] internal IReadOnlyList<string> Services { get; set; }

        /// <summary>At most this many segments across all of an area's lights, to keep the status small.</summary>
        public const int MaxSegments = 64;

        [JsonConstructor]
        public EntertainmentArea(string id, string name, int? lights = null, double[][] layout = null, int[][] fixtures = null)
        {
            Id = id; Name = name;
            if (lights >= 0 && lights <= HueStreamEncoder.MaxChannels) Lights = lights;
            if (layout != null && layout.Length > 0 && layout.Length <= HueStreamEncoder.MaxChannels
                && layout.All(p => p != null && (p.Length == 2 || p.Length == 3) && p.All(SyncConfiguration.Finite)))
                Layout = layout.Select(p => p.Select(v => Math.Round(Math.Max(-1, Math.Min(1, v)), 2)).ToArray()).ToArray();
            if (Layout != null && fixtures != null && fixtures.Length > 0 && fixtures.Length <= HueStreamEncoder.MaxChannels
                && fixtures.All(f => f != null && f.Length > 0 && f.All(i => i >= 0 && i < Layout.Length))
                && fixtures.Sum(f => f.Length) <= MaxSegments)
                Fixtures = fixtures.Select(f => f.ToArray()).ToArray();
        }

        /// <summary>Groups the area's channel members by light. Anonymous: no ids or names.</summary>
        internal static int[][] FixturesOf(JObject area, Channel[] ordered)
        {
            var segments = Group(area, ordered, out List<string> order);
            return order.Count == 0 ? null : order.Select(rid => segments[rid].Values.ToArray()).ToArray();
        }

        /// <summary>The entertainment service of each light, in the same order as <see cref="FixturesOf"/>.</summary>
        internal static List<string> ServicesOf(JObject area, Channel[] ordered)
        {
            Group(area, ordered, out List<string> order);
            return order;
        }

        private static Dictionary<string, SortedDictionary<int, int>> Group(JObject area, Channel[] ordered, out List<string> order)
        {
            var index = new Dictionary<int, int>();
            for (int i = 0; i < ordered.Length; i++) index[ordered[i].ChannelId] = i;
            order = new List<string>();
            var segments = new Dictionary<string, SortedDictionary<int, int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in (area["channels"] as JArray ?? new JArray())
                .Where(c => c?["channel_id"] != null && c["channel_id"].Type == JTokenType.Integer)
                .OrderBy(c => (int)c["channel_id"]))
            {
                if (!index.TryGetValue((int)entry["channel_id"], out int at)) continue;
                foreach (var member in entry["members"] as JArray ?? new JArray())
                {
                    string rid = (string)member?["service"]?["rid"];
                    JToken segment = member?["index"];
                    if (string.IsNullOrEmpty(rid)) continue;
                    int number = segment != null && segment.Type == JTokenType.Integer ? (int)segment : 0;
                    if (!segments.TryGetValue(rid, out var light))
                    {
                        segments[rid] = light = new SortedDictionary<int, int>();
                        order.Add(rid);
                    }
                    if (!light.ContainsKey(number)) light[number] = at;
                }
            }
            return segments;
        }

        internal static EntertainmentArea[] FromBridge(JArray resources)
        {
            var result = new List<EntertainmentArea>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JToken resource in resources)
            {
                if (!(resource is JObject area)) continue;
                string id = (string)area["id"];
                if (!Guid.TryParseExact(id, "D", out _) || ids.Contains(id)) continue;
                Channel[] channels;
                try { channels = BridgeClient.ParseChannels(area); }
                catch (BridgeException) { continue; }
                string name = (string)area["metadata"]?["name"];
                name = string.IsNullOrWhiteSpace(name) ? "Unnamed area" : name.Replace('\n', ' ').Replace('\r', ' ').Trim();
                if (name.Length > 64) name = name.Substring(0, 64);
                ids.Add(id);
                var ordered = channels.OrderBy(c => c.ChannelId).ToArray();
                var entry = new EntertainmentArea(id, name, (area["light_services"] as JArray)?.Count,
                    ordered.Select(c => new[] { c.X, c.Y, c.Z }).ToArray(), FixturesOf(area, ordered));
                if (entry.Fixtures != null) entry.Services = ServicesOf(area, ordered);
                result.Add(entry);
            }
            result.Sort((a, b) =>
            {
                int order = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                return order != 0 ? order : StringComparer.Ordinal.Compare(a.Id, b.Id);
            });
            return result.ToArray();
        }

        public static EntertainmentArea[] ReadList(string json)
        {
            if (string.IsNullOrEmpty(json)) return new EntertainmentArea[0];
            return JsonConvert.DeserializeObject<EntertainmentArea[]>(json,
                new JsonSerializerSettings { MaxDepth = 8, TypeNameHandling = TypeNameHandling.None }) ?? new EntertainmentArea[0];
        }
        internal static string WriteList(EntertainmentArea[] areas) { return JsonConvert.SerializeObject(areas); }
    }
}
