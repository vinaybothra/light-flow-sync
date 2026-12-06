using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using Tizen.Applications;
using LightFlowSync.Core;
using LightFlowSync.Panel;

namespace LightFlowSync.Service
{
    /// <summary>Capture and Hue streaming share this process; no host is needed.</summary>
    class ServiceApp : ServiceApplication
    {
        // The launcher ships in the same package, so its id follows the package id even
        // when an installer renames the package.
        private string _uiAppId;
        private string UiAppId { get { return _uiAppId ?? (_uiAppId = ApplicationInfo.PackageId + ".ui"); } }
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private volatile NativeRuntime _runtime;
        private PairingController _pairing;
        private readonly object _runtimeGate = new object();
        private NativeSyncService Sync { get { return _runtime?.Sync; } }
        private string _startupError = "";
        private volatile string _lastStats = "";
        private static readonly Stopwatch StartupWatch = new Stopwatch();
        private volatile string _loadTiming = "";
        private int _areaRefresh;
        private volatile string _tvInfo;

        protected override void OnCreate()
        {
            base.OnCreate();
            Log("Native Hue service " + PanelProtocol.Version + ": loading settings.");
            string stage = "creating settings store";
            try
            {
                stage = "starting on-TV setup";
                _pairing = new PairingController(new PreferenceConfiguration(Log).Store,
                    new HuePairingNetwork(), StartRuntime, StopRuntime);
                _loadTiming = "Service load " + StartupWatch.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + "s";
                Log("Startup " + _loadTiming);
            }
            catch (ConfigurationException ex) { _startupError = ex.Message; Log(_startupError); }
            catch (Exception ex)
            {
                _startupError = StartupDiagnostics.Describe(ex, stage,
                    AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName()).ToArray());
                Log(_startupError);
            }
            ThreadPool.QueueUserWorkItem(_ => ReadTvInfo());
        }

        /// <summary>
        /// The TV's model, year and software for Diagnostics, from its own device API on
        /// 127.0.0.1 (as the power state) and the platform version. Read once; the device
        /// API may take a minute to answer after the TV starts.
        /// </summary>
        private void ReadTvInfo()
        {
            string tizen = null;
            try { Tizen.System.Information.TryGetValue("http://tizen.org/feature/platform.version", out tizen); }
            catch (Exception) { /* left out */ }
            _tvInfo = TvInfo.ToJson(null, tizen);
            using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                for (int attempt = 0; attempt < 20 && !_stop.IsCancellationRequested; attempt++)
                {
                    try
                    {
                        var device = TvInfo.Parse(http.GetStringAsync(TvPower.Url).Result);
                        if (device != null)
                        {
                            _tvInfo = TvInfo.ToJson(device, tizen);
                            Log("TV " + _tvInfo);
                            return;
                        }
                    }
                    catch (Exception) { /* not answering yet */ }
                    if (_stop.Token.WaitHandle.WaitOne(5000)) return;
                }
        }

        private void Log(string message)
        {
            if (message.StartsWith("sent=", StringComparison.Ordinal)) _lastStats = message;
            Tizen.Log.Info("LightFlowSync", message);
        }

