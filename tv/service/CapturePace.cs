namespace LightFlowSync.Service
{
    /// <summary>How many pictures the engine wants from the capture thread.</summary>
    internal enum CaptureDemand
    {
        /// <summary>None: capture pauses.</summary>
        None,
        /// <summary>Only to notice that a picture is there: about one a second.</summary>
        Slow,
        /// <summary>Every frame: the lights follow the picture.</summary>
        Full,
    }

    /// <summary>Turns the engine's state into a capture pace.</summary>
    internal static class CapturePace
    {
        /// <summary>The gap between pictures while only waiting for one.</summary>
        internal const int SlowIntervalMs = 1000;

        /// <param name="enabled">Whether sync is switched on.</param>
        /// <param name="state">The engine's Sync.State.</param>
        /// <param name="tvOn">False while the TV reports standby.</param>
        internal static CaptureDemand For(bool enabled, string state, bool tvOn)
        {
            if (!enabled || !tvOn) return CaptureDemand.None;
            switch (state)
            {
                // Following the picture, or watching a still one for movement.
                case "connecting":
                case "streaming":
                case "resting":
                    return CaptureDemand.Full;
                // A session starts, or starts again, once a picture is there.
                case "waiting":
                case "busy":
                case "retrying":
                    return CaptureDemand.Slow;
                // Outside the active hours, giving the lights back, off, failed or not set up.
                default:
                    return CaptureDemand.None;
            }
        }
    }
}
