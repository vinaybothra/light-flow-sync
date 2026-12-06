using System.Collections.Generic;
using LightFlowSync.Core;
using LightFlowSync.Panel;
using Newtonsoft.Json.Linq;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    public class TvInfoTests
    {
        // The shape a Samsung TV's device API answers with; ids, names and addresses made up.
        private const string Reply = @"{""device"":{""FrameTVSupport"":""false"",""OS"":""Tizen"",""PowerState"":""on"",
            ""countryCode"":""GB"",""description"":""Samsung DTV RCR"",""developerIP"":""192.0.2.10"",""developerMode"":""1"",
            ""duid"":""uuid:00000000-0000-0000-0000-000000000000"",""firmwareVersion"":""Unknown"",""id"":""uuid:x"",
            ""ip"":""192.0.2.20"",""model"":""24_PONTUSM_UHD"",""modelName"":""QE55Q60DAUXXU"",""name"":""[TV] Living room"",
            ""networkType"":""wireless"",""resolution"":""3840x2160"",""ssid"":""home"",""udn"":""uuid:y"",""wifiMac"":""00:00:00:00:00:00""},
            ""name"":""[TV] Living room"",""type"":""Samsung SmartTV"",""version"":""2.0.25""}";

        [Fact]
        public void OnlyTheModelYearPictureAndNetworkAreCopied()
        {
            JObject info = TvInfo.Parse(Reply);
            NativeOracle.EqualJson(JObject.Parse(@"{""model"":""QE55Q60DAUXXU"",""year"":2024,""resolution"":""3840x2160"",""network"":""wireless""}"), info);
            string json = TvInfo.ToJson(info, "9.0");
            Assert.Equal(@"{""model"":""QE55Q60DAUXXU"",""year"":2024,""resolution"":""3840x2160"",""network"":""wireless"",""tizen"":""9.0""}", json);
            foreach (string secret in new[] { "192.0.2", "uuid", "Living", "home", "00:00" }) Assert.DoesNotContain(secret, json);
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("[]")]
        [InlineData(@"{""device"":""text""}")]
        public void AReplyThatIsNotTheDeviceApiGivesNothing(string reply)
        {
            Assert.Null(TvInfo.Parse(reply));
        }

        [Fact]
        public void OddOrMissingFieldsAreLeftOut()
        {
            JObject info = TvInfo.Parse(@"{""device"":{""modelName"":""<b>bad</b>"",""model"":""PONTUS"",""firmwareVersion"":""T-PTMDEUC-1450.6"",
                ""resolution"":""big"",""networkType"":""bluetooth""}}");
            NativeOracle.EqualJson(JObject.Parse(@"{""firmware"":""T-PTMDEUC-1450.6""}"), info);
            Assert.Null(TvInfo.ToJson(new JObject(), null));
            Assert.Equal(@"{""tizen"":""5.0""}", TvInfo.ToJson(null, "5.0"));
            Assert.Null(TvInfo.ToJson(null, "5.0 <script>"));
        }

        [Fact]
        public void TheStatusCarriesTheTvOnlyWhenKnown()
        {
            var pairs = new Dictionary<string, string>();
            PanelProtocol.WriteStatus((k, v) => pairs.Add(k, v), true, true, "streaming", "Room", "", "", "", tv: @"{""year"":2024}");
            Assert.Equal(@"{""year"":2024}", pairs["tv"]);
            pairs.Clear();
            PanelProtocol.WriteStatus((k, v) => pairs.Add(k, v), true, true, "streaming", "Room", "", "", "");
            Assert.False(pairs.ContainsKey("tv"));
        }
    }
}
