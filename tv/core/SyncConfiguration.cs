using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    public sealed class ConfigurationException : Exception
    {
        public ConfigurationException(string message) : base(message) { }
    }

    /// <summary>
    /// Imports the existing Python pairing file. Unknown host-only settings are
    /// ignored; credentials are never included in status or diagnostic output.
    /// Persistence is supplied by the platform (Tizen Preference on the TV).
    /// </summary>
    public sealed class SyncConfiguration
    {
        [JsonProperty("bridge")] public BridgeSettings Bridge { get; set; } = new BridgeSettings();
        [JsonProperty("area")] public AreaSettings Area { get; set; } = new AreaSettings();
        [JsonProperty("input")] public InputSettings Input { get; set; } = new InputSettings();
        [JsonProperty("output")] public OutputSettings Output { get; set; } = new OutputSettings();
        [JsonProperty("tv")] public TvSettings Tv { get; set; } = new TvSettings();

        public static SyncConfiguration Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ConfigurationException("Missing Hue configuration.");
            SyncConfiguration config;
            try
            {
                config = JsonConvert.DeserializeObject<SyncConfiguration>(json,
                    new JsonSerializerSettings { MaxDepth = 32, TypeNameHandling = TypeNameHandling.None });
            }
            catch (JsonException) { throw new ConfigurationException("Invalid Hue configuration JSON."); }
            if (config == null) throw new ConfigurationException("Missing Hue configuration.");
            config.Validate();
            return config;
        }

        /// <summary>Contains secrets. Only pass to private configuration storage.</summary>
        public string Serialize() { return JsonConvert.SerializeObject(this); }

        public void Validate()
        { Validate(true, true); }

        // Setup is persisted before credentials and an area exist. The ready
        // controller still uses the original, strict validation above.
        internal void ValidateSetup() { Validate(false, false); }

        private void Validate(bool requirePairing, bool requireArea)
        {
            if (Bridge == null || Area == null || Input == null || Output == null || Tv == null)
                throw new ConfigurationException("Hue configuration sections must be objects.");
            if (!ColourModes.IsValid(Tv.ColourMode))
                throw new ConfigurationException("tv.colour_mode must be average or dominant.");
            if (!ResponseModes.IsValid(Tv.ResponseMode))
                throw new ConfigurationException("Choose Current, Direct or Output-clocked response.");
            bool hasBridge = requirePairing || Bridge.Id != null || Bridge.Ip != null;
            bool hasKeys = requirePairing || Bridge.Username != null || Bridge.ClientKey != null;
            if (hasBridge && !IPAddress.TryParse(Bridge.Ip, out _))
                throw new ConfigurationException("The saved bridge address is invalid. Pair again.");
            if (hasBridge && !IsHex(Bridge.Id, 16))
                throw new ConfigurationException("bridge.id must be the 16-character Hue bridge ID.");
            if (hasKeys && (string.IsNullOrWhiteSpace(Bridge.Username) || Bridge.Username.Length > 128 || Bridge.Username.Any(c => c < 33 || c > 126)))
                throw new ConfigurationException("Missing or invalid bridge username. Pair again.");
            if (hasKeys && !IsHex(Bridge.ClientKey, 32))
                throw new ConfigurationException("bridge.clientkey must contain 32 hexadecimal characters.");
            if (hasKeys && !hasBridge) throw new ConfigurationException("Missing bridge identity. Pair again.");
            if (!string.IsNullOrEmpty(Bridge.CertificateSha256) && !IsHex(Bridge.CertificateSha256, 64))
                throw new ConfigurationException("bridge.cert_sha256 must be a SHA-256 fingerprint.");
            if ((requireArea || Area.Id != null) && !Guid.TryParseExact(Area.Id, "D", out _))
                throw new ConfigurationException("Choose an Entertainment area first.");
            if (Area.Id != null && !hasKeys) throw new ConfigurationException("Pair with a bridge before choosing a room.");
            if (Bridge.HttpsPort < 1 || Bridge.HttpsPort > 65535 || Bridge.StreamPort < 1 || Bridge.StreamPort > 65535)
                throw new ConfigurationException("Bridge ports must be between 1 and 65535.");
            if (Bridge.HttpTimeoutMs < 1 || Bridge.HandshakeTimeoutMs < 1)
                throw new ConfigurationException("Bridge timeouts must be positive.");
            if (!Finite(Output.RateHz) || Output.RateHz <= 0 || Output.RateHz > 25)
                throw new ConfigurationException("output.rate_hz must be greater than zero and at most 25.");
            if (!Finite(Output.KeepaliveHz) || Output.KeepaliveHz <= 0 || Output.KeepaliveHz > Output.RateHz)
                throw new ConfigurationException("output.keepalive_hz must be positive and at most rate_hz.");
            if (!Finite(Output.Brightness) || Output.Brightness < 0 || Output.Brightness > 1)
                throw new ConfigurationException("output.brightness must be between 0 and 1.");
            if (!Finite(Output.Sigma) || Output.Sigma <= 0)
                throw new ConfigurationException("output.sigma must be positive.");
            if (Output.Fit != ZoneMap.FitAbsolute && Output.Fit != ZoneMap.FitStretch)
                throw new ConfigurationException("output.fit must be absolute or stretch.");
            if (!Finite(Output.IdleAfterSeconds) || Output.IdleAfterSeconds <= 0
                || !Finite(Output.IdleFadeMs) || Output.IdleFadeMs < 0
                || !Finite(Output.ReleaseAfterIdleSeconds) || Output.ReleaseAfterIdleSeconds < 0
                || !Finite(Output.StatsIntervalSeconds) || Output.StatsIntervalSeconds <= 0)
                throw new ConfigurationException("Invalid idle, fade, release, or statistics interval.");
        }

        internal static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
        internal static bool IsHex(string text, int length)
        {
            return text != null && text.Length == length && text.All(c =>
                (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));
        }
    }

    public sealed class TvSettings
    {
        private string _responseMode = ResponseModes.Default, _colourMode = ColourModes.Average;
        /// <summary>A ResponseModes name. Like Brightness, a name this version does not know reads as the default.</summary>
        [JsonProperty("response_mode")]
        public string ResponseMode
        {
            get { return _responseMode; }
            set { _responseMode = ResponseModes.IsValid(value) ? value : ResponseModes.Default; }
        }
        /// <summary>A ColourModes name. Like Brightness, a name this version does not know reads as the default.</summary>
        [JsonProperty("colour_mode")]
        public string ColourMode
        {
            get { return _colourMode; }
            set { _colourMode = ColourModes.IsValid(value) ? value : ColourModes.Average; }
        }
        private string _brightness = BrightnessLevels.Default;
        /// <summary>
        /// A BrightnessLevels name, chosen in the TV menu. Separate from
        /// output.brightness, the Python service's 0..1 master scale, which
        /// still applies on top and cannot brighten.
        ///
        /// Unlike the other choices here, a name this version does not know
        /// reads as the default instead of failing validation. The levels are
        /// expected to be retuned, and a name saved by another version must
        /// not leave a TV with a pairing it can neither load nor reset.
        /// </summary>
        [JsonProperty("brightness")]
        public string Brightness
        {
            get { return _brightness; }
            set { _brightness = BrightnessLevels.IsValid(value) ? value : BrightnessLevels.Default; }
        }
        [JsonProperty("area_selected_on_tv")] public bool AreaSelectedOnTv { get; set; }
        private string _whenTvOff = TvOffActions.Default;
        /// <summary>
        /// A TvOffActions name. Like Brightness, a name this version does not
        /// know reads as the default instead of failing validation.
        /// </summary>
        [JsonProperty("when_tv_off")]
        public string WhenTvOff
        {
            get { return _whenTvOff; }
            set { _whenTvOff = TvOffActions.IsValid(value) ? value : TvOffActions.Default; }
        }
        private string _tvOffScene;
        /// <summary>The scene recalled when the TV turns off and when_tv_off is scene. A bridge id, or null.</summary>
        [JsonProperty("tv_off_scene", NullValueHandling = NullValueHandling.Ignore)]
        public string TvOffScene
        {
            get { return _tvOffScene; }
            set { _tvOffScene = IsResourceId(value) ? value.ToLowerInvariant() : null; }
        }
        private string _tvOffSceneName;
        /// <summary>That scene's name, for the menu only.</summary>
        [JsonProperty("tv_off_scene_name", NullValueHandling = NullValueHandling.Ignore)]
        public string TvOffSceneName
        {
            get { return _tvOffSceneName; }
            set { _tvOffSceneName = CleanName(value); }
        }
        private string _whenStill = StillActions.Default;
        /// <summary>A StillActions name. Unknown names read as the default.</summary>
        [JsonProperty("when_still")]
        public string WhenStill
        {
            get { return _whenStill; }
            set { _whenStill = StillActions.IsValid(value) ? value : StillActions.Default; }
        }

        // The Advanced settings. Like Brightness, a name this version does not
        // know reads as the default, and every default is the old behaviour.
        private string _pictureShape = Advanced.PictureShapes.Default;
        [JsonProperty("picture_shape")]
        public string PictureShape
        {
            get { return _pictureShape; }
            set { _pictureShape = Advanced.PictureShapes.IsValid(value) ? value : Advanced.PictureShapes.Default; }
        }
        private string _activeFrom = Advanced.ActiveHours.Default;
        [JsonProperty("active_from")]
        public string ActiveFrom
        {
            get { return _activeFrom; }
            set { _activeFrom = Advanced.ActiveHours.IsValid(value) ? value : Advanced.ActiveHours.Default; }
        }
        private string _nightFrom = Advanced.NightComfort.Default;
        [JsonProperty("night_from")]
        public string NightFrom
        {
            get { return _nightFrom; }
            set { _nightFrom = Advanced.NightComfort.IsValid(value) ? value : Advanced.NightComfort.Default; }
        }
        private string _darkScenes = Advanced.DarkScenes.Default;
        [JsonProperty("dark_scenes")]
        public string DarkScenes
        {
            get { return _darkScenes; }
            set { _darkScenes = Advanced.DarkScenes.IsValid(value) ? value : Advanced.DarkScenes.Default; }
        }
        private string _flashLimit = Advanced.FlashLimit.Default;
        [JsonProperty("flash_limit")]
        public string FlashLimit
        {
            get { return _flashLimit; }
            set { _flashLimit = Advanced.FlashLimit.IsValid(value) ? value : Advanced.FlashLimit.Default; }
        }
        private Dictionary<string, bool> _dimmerSwitches = new Dictionary<string, bool>();
        /// <summary>
        /// Dimmer switches turned on or off for sync against their default, by
        /// bridge device id. The default: on, except for a switch the Hue app set up
        /// only for other rooms. Entries that are not ids are dropped.
        /// </summary>
        [JsonIgnore]
        public Dictionary<string, bool> DimmerSwitches
        {
            get { return _dimmerSwitches; }
            set
            {
                var clean = new Dictionary<string, bool>();
                foreach (var pair in value ?? new Dictionary<string, bool>())
                    if (IsResourceId(pair.Key) && clean.Count < 50) clean[pair.Key.ToLowerInvariant()] = pair.Value;
                _dimmerSwitches = clean;
            }
        }
        // As saved: a value that is not true or false is dropped rather than failing the whole file.
        [JsonProperty("dimmer_switches", ObjectCreationHandling = ObjectCreationHandling.Replace)]
        private Dictionary<string, JToken> DimmerSwitchesSaved
        {
            get { return _dimmerSwitches.ToDictionary(p => p.Key, p => (JToken)p.Value); }
            set
            {
                DimmerSwitches = (value ?? new Dictionary<string, JToken>()).Where(p => p.Value != null && p.Value.Type == JTokenType.Boolean)
                    .ToDictionary(p => p.Key, p => (bool)p.Value);
            }
        }
        private int _dimmerLevel = Advanced.DimmerLevels.Default;
        /// <summary>The step the dimmer switch left sync at, in percent.</summary>
        [JsonProperty("dimmer_level")]
        public int DimmerLevel
        {
            get { return _dimmerLevel; }
            set { _dimmerLevel = Advanced.DimmerLevels.IsValid(value) ? value : Advanced.DimmerLevels.Default; }
        }
        private Dictionary<string, LightLimitSetting> _lightLimits = new Dictionary<string, LightLimitSetting>();
        /// <summary>
        /// Each light's max and floor, keyed by its light service id so a
        /// reordered area keeps them. Entries that are not ids, not menu
        /// choices, or no limit at all are dropped.
        /// </summary>
        [JsonProperty("light_limits", ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public Dictionary<string, LightLimitSetting> LightLimits
        {
            get { return _lightLimits; }
            set
            {
                var clean = new Dictionary<string, LightLimitSetting>();
                if (value != null)
                    foreach (var pair in value)
                        if (IsResourceId(pair.Key) && pair.Value != null && LightLimit.IsValid(pair.Value.Max, pair.Value.Min)
                            && !(pair.Value.Max == 100 && pair.Value.Min == 0) && clean.Count < 64)
                            clean[pair.Key.ToLowerInvariant()] = pair.Value;
                _lightLimits = clean;
            }
        }

        public LightLimit LimitOf(string lightId)
        {
            LightLimitSetting s;
            return lightId != null && _lightLimits.TryGetValue(lightId.ToLowerInvariant(), out s) ? new LightLimit(s.Max, s.Min) : LightLimit.None;
        }

        internal static bool IsResourceId(string id) { return id != null && Guid.TryParseExact(id, "D", out _); }

        /// <summary>A bridge-supplied name made safe to show: one line, at most 64 characters, or null.</summary>
        internal static string CleanName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = new string(name.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return name.Length > 64 ? name.Substring(0, 64) : name;
        }
    }

    public sealed class LightLimitSetting
    {
        [JsonProperty("max")] public int Max { get; set; } = 100;
        [JsonProperty("min")] public int Min { get; set; }
    }

    public sealed class BridgeSettings
    {
        [JsonProperty("ip")] public string Ip { get; set; }
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("username")] public string Username { get; set; }
        [JsonProperty("clientkey")] public string ClientKey { get; set; }
        [JsonProperty("cert_sha256")] public string CertificateSha256 { get; set; }
        [JsonProperty("https_port")] public int HttpsPort { get; set; } = 443;
        [JsonProperty("stream_port")] public int StreamPort { get; set; } = 2100;
        [JsonProperty("http_timeout_ms")] public int HttpTimeoutMs { get; set; } = 6000;
        [JsonProperty("handshake_timeout_ms")] public int HandshakeTimeoutMs { get; set; } = 10000;

        /// <summary>The same bridge at another address, to try it before the address is saved.</summary>
        internal BridgeSettings At(string ip)
        {
            var copy = (BridgeSettings)MemberwiseClone();
            copy.Ip = ip;
            return copy;
        }
    }

    public sealed class AreaSettings
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
    }

    public sealed class InputSettings
    {
        [JsonProperty("repair_unwritten_zones")] public bool RepairUnwrittenZones { get; set; } = true;
    }

    public sealed class OutputSettings
    {
        [JsonProperty("enabled")] public bool Enabled { get; set; } = true;
        [JsonProperty("rate_hz")] public double RateHz { get; set; } = 25;
        [JsonProperty("send_on_arrival")] public bool SendOnArrival { get; set; } = true;
        [JsonProperty("keepalive_hz")] public double KeepaliveHz { get; set; } = 5;
        [JsonProperty("brightness")] public double Brightness { get; set; } = 1;
        [JsonProperty("sigma")] public double Sigma { get; set; } = ZoneMap.DefaultSigma;
        [JsonProperty("blend_in_linear")] public bool BlendInLinear { get; set; } = true;
        [JsonProperty("fit")] public string Fit { get; set; } = ZoneMap.FitAbsolute;
        [JsonProperty("idle_after_s")] public double IdleAfterSeconds { get; set; } = 3;
        [JsonProperty("idle_fade_ms")] public double IdleFadeMs { get; set; } = 1000;
        [JsonProperty("release_after_idle_s")] public double ReleaseAfterIdleSeconds { get; set; } = 60;
        [JsonProperty("stats_interval_s")] public double StatsIntervalSeconds { get; set; } = 30;
    }
}
