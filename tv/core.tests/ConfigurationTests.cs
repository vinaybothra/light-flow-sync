using System;
using Newtonsoft.Json.Linq;
using LightFlowSync.Core;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    public class ConfigurationTests
    {
        [Fact]
        public void OutputDefaultsMatchThePythonService()
        {
            var cfg = NativeOracle.Config();
            NativeOracle.EqualJson(NativeOracle.Data["defaults"]["output"], JObject.Parse(cfg.Serialize())["output"]);
        }

        [Theory]
        [InlineData("bridge.clientkey", "not-a-key")]
        [InlineData("bridge.id", "wrong")]
        [InlineData("bridge.ip", "https://unexpected/path")]
        [InlineData("bridge.username", "bad\nheader")]
        [InlineData("bridge.cert_sha256", "short")]
        [InlineData("area.id", "short")]
        [InlineData("output.fit", "squish")]
        public void InvalidConfigurationErrorsNeverEchoSensitiveValues(string path, string value)
        {
            JObject json = JObject.Parse(NativeOracle.Config().Serialize());
            json.SelectToken(path).Replace(value);
            var error = Assert.Throws<ConfigurationException>(() => SyncConfiguration.Parse(json.ToString()));
            Assert.DoesNotContain(value, error.Message);
        }

        [Fact]
        public void UnknownColourAndResponseModesReadAsTheDefault()
        {
            JObject json = JObject.Parse(NativeOracle.Config().Serialize());
            json["tv"]["colour_mode"] = "vivid";
            json["tv"]["response_mode"] = "instant";
            TvSettings tv = SyncConfiguration.Parse(json.ToString()).Tv;
            Assert.Equal(ColourModes.Average, tv.ColourMode);
            Assert.Equal(ResponseModes.Default, tv.ResponseMode);
        }

        [Theory]
        [InlineData("output.rate_hz", 0)]
        [InlineData("output.rate_hz", 26)]
        [InlineData("output.keepalive_hz", 30)]
        [InlineData("output.brightness", -1)]
        [InlineData("output.sigma", 0)]
        [InlineData("bridge.https_port", 0)]
        public void InvalidNumericSettingsCannotStartAStream(string path, double value)
        {
            JObject json = JObject.Parse(NativeOracle.Config().Serialize());
            json.SelectToken(path).Replace(value);
            Assert.Throws<ConfigurationException>(() => SyncConfiguration.Parse(json.ToString()));
        }

        private static string Seed(SyncConfiguration cfg, Guid id)
        { return new JObject { ["provisioning_id"] = id.ToString(), ["configuration"] = JObject.Parse(cfg.Serialize()) }.ToString(); }
    }
}
