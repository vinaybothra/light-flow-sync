using System;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    public sealed class LinkButtonNotPressedException : BridgeException
    { public LinkButtonNotPressedException() : base("Press the round link button on your Hue Bridge.") { } }

    // Intentionally not used as a status DTO.
    public sealed class BridgeCredentials
    {
        public string Username { get; }
        public string ClientKey { get; }
        public BridgeCredentials(string username, string clientKey) { Username = username; ClientKey = clientKey; }
    }

    public sealed class PairingBridge
    {
        public string Id { get; }
        public string Ip { get; }
        public string Name { get; }
        /// <summary>Model id as the bridge reports it, for example "BSB002". Empty when unknown.</summary>
        public string Model { get; }
        [JsonConstructor]
        public PairingBridge(string id, string ip, string name, string model = null)
        {
            Id = id; Ip = ip;
            Name = new string((string.IsNullOrWhiteSpace(name) ? "Hue Bridge" : name)
                .Where(c => !char.IsControl(c)).Take(48).ToArray());
            Model = new string((model ?? "").Where(c => c < 128 && char.IsLetterOrDigit(c)).Take(16).ToArray());
        }
    }

    public interface IHuePairingNetwork
    {
        PairingBridge[] Discover(CancellationToken token);
        PairingBridge Probe(string ip, CancellationToken token);
        BridgeCredentials Pair(BridgeSettings bridge, Action<string> savePin, CancellationToken token);
        EntertainmentArea[] Areas(BridgeSettings bridge, CancellationToken token);
        /// <summary>Flashes every light of an area in the two find colours. Returns the lights it flashed.</summary>
        string[] FlashArea(BridgeSettings bridge, string areaId, CancellationToken token);
        /// <summary>Ends a flash early. A light that does not answer is skipped.</summary>
        void StopFlash(BridgeSettings bridge, string[] lights, CancellationToken token);
    }

    public sealed class HuePairingNetwork : IHuePairingNetwork
    {
        public PairingBridge[] Discover(CancellationToken token) { return BridgeDiscovery.All(token); }
        public PairingBridge Probe(string ip, CancellationToken token)
        {
            return BridgeDiscovery.Probe(ip, token)
                ?? throw new BridgeConnectionException("No Hue Bridge answered at that address. Check its IP in the Hue app.");
        }
        public BridgeCredentials Pair(BridgeSettings settings, Action<string> savePin, CancellationToken token)
        {
            using (var bridge = new BridgeClient(settings, new BridgeTrust(settings.Id, settings.CertificateSha256, savePin)))
            {
                bridge.VerifyIdentity(token);
                return bridge.Pair(token);
            }
        }
        public EntertainmentArea[] Areas(BridgeSettings settings, CancellationToken token)
        {
            using (var bridge = new BridgeClient(settings, new BridgeTrust(settings.Id, settings.CertificateSha256, null)))
            {
                bridge.VerifyIdentity(token);
                return EntertainmentArea.FromBridge(bridge.Areas(token));
            }
        }
        public string[] FlashArea(BridgeSettings settings, string areaId, CancellationToken token)
        {
            using (var bridge = new BridgeClient(settings, new BridgeTrust(settings.Id, settings.CertificateSha256, null)))
            {
                bridge.VerifyIdentity(token);
                JObject area = bridge.Area(areaId, token);
                string[] lights = bridge.FixtureLights(area, token).Where(l => l != null).Distinct().ToArray();
                foreach (string light in lights)
                    bridge.Signal(light, "alternating", LightFinding.AreaFlashMs, LightFinding.Colours, token);
                return lights;
            }
        }
        public void StopFlash(BridgeSettings settings, string[] lights, CancellationToken token)
        {
            using (var bridge = new BridgeClient(settings, new BridgeTrust(settings.Id, settings.CertificateSha256, null)))
            {
                bridge.VerifyIdentity(token);
                foreach (string light in lights)
                    try { bridge.Signal(light, "no_signal", 0, null, token); }
                    catch (BridgeIdentityException) { throw; }
                    catch (BridgeException) { }
            }
        }
    }
}
