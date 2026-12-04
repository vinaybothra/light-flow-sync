namespace LightFlowSync.Service
{
    /// <summary>Device capture constants. Hue settings live in Tizen Preference.</summary>
    public static class Config
    {
        // Full-frame capture size. The call's cost is a fixed pipeline latency
        // (about 70 ms at every size from 320x180 to 1280x720), so the size only
        // sets the work after it. 640x360 is cheap to scan, far finer than the
        // number of light zones, and comes back completely written; 960x540
        // came back partly written while reporting success, and its unwritten
        // tail (Y=U=V=0) decodes as vivid green.
        public const int CaptureWidth = 640;
        public const int CaptureHeight = 360;

        // Zone counts follow the 16:9 panel: 16 across the top and bottom, 9 down each side.
        public const int HorizontalZones = 16;
        public const int VerticalZones = 9;

        // Border thickness as a percentage of the *content* area (letterbox excluded).
        public const int EdgeDepthPercent = 12;

        // Pixel stride inside a zone. 2 keeps the per-frame cost low while still
        // averaging hundreds of pixels per zone.
        public const int ZoneSampleStep = 2;

        // Salience weighting keeps small, vivid highlights from being averaged into
        // large dull regions. Every pixel retains a base weight, so genuinely dark or
        // neutral scenes still reproduce faithfully; brightness and saturation then
        // add influence without allowing a single hot pixel to own a whole zone.
        public const double SalienceBaseWeight = 0.20;
        public const double SalienceBrightnessWeight = 0.80;
        public const double SalienceSaturationWeight = 4.00;

        // Exponential temporal smoothing in linear light. Time constants are
        // not settling times: 95% of a step takes about three time constants.
        // The 350/120 ms profile felt delayed on-device. Use a more responsive
        // 160/65 ms range; retain the existing scene-cut fast path.
        public const int SmoothSlowTimeMs = LightFlowSync.Core.ColourResponse.SlowMs;
        public const int SmoothUrgentTimeMs = LightFlowSync.Core.ColourResponse.UrgentMs;
        public const int SmoothFastTimeMs = LightFlowSync.Core.ColourResponse.FastMs;
        public const int SceneCutHoldMs = LightFlowSync.Core.ColourResponse.SceneCutHoldMs;
        public const double SceneCutThreshold = LightFlowSync.Core.ColourResponse.SceneCutThreshold;
        public const int SceneCutZonePercent = LightFlowSync.Core.ColourResponse.SceneCutPercent;

        // Rows whose mean luma is at or below this count as letterbox bars.
        public const int LetterboxLumaThreshold = 6;

        // Consecutive lit rows required before a bar is considered ended. Guards
        // against subtitles inside the bar being mistaken for picture content.
        public const int LetterboxRunRows = 8;

        // Total budget per frame, including the capture itself -- not a sleep added
        // after it. 33ms = 30fps.
        //
        // 30 rather than 60 because the ceiling is downstream, not here: Hue
        // Entertainment streaming runs around 25-50Hz and the bulbs transition slower
        // still, and film content is 24fps, so past ~30 we would be computing frames
        // nothing can show.
        public const int FrameBudgetMs = 33;

        // Shortest gap, in seconds, between two capture health lines in the log.
        public const int StatsIntervalSec = 10;
    }
}
