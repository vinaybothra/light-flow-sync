using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using LightFlowSync.Core;
using LightFlowSync.Panel;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    public class AreaSelectionTests
    {
        static JArray Cases => (JArray)JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "fixtures", "area-listing.json")))["cases"];

        [Fact]
        public void ListingMatchesPythonRequestsResponsesAndErrors()
        {
            foreach (JToken fixture in Cases)
            {
                var handler = new ScriptedHttp { Respond = _ => ScriptedHttp.Json(fixture["payload"].ToString()) };
                using var client = new BridgeClient(NativeOracle.Config().Bridge, handler);
                if ((bool)fixture["failed"]) Assert.Throws<BridgeException>(() => client.Areas(CancellationToken.None));
                else NativeOracle.EqualJson(fixture["result"], client.Areas(CancellationToken.None));
                NativeOracle.EqualJson(fixture["requests"], new JArray(handler.Requests));
                Assert.Equal(new[] { true }, handler.Authenticated);
            }
        }

        [Fact]
        public void PickerSortsUsableAreasAndOnlyPublishesAnonymousDisplayData()
        {
            var resources = (JArray)Cases[0]["result"].DeepClone();
            resources.Add(new JObject { ["id"] = "invalid-id", ["metadata"] = new JObject { ["name"] = "Broken" } });
            resources.Add(new JObject { ["id"] = Guid.NewGuid().ToString(), ["channels"] = new JArray() });
            resources.Add(resources[0].DeepClone());
            var options = EntertainmentArea.FromBridge(resources);
            Assert.Equal(new[] { "Downstairs", "Upstairs" }, options.Select(a => a.Name));
            var json = JArray.Parse(EntertainmentArea.WriteList(options));
            Assert.All(json.Cast<JObject>(), obj => Assert.Equal(new[] { "id", "name", "lights", "layout", "fixtures" }.Take(obj.ContainsKey("fixtures") ? 5 : 4), obj.Properties().Select(p => p.Name)));
            Assert.Equal(options.Select(a => a.Id), EntertainmentArea.ReadList(json.ToString()).Select(a => a.Id));
        }

        static string Seed(SyncConfiguration cfg) => new JObject { ["provisioning_id"] = Guid.NewGuid().ToString(),
            ["configuration"] = JObject.Parse(cfg.Serialize()) }.ToString();
    }
}
