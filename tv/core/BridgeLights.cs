using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>
    /// Everything beyond streaming that the app asks of the bridge: finding a
    /// light, effects, scenes and health. A light that is streaming ignores
    /// these writes, so callers send them only when no session owns it.
    /// </summary>
    public interface ILightActions
    {
        /// <summary>The light resource of each of the area's lights, in fixture order; null where unknown.</summary>
        IReadOnlyList<string> FixtureLights(JObject area, CancellationToken token);
        void Identify(string light, CancellationToken token);
        /// <summary>signal: on_off, on_off_color, alternating or no_signal. colours: CIE xy pairs, 1 or 2 of them, or null.</summary>
        void Signal(string light, string signal, int durationMs, double[][] colours, CancellationToken token);
        void PlayEffect(string light, string effect, double brightness, CancellationToken token);
        void ClearEffect(string light, CancellationToken token);
        void Sunset(string light, int durationMs, CancellationToken token);
        void RecallScene(string scene, CancellationToken token);
        /// <summary>[{id, name, room}] of the scenes that set at least one of these lights.</summary>
        JArray Scenes(IReadOnlyList<string> lights, CancellationToken token);
        /// <summary>The health report the menu shows, for these lights in this order.</summary>
        JObject Health(IReadOnlyList<string> lights, CancellationToken token);
        /// <summary>Today's sunset in the bridge's local time, or null when the bridge has no location.</summary>
        TimeSpan? SunsetToday(CancellationToken token);
    }

    public sealed partial class BridgeClient
    {
        public IReadOnlyList<string> FixtureLights(JObject area, CancellationToken token)
        {
            Channel[] ordered = ParseChannels(area).OrderBy(c => c.ChannelId).ToArray();
            List<string> services = EntertainmentArea.ServicesOf(area, ordered);
            var renderers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (JToken entry in Clip(HttpMethod.Get, "entertainment", null, token))
                if ((string)entry["renderer_reference"]?["rtype"] == "light"
                    && entry["id"] != null && entry["renderer_reference"]?["rid"] != null)
                    renderers[(string)entry["id"]] = (string)entry["renderer_reference"]["rid"];
            return services.Select(s => renderers.TryGetValue(s, out string light) ? light : null).ToArray();
        }

        public void Identify(string light, CancellationToken token)
        { Clip(HttpMethod.Put, "light/" + EscapeId(light), IdentifyBody(), token); }

        public void Signal(string light, string signal, int durationMs, double[][] colours, CancellationToken token)
        { Clip(HttpMethod.Put, "light/" + EscapeId(light), SignalBody(signal, durationMs, colours), token); }

        public void PlayEffect(string light, string effect, double brightness, CancellationToken token)
        { Clip(HttpMethod.Put, "light/" + EscapeId(light), EffectBody(effect, brightness), token); }

        public void ClearEffect(string light, CancellationToken token)
        { Clip(HttpMethod.Put, "light/" + EscapeId(light), EffectBody("no_effect", null), token); }

        public void Sunset(string light, int durationMs, CancellationToken token)
        { Clip(HttpMethod.Put, "light/" + EscapeId(light), SunsetBody(durationMs), token); }

        public void RecallScene(string scene, CancellationToken token)
        { Clip(HttpMethod.Put, "scene/" + EscapeId(scene), new JObject { ["recall"] = new JObject { ["action"] = "active" } }, token); }

        public JArray Scenes(IReadOnlyList<string> lights, CancellationToken token)
        {
            JArray scenes = Clip(HttpMethod.Get, "scene", null, token);
            var groups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string type in new[] { "room", "zone" })
                foreach (JToken group in Clip(HttpMethod.Get, type, null, token))
                    if (group["id"] != null) groups[(string)group["id"]] = TvSettings.CleanName((string)group["metadata"]?["name"]) ?? "";
            return ScenesFor(scenes, groups, lights);
        }

        /// <summary>
        /// The health report, plus "switches": the dimmer switches with their ids
        /// (<see cref="DimmerSwitch.ToJson"/>), which the caller takes out before showing it.
        /// </summary>
        public JObject Health(IReadOnlyList<string> lights, CancellationToken token)
        {
            JArray devices = Clip(HttpMethod.Get, "device", null, token), lightResources = Clip(HttpMethod.Get, "light", null, token),
                power = Clip(HttpMethod.Get, "device_power", null, token);
            JObject report = HealthReport(lights, lightResources, devices,
                Clip(HttpMethod.Get, "zigbee_connectivity", null, token), Clip(HttpMethod.Get, "device_software_update", null, token), power);
            report["switches"] = DimmerSwitch.ToJson(SwitchesFrom(lights, lightResources, devices, power, token, reuse: true));
            return report;
        }

        public TimeSpan? SunsetToday(CancellationToken token) { return ParseSunset(Clip(HttpMethod.Get, "geolocation", null, token)); }

        /// <summary>sun_today.sunset_time ("HH:MM:SS") of the first geolocation, when it is configured.</summary>
        internal static TimeSpan? ParseSunset(JArray geolocation)
        {
            JToken first = geolocation?.FirstOrDefault();
            if (first == null || (bool?)first["is_configured"] != true) return null;
            string time = (string)first["sun_today"]?["sunset_time"];
            return TimeSpan.TryParseExact(time ?? "", @"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture, out TimeSpan t)
                && t < TimeSpan.FromDays(1) ? t : (TimeSpan?)null;
        }

        internal static JObject IdentifyBody() { return new JObject { ["identify"] = new JObject { ["action"] = "identify" } }; }

        internal static JObject SignalBody(string signal, int durationMs, double[][] colours)
        {
            // The bridge requires a duration even to stop (checked on a BSB003); it ignores it then.
            var body = new JObject { ["signal"] = signal, ["duration"] = signal == "no_signal" ? 0 : Math.Max(1000, Math.Min(65534000, durationMs)) };
            if (signal != "no_signal" && signal != "on_off" && colours != null && colours.Length > 0)
                body["colors"] = new JArray(colours.Select(c => new JObject { ["xy"] = new JObject { ["x"] = c[0], ["y"] = c[1] } }));
            return new JObject { ["signaling"] = body };
        }

        internal static JObject EffectBody(string effect, double? brightness)
        {
            var body = new JObject();
            if (brightness.HasValue)
            {
                body["on"] = new JObject { ["on"] = true };
                body["dimming"] = new JObject { ["brightness"] = Math.Round(Math.Max(1, Math.Min(100, brightness.Value)), 1) };
            }
            body["effects_v2"] = new JObject { ["action"] = new JObject { ["effect"] = effect } };
            return body;
        }

        internal static JObject SunsetBody(int durationMs)
        { return new JObject { ["timed_effects"] = new JObject { ["effect"] = "sunset", ["duration"] = durationMs } }; }

        internal static JArray ScenesFor(JArray scenes, IDictionary<string, string> groups, IReadOnlyList<string> lights)
        {
            var wanted = new HashSet<string>(lights.Where(l => l != null), StringComparer.OrdinalIgnoreCase);
            var found = new List<JObject>();
            foreach (JToken scene in scenes)
            {
                string id = (string)scene["id"];
                if (!TvSettings.IsResourceId(id)) continue;
                bool touches = (scene["actions"] as JArray ?? new JArray())
                    .Any(a => wanted.Contains((string)a["target"]?["rid"] ?? ""));
                if (!touches) continue;
                string group = (string)scene["group"]?["rid"] ?? "";
                found.Add(new JObject
                {
                    ["id"] = id.ToLowerInvariant(),
                    ["name"] = TvSettings.CleanName((string)scene["metadata"]?["name"]) ?? "Unnamed scene",
                    ["room"] = groups.TryGetValue(group, out string room) ? room : ""
                });
            }
            return new JArray(found.OrderBy(s => (string)s["room"], StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => (string)s["name"], StringComparer.OrdinalIgnoreCase).Take(40));
        }

        /// <summary>
        /// Builds the menu's health report. Only names, product names and states:
        /// no ids, addresses or serial numbers.
        /// </summary>
        internal static JObject HealthReport(IReadOnlyList<string> lights, JArray lightResources, JArray devices,
            JArray zigbee, JArray updates, JArray power)
        {
            Func<JArray, Dictionary<string, JToken>> byOwner = list =>
            {
                var map = new Dictionary<string, JToken>(StringComparer.OrdinalIgnoreCase);
                foreach (JToken entry in list)
                {
                    string owner = (string)entry["owner"]?["rid"];
                    if (owner != null) map[owner] = entry;
                }
                return map;
            };
            var lightById = lightResources.Where(l => l["id"] != null).GroupBy(l => (string)l["id"], StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var deviceById = devices.Where(d => d["id"] != null).GroupBy(d => (string)d["id"], StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var link = byOwner(zigbee); var update = byOwner(updates); var battery = byOwner(power);
            var areaDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var lightList = new JArray();
            for (int i = 0; i < lights.Count; i++)
            {
                JToken light = null, device = null;
                if (lights[i] != null) lightById.TryGetValue(lights[i], out light);
                string owner = (string)light?["owner"]?["rid"];
                if (owner != null) { deviceById.TryGetValue(owner, out device); areaDevices.Add(owner); }
                lightList.Add(new JObject
                {
                    ["index"] = i,
                    ["name"] = TvSettings.CleanName((string)light?["metadata"]?["name"] ?? (string)device?["metadata"]?["name"]) ?? "Light " + (i + 1),
                    ["product"] = TvSettings.CleanName((string)device?["product_data"]?["product_name"]) ?? "",
                    ["link"] = light == null ? "lost" : owner != null && link.TryGetValue(owner, out JToken z) ? Link((string)z["status"]) : "ok",
                    ["update"] = owner != null && update.TryGetValue(owner, out JToken u) ? Update((string)u["state"]) : "none"
                });
            }

            var accessories = new JArray();
            foreach (var pair in battery)
            {
                // Dimmer switches are listed apart, where they can be turned on or off for sync.
                if (areaDevices.Contains(pair.Key) || !deviceById.TryGetValue(pair.Key, out JToken device) || DimmerSwitch.IsDimmer(device)) continue;
                JToken level = pair.Value["power_state"]?["battery_level"];
                if (level == null || level.Type != JTokenType.Integer) continue;
                string state = (string)pair.Value["power_state"]?["battery_state"];
                accessories.Add(new JObject
                {
                    ["name"] = TvSettings.CleanName((string)device["metadata"]?["name"]) ?? "Accessory",
                    ["battery"] = Math.Max(0, Math.Min(100, (int)level)),
                    ["low"] = state == "low" || state == "critical"
                });
            }
            accessories = new JArray(accessories.OrderBy(a => (string)a["name"], StringComparer.OrdinalIgnoreCase).Take(20));

            JToken bridgeDevice = devices.FirstOrDefault(d => (d["services"] as JArray ?? new JArray()).Any(s => (string)s["rtype"] == "bridge"));
            string bridgeOwner = (string)bridgeDevice?["id"];
            return new JObject
            {
                ["lights"] = lightList,
                ["accessories"] = accessories,
                ["bridge"] = Bridge(bridgeDevice, bridgeOwner != null && update.TryGetValue(bridgeOwner, out JToken b) ? Update((string)b["state"]) : "none")
            };
        }

        /// <summary>The bridge's update state, model and software version, for Diagnostics. No id or serial.</summary>
        private static JObject Bridge(JToken device, string update)
        {
            var bridge = new JObject { ["update"] = update };
            JToken product = device?["product_data"];
            string model = (string)product?["model_id"], name = TvSettings.CleanName((string)product?["product_name"]),
                software = (string)product?["software_version"];
            if (model != null && System.Text.RegularExpressions.Regex.IsMatch(model, "^[A-Za-z0-9_-]{1,24}$")) bridge["model"] = model;
            if (name != null) bridge["product"] = name;
            if (software != null && System.Text.RegularExpressions.Regex.IsMatch(software, "^[0-9.]{1,32}$")) bridge["software"] = software;
            return bridge;
        }

        private static string Link(string status)
        {
            switch (status)
            {
                case "connected": return "ok";
                case "connectivity_issue": case "unidirectional_incoming": return "weak";
                case "disconnected": return "lost";
                default: return "ok";
            }
        }

        private static string Update(string state)
        {
            switch (state)
            {
                case "update_pending": case "ready_to_install": return "ready";
                case "installing": return "installing";
                default: return "none";
            }
        }
    }
}
