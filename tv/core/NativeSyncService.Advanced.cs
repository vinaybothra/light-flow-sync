using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>The Advanced settings: picture shape, active hours, night comfort, dark scenes, flash limiter and per-light limits.</summary>
    public sealed partial class NativeSyncService
    {
        private readonly IWallClock _wall;
        private volatile bool _open = true;
        // Guarded by _gate, like everything UpdateSchedule changes.
        private double _scheduleCheckedAt = double.NegativeInfinity;
        // Today's sunset from the bridge, and when it was last read (monotonic).
        // Ticks, or -1 when unknown: read and written whole across threads.
        private long _sunsetTicks = -1;
        private TimeSpan? _sunset
        {
            get { long t = Interlocked.Read(ref _sunsetTicks); return t < 0 ? (TimeSpan?)null : TimeSpan.FromTicks(t); }
            set { Interlocked.Exchange(ref _sunsetTicks, value?.Ticks ?? -1); }
        }
        private volatile bool _sunsetRead;
        private double _sunsetNext;
        private const double SunsetReadSeconds = 3600, ScheduleCheckSeconds = 1;
        private double _offsetMinutes;
        /// <summary>
        /// Moves this service's wall clock, to try the schedule's edges. Only a
        /// self-test build's service passes it on from the launcher.
        /// </summary>
        public void SetClockOffset(double minutes)
        {
            if (!SyncConfiguration.Finite(minutes) || Math.Abs(minutes) > 48 * 60) throw new ConfigurationException("Invalid clock offset.");
            lock (_gate) _offsetMinutes = minutes;
            UpdateSchedule(true);
            _frames.Wake();
        }
        private DateTime LocalNow { get { double offset; lock (_gate) offset = _offsetMinutes; return _wall.LocalNow.AddMinutes(offset); } }

        /// <summary>Capture-to-packet timings of the running session.</summary>
        public LatencyMeter Latency { get; } = new LatencyMeter();
        /// <summary>The latency JSON while streaming, else empty.</summary>
        public string LatencyJson { get { return _state == SyncState.Streaming ? Latency.Json(_clock.Now) : ""; } }

        public string PictureShape { get { lock (_gate) return _config.Tv.PictureShape; } }
        public string ActiveFrom { get { lock (_gate) return _config.Tv.ActiveFrom; } }
        public string NightFrom { get { lock (_gate) return _config.Tv.NightFrom; } }
        public string DarkScenes { get { return Control.DarkScenes; } }
        public string FlashLimit { get { return Control.FlashLimit ? Advanced.FlashLimit.On : Advanced.FlashLimit.Off; } }
        /// <summary>Whether the bridge knows today's sunset, so "After sunset" can be chosen.</summary>
        public bool SunsetKnown { get { return _sunset != null; } }
        public bool SunsetRead { get { return _sunsetRead; } }
        public bool NightActive { get { return Control.NightActive; } }
        /// <summary>The wall-clock time, "HH:mm", as the schedule sees it.</summary>
        public string WallTime { get { return LocalNow.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture); } }

        /// <summary>When the active hours begin, "HH:mm", or null when they never close (always, or sunset unknown).</summary>
        public string SyncStarts
        {
            get
            {
                TimeSpan? start = Advanced.StartOf(ActiveFrom, _sunset);
                return start == null ? null : new DateTime(2000, 1, 1).Add(start.Value).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        /// <summary>
        /// Reads the wall clock (at most once a second unless forced): sets
        /// Night comfort and returns whether sync may run now.
        /// </summary>
        internal bool UpdateSchedule(bool force)
        {
            // The sender, the chores and the launcher's settings all call this.
            lock (_gate)
            {
                double now = _clock.Now;
                if (!force && now - _scheduleCheckedAt < ScheduleCheckSeconds) return _open;
                _scheduleCheckedAt = now;
                DateTime local = LocalNow;
                bool open = Advanced.IsOpen(local, _config.Tv.ActiveFrom, _sunset);
                if (open != _open) _log(open ? "Active hours: sync may start." : "Outside the active hours; the lights are left alone.");
                _open = open;
                bool night = Advanced.NightActive(local, _config.Tv.NightFrom);
                if (night != Control.NightActive) { Control.SetNightActive(night); _log(night ? "Night comfort on." : "Night comfort off."); }
                return open;
            }
        }

        public void SetPictureShape(string shape)
        {
            if (!Advanced.PictureShapes.IsValid(shape)) throw new ConfigurationException("Choose a picture shape from the list.");
            lock (_gate)
            {
                if (shape == _config.Tv.PictureShape) return;
                _config.Tv.PictureShape = shape;
                _log("Picture shape: " + shape);
                SaveChoice("choice for the picture shape");
            }
        }

        public void SetActiveFrom(string value)
        {
            if (!Advanced.ActiveHours.IsValid(value)) throw new ConfigurationException("Choose the active hours from the list.");
            if (value == Advanced.ActiveHours.Sunset && _sunset == null)
                throw new ConfigurationException("Set your location in the Hue app to use sunset.");
            lock (_gate)
            {
                if (value == _config.Tv.ActiveFrom) return;
                _config.Tv.ActiveFrom = value;
                _log("Active hours: from " + value);
                SaveChoice("choice for the active hours");
            }
            UpdateSchedule(true);
            _frames.Wake();
        }

        public void SetNightFrom(string value)
        {
            if (!Advanced.NightComfort.IsValid(value)) throw new ConfigurationException("Choose night comfort from the list.");
            lock (_gate)
            {
                if (value == _config.Tv.NightFrom) return;
                _config.Tv.NightFrom = value;
                _log("Night comfort: " + value);
                SaveChoice("choice for night comfort");
            }
            UpdateSchedule(true);
            _frames.Wake();
        }

        public int DimmerLevel { get { return Control.DimmerLevel; } }

        /// <summary>Whether this switch steers sync: as turned on or off in the menu, or else its default.</summary>
        internal bool Controls(DimmerSwitch device)
        {
            lock (_gate) return _config.Tv.DimmerSwitches.TryGetValue(device.Id, out bool on) ? on : !device.OtherRoom;
        }

        /// <summary>
        /// Turns one dimmer switch on or off for sync: "&lt;device id&gt;:on" or ":off".
        /// It must be one of the switches the last health read listed. Takes effect
        /// at once, also in a running session. When no switch steers sync any more,
        /// the level goes back to 100 %, so nothing is left dimmed out of reach.
        /// </summary>
        public void SetDimmerSwitch(string value)
        {
            // Several changes may come together: "<id>:on,<id>:off".
            if (value != null && value.IndexOf(',') >= 0)
            {
                string[] changes = value.Split(',');
                if (changes.Length > 20) throw new ConfigurationException("Unknown dimmer switch setting.");
                foreach (string change in changes) SetDimmerSwitch(change);
                return;
            }
            int colon = value?.LastIndexOf(':') ?? -1;
            string id = colon > 0 ? value.Substring(0, colon).ToLowerInvariant() : null, state = colon > 0 ? value.Substring(colon + 1) : null;
            if (!TvSettings.IsResourceId(id) || (state != "on" && state != "off")) throw new ConfigurationException("Unknown dimmer switch setting.");
            JArray listed = ParseJsonArray(_switchesJson);
            JToken entry = listed.FirstOrDefault(s => string.Equals((string)s["id"], id, StringComparison.OrdinalIgnoreCase));
            if (entry == null) throw new ConfigurationException("That switch is unavailable. Open the list again.");
            bool on = state == "on", byDefault = !(bool)(entry["other_room"] ?? false);
            lock (_gate)
            {
                var choices = new Dictionary<string, bool>(_config.Tv.DimmerSwitches);
                if (on == byDefault) choices.Remove(id); else choices[id] = on;
                if (choices.Count == _config.Tv.DimmerSwitches.Count && choices.All(c => _config.Tv.DimmerSwitches.TryGetValue(c.Key, out bool v) && v == c.Value)) return;
                _config.Tv.DimmerSwitches = choices;
                bool anyOn = listed.Any(s => choices.TryGetValue((string)s["id"] ?? "", out bool v) ? v : !(bool)(s["other_room"] ?? false));
                if (!anyOn) { _config.Tv.DimmerLevel = Advanced.DimmerLevels.Default; Control.SetDimmerLevel(Advanced.DimmerLevels.Default); }
                _switchesVersion++;
                _log("Dimmer switch: " + ((string)entry["name"] ?? "a switch") + (on ? " controls sync" : " left alone"));
                SaveChoice("dimmer switch setting");
            }
            _frames.Wake();
        }

        /// <summary>One step brighter (+1) or dimmer (-1), from the dimmer switch. Saved, so the next session keeps it.</summary>
        internal void StepDimmer(int direction)
        {
            lock (_gate)
            {
                int level = Advanced.DimmerLevels.Step(Control.DimmerLevel, direction);
                if (level == Control.DimmerLevel) return;
                Control.SetDimmerLevel(level);
                _config.Tv.DimmerLevel = level;
                _log("Dimmer switch: " + level + " %");
                SaveChoice("dimmer level");
            }
        }

        /// <summary>Follows the bridge's dimmer switches for this session; each press asks whether its switch steers sync.</summary>
        private SwitchWatch StartSwitchWatch(IBridgeClient bridge, IReadOnlyList<string> areaLights, CancellationToken token)
        {
            if (!(bridge is ISwitchEvents events)) return null;
            var watch = new SwitchWatch(events, areaLights, Controls, StepDimmer, _log, token);
            _background(watch.Run);
            return watch;
        }

        /// <summary>Off on the dimmer switch: sync off and saved, without cancelling the session that is ending.</summary>
        private void TurnOffFromSwitch()
        {
            lock (_gate)
            {
                _config.Output.Enabled = false;
                Control.SetEnabled(false);
                _lightColours = null;
                SaveChoice("power setting");
            }
            _log("Dimmer switch: sync off.");
        }

        public void SetDarkScenes(string value)
        {
            if (!Advanced.DarkScenes.IsValid(value)) throw new ConfigurationException("Choose what dark scenes do from the list.");
            lock (_gate)
            {
                if (value == _config.Tv.DarkScenes) return;
                Control.SetDarkScenes(value);
                _config.Tv.DarkScenes = value;
                _log("Dark scenes: " + value);
                SaveChoice("choice for dark scenes");
            }
            _frames.Wake();
        }

        public void SetFlashLimit(string value)
        {
            if (!Advanced.FlashLimit.IsValid(value)) throw new ConfigurationException("Choose on or off.");
            lock (_gate)
            {
                if (value == _config.Tv.FlashLimit) return;
                Control.SetFlashLimit(value == Advanced.FlashLimit.On);
                _config.Tv.FlashLimit = value;
                _log("Flash limiter: " + value);
                SaveChoice("choice for the flash limiter");
            }
            _frames.Wake();
        }

        /// <summary>The selected area's light at this fixture index, as its entertainment service id.</summary>
        private string ServiceAt(int index)
        {
            lock (_gate)
            {
                EntertainmentArea area = Array.Find(_areas, a => string.Equals(a.Id, _config.Area.Id, StringComparison.OrdinalIgnoreCase));
                if (area?.Services == null || index < 0 || index >= area.Services.Count)
                    throw new ConfigurationException("That light is unavailable. Open the list again.");
                return area.Services[index];
            }
        }

        private static void ParseLimit(string request, out int index, out int max, out int min)
        {
            string[] parts = (request ?? "").Split(':');
            if (parts.Length != 3 || !int.TryParse(parts[0], out index) || !int.TryParse(parts[1], out max) || !int.TryParse(parts[2], out min)
                || index < 0 || !LightLimit.IsValid(max, min))
                throw new ConfigurationException("Choose a limit from the list.");
        }

        /// <summary>"index:max:min" for one of the selected area's lights. 100:0 removes its limit.</summary>
        public void SetLightLimit(string request)
        {
            ParseLimit(request, out int index, out int max, out int min);
            string service = ServiceAt(index);
            lock (_gate)
            {
                var limits = new Dictionary<string, LightLimitSetting>(_config.Tv.LightLimits);
                limits[service.ToLowerInvariant()] = new LightLimitSetting { Max = max, Min = min };
                _config.Tv.LightLimits = limits;
                ApplyLightLimits();
                _log("Light limit: light " + index + " max " + max + " % floor " + min + " %");
                SaveChoice("choice for a light's brightness");
            }
            _frames.Wake();
        }

        /// <summary>Shows "index:max:min" on the scene the menu holds without saving; null or empty ends it.</summary>
        public void PreviewLightLimit(string request)
        {
            if (string.IsNullOrEmpty(request)) { Control.PreviewLightLimit(null, LightLimit.None); _frames.Wake(); return; }
            ParseLimit(request, out int index, out int max, out int min);
            Control.PreviewLightLimit(ServiceAt(index), new LightLimit(max, min));
            _frames.Wake();
        }

        private void ApplyLightLimits()
        {
            Control.SetLightLimits(_config.Tv.LightLimits.ToDictionary(p => p.Key, p => new LightLimit(p.Value.Max, p.Value.Min)));
        }

        /// <summary>[{index,max,min}] for the selected area's lights that have a limit, or "[]".</summary>
        public string LightLimitsJson
        {
            get
            {
                lock (_gate)
                {
                    EntertainmentArea area = Array.Find(_areas, a => string.Equals(a.Id, _config.Area.Id, StringComparison.OrdinalIgnoreCase));
                    var result = new JArray();
                    if (area?.Services != null)
                        for (int i = 0; i < area.Services.Count; i++)
                        {
                            LightLimit limit = _config.Tv.LimitOf(area.Services[i]);
                            if (!limit.IsNone) result.Add(new JObject { ["index"] = i, ["max"] = limit.Max, ["min"] = limit.Min });
                        }
                    return result.ToString(Formatting.None);
                }
            }
        }

        /// <summary>Reads today's sunset from the bridge, once an hour, on the chores thread.</summary>
        private void ReadSunset(double now, CancellationToken token)
        {
            // A failed read tries again in a minute.
            _sunsetNext = now + 60;
            ILightActions extras = ChoreBridge(token);
            if (extras == null) return;
            TimeSpan? sunset = extras.SunsetToday(token);
            // Without a location, look again each minute: it may be set in the Hue app meanwhile.
            _sunsetNext = now + (sunset == null ? 60 : SunsetReadSeconds);
            bool changed = sunset != _sunset;
            _sunset = sunset;
            _sunsetRead = true;
            if (changed)
            {
                _log(sunset == null ? "The bridge has no location, so no sunset." : "Sunset today: " + sunset.Value.ToString(@"hh\:mm"));
                UpdateSchedule(true);
                _frames.Wake();
            }
        }
    }
}
