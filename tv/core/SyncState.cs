using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>What the sync service is doing. The launcher sees the wire name.</summary>
    internal enum SyncState
    {
        Waiting, Scheduled, Off, Connecting, Streaming, Resting, Restoring, Busy, Retrying, Error, Stopped,
    }

    internal static class SyncStates
    {
        /// <summary>The name sent to the launcher. These names are part of the protocol.</summary>
        public static string WireName(SyncState state)
        {
            switch (state)
            {
                case SyncState.Waiting: return "waiting";
                case SyncState.Scheduled: return "scheduled";
                case SyncState.Off: return "off";
                case SyncState.Connecting: return "connecting";
                case SyncState.Streaming: return "streaming";
                case SyncState.Resting: return "resting";
                case SyncState.Restoring: return "restoring";
                case SyncState.Busy: return "busy";
                case SyncState.Retrying: return "retrying";
                case SyncState.Error: return "error";
                case SyncState.Stopped: return "stopped";
                default: throw new ArgumentOutOfRangeException(nameof(state));
            }
        }
    }

    /// <summary>
    /// The owner's light states, taken before sync first changed them, while
    /// no session holds them: during a still-picture effect, or after a
    /// session lost the bridge and could not give the lights back.
    /// </summary>
    internal sealed class KeptLights
    {
        public readonly string AreaId; public readonly IReadOnlyList<string> Ids; public readonly IReadOnlyList<JObject> Previous;
        public readonly EdgeFrame Frame; public readonly int Revision;
        public KeptLights(string areaId, IReadOnlyList<string> ids, IReadOnlyList<JObject> previous, EdgeFrame frame, int revision)
        { AreaId = areaId; Ids = ids; Previous = previous; Frame = frame; Revision = revision; }
    }

    /// <summary>
    /// Holds the snapshot between sessions, so the effect playing or sync's own
    /// colours are never taken for the owner's light state.
    /// </summary>
    internal sealed class LightCustody
    {
        // An effect plays because the picture went still.
        private volatile KeptLights _resting;
        // A session lost the bridge and could not give the lights back.
        private volatile KeptLights _unrestored;

        /// <summary>The snapshot held while an effect plays, or null.</summary>
        public KeptLights Resting { get { return _resting; } }

        /// <summary>
        /// The snapshot a new session of this area uses instead of reading the
        /// lights again, or null. <paramref name="resting"/> says it is the one
        /// held for an effect rather than one left by a lost connection.
        /// </summary>
        public KeptLights For(string areaId, out bool resting)
        {
            KeptLights kept = _resting;
            resting = kept != null && Same(kept.AreaId, areaId);
            if (resting) return kept;
            kept = _unrestored;
            return kept != null && Same(kept.AreaId, areaId) ? kept : null;
        }

        /// <summary>A session took the lights: it holds the snapshot now.</summary>
        public void Take(bool resting)
        {
            if (resting) _resting = null;
            _unrestored = null;
        }

        /// <summary>Keeps the snapshot while an effect plays for a still picture.</summary>
        public void KeepWhileResting(KeptLights kept) { _resting = kept; }

        /// <summary>The lights could not be given back: keep the snapshot for the next session.</summary>
        public void KeepUnrestored(KeptLights kept) { _unrestored = new KeptLights(kept.AreaId, kept.Ids, kept.Previous, null, kept.Revision); }

        /// <summary>The effect ended. A snapshot not given back stays for the next session.</summary>
        public void EndRest(bool given)
        {
            KeptLights kept = _resting;
            _resting = null;
            if (!given && kept != null) KeepUnrestored(kept);
        }

        private static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}
