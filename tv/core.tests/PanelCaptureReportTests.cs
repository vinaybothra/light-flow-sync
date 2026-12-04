using System;
using System.Collections.Generic;
using System.Linq;
using LightFlowSync.Panel;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    // The capture report exists only when a diagnostic service sends one.
    // Without it the panel and its replies must be exactly as before.
    public class PanelCaptureReportTests
    {
        private static Dictionary<string, string> Reply(string capture)
        {
            var fields = new Dictionary<string, string>();
            PanelProtocol.WriteStatus((key, value) =>
            {
                if (string.IsNullOrEmpty(value)) throw new ArgumentNullException(nameof(value)); // Tizen 5 contract
                fields.Add(key, value);
            }, true, true, "streaming", "Living room", "sent=25.0Hz", null, null, capture: capture);
            return fields;
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void NormalServiceReplyHasNoCaptureField(string capture)
        { Assert.False(Reply(capture).ContainsKey("capture")); }

        [Fact]
        public void DiagnosticReportSurvivesTheReplyUnchanged()
        {
            const string report = "TEST BUILD capture-measurement · marker decode on\nWindow 1 open: active 61.24s";
            var fields = Reply(report);
            Assert.Equal(report, fields["capture"]);
            Assert.Equal("sent=25.0Hz", fields["stats"]);
        }
    }
}
