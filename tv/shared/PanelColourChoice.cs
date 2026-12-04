using System;
using LightFlowSync.Core;

namespace LightFlowSync.Panel
{
    /// <summary>
    /// Preserve the user's latest choice through polling, retries and a quick BACK.
    /// Repeating an explicit choice is idempotent; old replies cannot undo it.
    /// Opening the panel without making a choice never overwrites saved settings.
    /// </summary>
    internal sealed class PanelColourChoice
    {
        private string _reported = ColourModes.Average;
        private string _wanted;
        public string Selected { get { return _wanted ?? _reported; } }
        public bool Pending { get { return _wanted != null && _wanted != _reported; } }
        public string Label
        {
            get { return (Selected == ColourModes.Dominant ? "Dominant" : "Average")
                    + (_wanted != null && _wanted != _reported ? " — applying" : " — selected"); }
        }
        public void Select(string mode)
        {
            if (!ColourModes.IsValid(mode)) throw new ArgumentException("Unknown color choice.");
            _wanted = mode;
        }
        public void ReadStatus(string mode)
        { if (ColourModes.IsValid(mode)) _reported = mode; }
        public void WriteRequest(Action<string, string> add)
        { if (_wanted != null) add("colour_mode", _wanted); }
    }
}