        protected override void OnAppControlReceived(AppControlReceivedEventArgs e)
        {
            base.OnAppControlReceived(e);
            ReceivedAppControl request = e.ReceivedAppControl;
            // Only the bundled panel controls the stream. No LAN control
            // endpoint and no credential-bearing AppControl messages exist.
            string error = "";
            bool known = false;
            try
            {
                known = request.CallerApplicationId == UiAppId;
                if (!known)
                    error = "The Hue service did not recognize its control panel. Restart the TV and reopen Light Flow Sync.";
                else
                {
                    // No release check: the TV makes no request except to the bridge
                    // and to its own device API on 127.0.0.1 for its power state.
                    request.ExtraData.TryGet("setup_context", out string context);
                    if (_pairing != null && context == _pairing.Status.Context)
                    {
                        if (request.ExtraData.TryGet("setup_cancel", out string cancel) && cancel == "true") _pairing.Cancel();
                        if (request.ExtraData.TryGet("setup_action", out string action))
                        {
                            request.ExtraData.TryGet("setup_request", out string id);
                            request.ExtraData.TryGet("setup_value", out string value);
                            _pairing.Request(id, context, action, value);
                        }
                        // Finding lights: the running sync once set up, the setup while an area is chosen.
                        if (request.ExtraData.TryGet("identify", out string find))
                        {
                            if (_pairing.AllowsControls(context)) Sync?.Identify(find);
                            else _pairing.Identify(context, find);
                        }
                        // Old Room/Start packets cannot cross a reset or execute
                        // while a reset worker is releasing the previous bridge.
                        if (_pairing.AllowsControls(context))
                        {
                            var sync = Sync;
                            if (request.ExtraData.TryGet("hold_seconds", out string hold)
                                && double.TryParse(hold, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                                sync?.Hold(seconds);
                            if (request.ExtraData.TryGet("enabled", out string enabled))
                            {
                                if (enabled != "true" && enabled != "false") throw new ArgumentException();
                                sync?.SetEnabled(enabled == "true");
                            }
                            if (request.ExtraData.TryGet("colour_mode", out string mode)) sync?.SetColourMode(mode);
                            if (request.ExtraData.TryGet("response_mode", out string response)) sync?.SetResponseMode(response);
                            if (request.ExtraData.TryGet("brightness", out string brightness)) sync?.SetBrightness(brightness);
                            // The scene first, so choosing "scene" never points at none.
                            if (request.ExtraData.TryGet("tv_off_scene", out string scene)) sync?.SetTvOffScene(scene);
                            if (request.ExtraData.TryGet("when_tv_off", out string tvOff)) sync?.SetWhenTvOff(tvOff);
                            if (request.ExtraData.TryGet("when_still", out string still)) sync?.SetWhenStill(still);
                            if (request.ExtraData.TryGet("picture_shape", out string shape)) sync?.SetPictureShape(shape);
                            if (request.ExtraData.TryGet("active_from", out string activeFrom)) sync?.SetActiveFrom(activeFrom);
                            if (request.ExtraData.TryGet("night_from", out string nightFrom)) sync?.SetNightFrom(nightFrom);
                            if (request.ExtraData.TryGet("dark_scenes", out string dark)) sync?.SetDarkScenes(dark);
                            if (request.ExtraData.TryGet("flash_limit", out string flash)) sync?.SetFlashLimit(flash);
                            if (request.ExtraData.TryGet("dimmer_switch", out string dimmer)) sync?.SetDimmerSwitch(dimmer);
                            if (request.ExtraData.TryGet("light_limit", out string limit)) sync?.SetLightLimit(limit);
                            // Like the brightness preview: sent only while the light's picker is open.
                            request.ExtraData.TryGet("light_limit_preview", out string limitPreview);
                            sync?.PreviewLightLimit(limitPreview);
#if SELF_TEST
                            if (request.ExtraData.TryGet("clock_offset_minutes", out string offset)
                                && double.TryParse(offset, NumberStyles.Float, CultureInfo.InvariantCulture, out double minutes))
                                sync?.SetClockOffset(minutes);
#endif
                            if (request.ExtraData.TryGet("health_refresh", out string health) && health == "true") sync?.RefreshHealth();
                            if (request.ExtraData.TryGet("scenes_refresh", out string scenes) && scenes == "true") sync?.RefreshScenes();
                            // Sent only while the menu's brightness picker is open. A request
                            // without it, including the close request, ends the preview.
                            request.ExtraData.TryGet("brightness_preview", out string preview);
                            sync?.PreviewBrightness(string.IsNullOrEmpty(preview) ? null : preview);
                            if (request.ExtraData.TryGet("areas_refresh", out string refresh) && refresh == "true") RefreshAreas();
                            if (request.ExtraData.TryGet("area_id", out string area)) sync?.SelectArea(area);
                        }
                    }
                }
            }
            catch (ConfigurationException ex) { error = ex.Message; }
            catch (Exception ex)
            {
                error = "Could not apply the control request (" + ex.GetType().Name + ").";
                Log(error);
            }
            // Reply once. A transport failure must not throw out of the Tizen
            // event handler or recursively retry the same broken reply.
            try { Reply(request, error, known); }
            catch (Exception ex) { Log("Could not reply to the panel (" + ex.GetType().Name + ")."); }
        }

        /// <param name="known">Whether the caller is the bundled launcher. Any other
        /// caller is told only the error: no settings, rooms, lights or diagnostics.</param>
        private void Reply(ReceivedAppControl request, string error, bool known)
        {
            if (!request.IsReplyRequest) return;
            var reply = new AppControl();
            if (!known)
            {
                reply.ExtraData.Add("state", "error");
                reply.ExtraData.Add("error", error);
                request.ReplyToLaunchRequest(reply, AppControlReplyResult.Failed);
                return;
            }
            var setup = _pairing?.Status;
            var runtime = _runtime;
            var sync = runtime?.Sync;
            string effectiveError = error != "" ? error : _startupError != "" ? _startupError : sync?.Error;
            string sampler = Sampler.SamplerReport, edge = Sampler.CaptureEdgeReport;
            PanelProtocol.WriteStatus((key, value) => reply.ExtraData.Add(key, value),
                sync != null && sync.Control.Enabled, sync != null && sync.Receiving,
                error != "" || _startupError != "" ? "error" : sync?.State ?? "setup", sync?.AreaName,
                _lastStats, sync?.SettingsWarning, effectiveError,
                _loadTiming + (runtime == null ? "" : "; " + runtime.CaptureTiming)
                    + (string.IsNullOrEmpty(sync?.StartupReport) ? "" : "\n" + sync.StartupReport)
                    + (edge.Length == 0 ? "" : "\n" + edge)
                    + (sampler.Length == 0 ? "" : "\n" + sampler), sync?.ShutdownReport,
                sync?.Control.ColourMode, sync?.AreaId, sync?.AreasJson, sync?.AreasError,
                Volatile.Read(ref _areaRefresh) != 0, sync?.Control.ResponseMode,
                lightColours: sync?.LightColours, captureProblem: runtime?.CaptureHealth.Status,
                brightness: sync?.Control.Brightness, whenTvOff: sync?.WhenTvOff,
                tvOffScene: sync?.TvOffScene, tvOffSceneName: sync?.TvOffSceneName, whenStill: sync?.WhenStill,
                health: sync?.HealthJson, scenes: sync?.ScenesJson,
                pictureShape: sync?.PictureShape, activeFrom: sync?.ActiveFrom, nightFrom: sync?.NightFrom,
                darkScenes: sync?.DarkScenes, flashLimit: sync?.FlashLimit, lightLimits: sync?.LightLimitsJson,
                sunsetKnown: sync != null && sync.SunsetRead ? sync.SunsetKnown : (bool?)null,
                shapeDetected: sync != null && sync.PictureShape == Advanced.PictureShapes.Auto ? Sampler.ShapeDetected : null,
                syncStarts: sync?.SyncStarts, nightActive: sync != null && sync.NightActive, latency: sync?.LatencyJson,
                dimmerLevel: sync?.DimmerLevel ?? 100, switches: sync?.SwitchesJson, tv: _tvInfo);
            if (setup != null)
                PanelProtocol.WriteSetup((key, value) => reply.ExtraData.Add(key, value), setup);
            request.ReplyToLaunchRequest(reply, AppControlReplyResult.Succeeded);
        }

        private void StartRuntime(SyncConfiguration configuration, Action<SyncConfiguration> save)
        {
            lock (_runtimeGate)
            {
                _stop.Token.ThrowIfCancellationRequested();
                if (_runtime != null) throw new ConfigurationException("The previous sync is still stopping. Try reset again.");
                _lastStats = "";
                _runtime = new NativeRuntime(configuration, save, Log);
            }
        }

        private bool StopRuntime()
        {
            lock (_runtimeGate)
            {
                if (_runtime == null) return true;
                if (!_runtime.Stop()) return false;
                _runtime = null; _lastStats = "";
                return true;
            }
        }

        private void RefreshAreas()
        {
            var runtime = _runtime;
            if (runtime == null || Interlocked.CompareExchange(ref _areaRefresh, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { runtime.Sync.RefreshAreas(runtime.Token); }
                finally { Interlocked.Exchange(ref _areaRefresh, 0); }
            });
        }

        protected override void OnTerminate()
        {
            _stop.Cancel(); _pairing?.Cancel();
            lock (_runtimeGate) _runtime?.Stop(false);
            base.OnTerminate();
        }

        static void Main(string[] args) { StartupWatch.Start(); new ServiceApp().Run(args); }
    }
}
