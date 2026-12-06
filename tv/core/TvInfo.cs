using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>
    /// What Diagnostics shows about the TV, from its own device API
    /// (<see cref="TvPower.Url"/>) and the platform version. Only the fields below
    /// are copied: the reply also holds the TV's name, addresses and ids, which are
    /// dropped unread so a photo of Diagnostics can go in a public issue.
    /// </summary>
    public static class TvInfo
    {
        private static readonly Regex ModelCode = new Regex("^[A-Z0-9-]{4,24}$");
        private static readonly Regex PlatformCode = new Regex("^(\\d{2})_");
        private static readonly Regex Resolution = new Regex("^\\d{3,5}x\\d{3,5}$");
        private static readonly Regex Version = new Regex("^[A-Za-z0-9._-]{1,32}$");

        /// <summary>
        /// {model, year, firmware, resolution, network} from the device API's reply; each
        /// field only when present and well formed. Null when the reply is not one.
        /// </summary>
        public static JObject Parse(string json)
        {
            JObject device;
            try { device = JObject.Parse(json)["device"] as JObject; }
            catch (JsonException) { return null; }
            if (device == null) return null;
            var info = new JObject();
            string model = Text(device, "modelName");
            if (model != null && ModelCode.IsMatch(model)) info["model"] = model;
            // "model" is the platform code, such as 24_PONTUSM_UHD: its first two digits are the year.
            Match platform = PlatformCode.Match(Text(device, "model") ?? "");
            if (platform.Success)
            {
                int year = 2000 + int.Parse(platform.Groups[1].Value, CultureInfo.InvariantCulture);
                if (year >= 2015 && year <= 2040) info["year"] = year;
            }
            string firmware = Text(device, "firmwareVersion");
            if (firmware != null && !firmware.Equals("unknown", StringComparison.OrdinalIgnoreCase) && Version.IsMatch(firmware))
                info["firmware"] = firmware;
            string resolution = Text(device, "resolution");
            if (resolution != null && Resolution.IsMatch(resolution)) info["resolution"] = resolution;
            string network = Text(device, "networkType");
            if (network == "wired" || network == "wireless") info["network"] = network;
            return info;
        }

        /// <summary>The JSON the launcher reads: the device API's fields plus the Tizen version.</summary>
        public static string ToJson(JObject device, string tizenVersion)
        {
            var info = device != null ? (JObject)device.DeepClone() : new JObject();
            if (tizenVersion != null && Version.IsMatch(tizenVersion)) info["tizen"] = tizenVersion;
            return info.HasValues ? info.ToString(Formatting.None) : null;
        }

        private static string Text(JObject device, string key)
        {
            JToken value = device[key];
            return value != null && value.Type == JTokenType.String ? ((string)value).Trim() : null;
        }
    }
}
