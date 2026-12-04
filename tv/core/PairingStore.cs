using System;
using Newtonsoft.Json;

namespace LightFlowSync.Core
{
    // Private persistence only. Never serialize this record into logs, UI, or AppControl.
    public sealed class PairingRecord
    {
        /// <summary>The record layout this version writes and understands.</summary>
        public const int CurrentSchema = 1;
        public int Schema { get; set; } = CurrentSchema;
        public string Context { get; set; } = Guid.NewGuid().ToString("D");
        public SyncConfiguration Configuration { get; set; } = new SyncConfiguration
            // Match the tested native-TV preset; the general core/Python
            // default remains absolute and the mapping algorithm is unchanged.
            { Output = new OutputSettings { Enabled = false, Fit = ZoneMap.FitStretch } };
        [JsonIgnore] public bool HasBridge { get { return Configuration.Bridge.Id != null; } }
        [JsonIgnore] public bool HasCredentials { get { return Configuration.Bridge.Username != null; } }
        [JsonIgnore] public bool Ready { get { return Configuration.Area.Id != null; } }
        public void Validate()
        {
            if (Schema != CurrentSchema || !Guid.TryParseExact(Context, "D", out _) || Configuration == null)
                throw new ConfigurationException("Saved pairing could not be read. Run setup again.");
            Configuration.ValidateSetup();
            if (HasCredentials && !SyncConfiguration.IsHex(Configuration.Bridge.CertificateSha256, 64))
                throw new ConfigurationException("Saved pairing has no certificate pin. Run setup again.");
            if (Ready) Configuration.Validate();
            else if (Configuration.Output.Enabled)
                throw new ConfigurationException("Incomplete setup cannot enable sync.");
        }
    }

    /// <summary>One atomic TV Preference value; public packages never import seeds.</summary>
    public sealed class PairingStore
    {
        private readonly Func<string> _read;
        private readonly Action<string> _write;
        private readonly object _gate = new object();
        private readonly Action<string> _log;
        private PairingRecord _current;
        public PairingStore(Func<string> read, Action<string> write, Action<string> log = null)
        { _read = read; _write = write; _log = log ?? (_ => { }); }

        public PairingRecord Load()
        {
            lock (_gate)
            {
                if (_current != null) return Copy(_current);
                string json = _read();
                PairingRecord record;
                try { record = json == null ? new PairingRecord() : Decode(json); }
                catch (Exception ex) when (ex is JsonException || ex is ConfigurationException)
                {
                    _log("Saved setup could not be read: it is not a setup record.");
                    throw new ConfigurationException(Unreadable);
                }
                record = Migrate(record);
                _current = record;
                return Copy(record);
            }
        }

        private const string Unreadable = "Saved pairing could not be read. Run setup again.";
        internal const string Newer = "Saved setup is from a newer version of Light Flow Sync and could not be read. Update the app, or set up again.";

        /// <summary>
        /// Brings a saved record to this version's layout. A record from a newer
        /// version is read as far as this version understands it, so going back
        /// to an older version keeps the pairing: settings this version cannot
        /// use are reset, and only an unreadable pairing sends the owner to setup.
        /// </summary>
        private PairingRecord Migrate(PairingRecord record)
        {
            bool newer = record.Schema > PairingRecord.CurrentSchema;
            if (record.Schema < 1)
            {
                _log("Saved setup could not be read: unknown layout.");
                throw new ConfigurationException(Unreadable);
            }
            if (newer)
            {
                _log("Saved setup is from a newer version (layout " + record.Schema + "); reading what this version knows.");
                record.Schema = PairingRecord.CurrentSchema;
            }
            try { record.Validate(); return record; }
            catch (ConfigurationException ex) when (!newer)
            {
                // Our own validation messages never contain the saved values.
                _log("Saved setup could not be read: " + ex.Message);
                throw new ConfigurationException(Unreadable);
            }
            catch (ConfigurationException ex)
            {
                // Keep the bridge, its pairing and the room; start the other settings afresh.
                var kept = new PairingRecord { Context = record.Context };
                kept.Configuration.Bridge = record.Configuration?.Bridge ?? kept.Configuration.Bridge;
                kept.Configuration.Area = record.Configuration?.Area ?? kept.Configuration.Area;
                kept.Configuration.Tv.AreaSelectedOnTv = record.Configuration?.Tv?.AreaSelectedOnTv ?? false;
                try { kept.Validate(); }
                catch (ConfigurationException)
                {
                    _log("Saved setup from a newer version could not be read: " + ex.Message);
                    throw new ConfigurationException(Newer);
                }
                _log("Settings from a newer version were reset; the pairing was kept.");
                return kept;
            }
        }

        public void Save(PairingRecord record)
        {
            lock (_gate)
            {
                record.Validate();
                string json = JsonConvert.SerializeObject(record);
                try { _write(json); }
                catch (Exception) { throw new ConfigurationException("Could not save pairing on this TV. Try again."); }
                _current = Decode(json);
            }
        }

        public void SaveConfiguration(string context, SyncConfiguration configuration)
        {
            lock (_gate)
            {
                if (_current == null || _current.Context != context || !_current.Ready)
                    throw new ConfigurationException("This pairing has been replaced. Reopen the menu.");
                var next = Copy(_current);
                next.Configuration = configuration;
                Save(next);
            }
        }

        internal static PairingRecord Copy(PairingRecord value) { return Decode(JsonConvert.SerializeObject(value)); }
        private static PairingRecord Decode(string json)
        {
            return JsonConvert.DeserializeObject<PairingRecord>(json,
                new JsonSerializerSettings { MaxDepth = 32, TypeNameHandling = TypeNameHandling.None })
                ?? throw new ConfigurationException("Saved pairing could not be read. Run setup again.");
        }
    }
}
