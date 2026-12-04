using Tizen.Applications;
using LightFlowSync.Core;

namespace LightFlowSync.Service
{
    /// <summary>The only Tizen-specific part of configuration persistence.</summary>
    sealed class PreferenceConfiguration
    {
        private const string Key = "huesync.pairing.v1";
        public PairingStore Store { get; } = new PairingStore(
            () => Preference.Contains(Key) ? Preference.Get<string>(Key) : null,
            value => Preference.Set(Key, value));

    }
}
