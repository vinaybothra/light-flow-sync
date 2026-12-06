using System;

namespace LightFlowSync.Panel
{
    // Shared source in the two Tizen apps and the laptop tests. No Tizen types:
    // the wire contract can be checked without loading native libraries.
    internal static class PanelProtocol
    {
        // The product version the build stamped on this assembly (VERSION at the
        // repository root, with "-dev" on development packages), without build metadata.
        public static readonly string Version = (System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(PanelProtocol).Assembly)
            ?.InformationalVersion ?? "").Split('+')[0];

        public static void WriteSetup(Action<string, string> add, LightFlowSync.Core.PairingStatus status)
        {
            add("setup_context", status.Context);
            add("setup_stage", status.Stage);
            add("setup_busy", status.Busy ? "true" : "false");
            add("setup_bridges", status.BridgesJson);
            add("setup_areas", status.AreasJson);
            Optional(add, "setup_message", status.Message);
            Optional(add, "setup_bridge_ip", status.BridgeIp);
            Optional(add, "setup_request", status.RequestId);
        }

        public static void WriteStatus(Action<string, string> add, bool enabled,
            bool receiving, string state, string area, string stats, string warning, string error,
            string startup = null, string shutdown = null, string colourMode = null,
            string areaId = null, string areas = null, string areasError = null, bool areasLoading = false, string responseMode = null,
            string capture = null, string lightColours = null, string captureProblem = null, string brightness = null,
            string updateVersion = null, string whenTvOff = null, string tvOffScene = null, string tvOffSceneName = null,
            string whenStill = null, string health = null, string scenes = null,
            string pictureShape = null, string activeFrom = null, string nightFrom = null, string darkScenes = null,
            string flashLimit = null, string lightLimits = null, bool? sunsetKnown = null, string shapeDetected = null,
            string syncStarts = null, bool nightActive = false, string latency = null,
            int dimmerLevel = 100, string switches = null, string tv = null)
        {
            add("version", Version);
            add("enabled", enabled ? "true" : "false");
            add("sending", receiving ? "true" : "false");
            add("state", string.IsNullOrEmpty(state) ? "error" : state);
            Optional(add, "area", area);
            Optional(add, "stats", stats);
            Optional(add, "warning", warning);
            Optional(add, "error", error);
            Optional(add, "startup", startup);
            Optional(add, "shutdown", shutdown);
            Optional(add, "colour_mode", colourMode);
            Optional(add, "response_mode", responseMode);
            Optional(add, "brightness", brightness);
            Optional(add, "when_tv_off", whenTvOff);
            Optional(add, "tv_off_scene", tvOffScene);
            Optional(add, "tv_off_scene_name", tvOffSceneName);
            Optional(add, "when_still", whenStill);
            // The Advanced settings.
            Optional(add, "picture_shape", pictureShape);
            Optional(add, "active_from", activeFrom);
            Optional(add, "night_from", nightFrom);
            Optional(add, "dark_scenes", darkScenes);
            Optional(add, "flash_limit", flashLimit);
            // JSON [{index,max,min}] for the area's lights that have a limit.
            Optional(add, "light_limits", lightLimits);
            // Absent until the bridge's location has been read.
            if (sunsetKnown != null) add("sunset_known", sunsetKnown.Value ? "true" : "false");
            // What Auto found: full, cinema, four_three or boxed.
            Optional(add, "shape_detected", shapeDetected);
            // "HH:mm" when the active hours open, while state is scheduled or a start time is set.
            Optional(add, "sync_starts", syncStarts);
            if (nightActive) add("night_active", "true");
            // The step the dimmer switches left sync's brightness at.
            if (dimmerLevel != 100) add("dimmer_level", dimmerLevel.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // JSON [{id, name, on, battery, low}]: the bridge's dimmer switches and whether each steers sync.
            Optional(add, "switches", switches);
            // JSON {model, year, firmware, resolution, network, tizen}, for Diagnostics: no names, ids or addresses.
            Optional(add, "tv", tv);
            // Capture-to-light timings and counters, JSON, once a session has sent.
            Optional(add, "latency", latency);
            // JSON, present once read: the area's light health, and its scenes.
            Optional(add, "health", health);
            Optional(add, "scenes", scenes);
            Optional(add, "area_id", areaId);
            Optional(add, "areas", areas);
            Optional(add, "areas_error", areasError);
            if (areasLoading) add("areas_loading", "true");
            // Present only in a capture-measurement diagnostic build.
            Optional(add, "capture", capture);
            Optional(add, "light_colours", lightColours);
            // Absent while capture is healthy, paused or not yet known.
            Optional(add, "capture_problem", captureProblem);
            // Present only when a newer release than this one is ready to install.
            Optional(add, "update_version", updateVersion);
        }

        private static void Optional(Action<string, string> add, string key, string value)
        {
            // Tizen 5 ExtraDataCollection.Add throws ArgumentNullException for
            // an empty value. An empty startup stats/error once blocked EVERY
            // reply, including the attempt to report that failure.
            // Absence means empty; the panel already reads missing keys as "".
            if (!string.IsNullOrEmpty(value)) add(key, value);
        }
    }
}
