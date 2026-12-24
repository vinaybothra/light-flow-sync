using System;
using Tizen.Applications;

namespace LightFlowSync.Service
{
    /// <summary>
    /// Remembers, across starts of the service, that a call into the TV's own
    /// libraries ended the process. No catch can stop a fault inside such a
    /// call, so the call is named in the preference store before it is made and
    /// cleared when it returns. A start that finds a name still there counts a
    /// crash and leaves that source alone for a few starts, so the service does
    /// not end again on every launch. An update tries again at once.
    /// </summary>
    internal sealed class CrashGuard
    {
        const string Done = "done";
        /// <summary>Starts that leave the source alone per crash in a row, and at most.</summary>
        internal const int SkipStartsPerCrash = 3, MostSkippedStarts = 12;

        private readonly string _markerKey, _crashKey, _crashesKey, _skippedKey;

        /// <param name="prefix">The preference keys' prefix, one per guarded source.</param>
        internal CrashGuard(string prefix)
        {
            _markerKey = prefix + ".guard"; _crashKey = prefix + ".crash";
            _crashesKey = prefix + ".crashes"; _skippedKey = prefix + ".skipped_starts";
        }

        /// <summary>
        /// Whether this start may use the source, from what earlier starts left
        /// behind. A marker still naming a call is counted as a crash first.
        /// Call once per start.
        /// </summary>
        internal bool MayTry(string version, out string status)
        {
            string marker, crash;
            int crashes, skipped;
            try
            {
                marker = Preference.Contains(_markerKey) ? Preference.Get<string>(_markerKey) : null;
                crash = Preference.Contains(_crashKey) ? Preference.Get<string>(_crashKey) : null;
                crashes = Preference.Contains(_crashesKey) ? Preference.Get<int>(_crashesKey) : 0;
                skipped = Preference.Contains(_skippedKey) ? Preference.Get<int>(_skippedKey) : 0;
            }
            catch (Exception) { status = "its crash marker could not be read"; return false; }

            if (marker != null && marker != Done)
            {
                // A guarded call was running when the service ended.
                crash = marker;
                crashes = Math.Max(0, crashes) + 1;
                skipped = 0;
                if (!Mark(Done) || !Store(crash, crashes, skipped)) { status = "its crash marker could not be written"; return false; }
            }
            status = "";
            if (crashes <= 0 || crash == null) return true;

            string call = crash, crashedIn = null;
            int at = crash.LastIndexOf('@');
            if (at >= 0) { call = crash.Substring(0, at); crashedIn = crash.Substring(at + 1); }
            // Another version: an update may have changed either side, so try again now.
            if (crashedIn != version) { Store(null, 0, 0); return true; }

            int wait = Math.Min(SkipStartsPerCrash * crashes, MostSkippedStarts);
            if (skipped >= wait)
            {
                // Keep the count, so another crash waits longer.
                Store(crash, crashes, 0);
                return true;
            }
            Store(crash, crashes, skipped + 1);
            status = "an earlier attempt ended the service at \"" + call + "\" (" + crashes + (crashes == 1 ? " time" : " times")
                + " in a row); trying again after " + (wait - skipped) + " more " + (wait - skipped == 1 ? "start" : "starts")
                + " or an update";
            return false;
        }

        /// <summary>Names the call about to be made. False when the marker could not be written: do not make the call.</summary>
        internal bool Enter(string call, string version) { return Mark(call + "@" + version); }

        /// <summary>The call returned.</summary>
        internal void Leave() { Mark(Done); }

        /// <summary>The source has worked in this start: earlier crashes are forgotten.</summary>
        internal void Proven() { Mark(Done); Store(null, 0, 0); }

        private bool Store(string crash, int crashes, int skipped)
        {
            try
            {
                if (crash == null) Preference.Remove(_crashKey); else Preference.Set(_crashKey, crash);
                Preference.Set(_crashesKey, crashes);
                Preference.Set(_skippedKey, skipped);
                return true;
            }
            catch (Exception) { return false; }
        }

        private bool Mark(string step)
        {
            try { Preference.Set(_markerKey, step); return true; }
            catch (Exception) { return false; }
        }
    }
}
