using System;
using System.Collections.Generic;
using LightFlowSync.Panel;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    public class CaptureHealthTests
    {
        [Fact]
        public void HealthyPausedAndBriefFailuresReportNothing()
        {
            var health = new CaptureHealth();
            Assert.Equal("", health.Status);
            health.Attempt(true, true, 10);
            health.Attempt(false, false, 10.1);
            health.Attempt(false, false, 14.9);
            Assert.Equal("", health.Status);
            health.Attempt(true, true, 15);
            health.Attempt(false, false, 19.9);
            Assert.Equal("", health.Status);
        }

        [Fact]
        public void RefusedRetriesBetweenSampledPicturesNeverReport()
        {
            // Copy-protected video: a full frame is refused every two seconds while
            // the TV's color sampler supplies the picture in between.
            var health = new CaptureHealth();
            for (double at = 0; at < 60; at += 2)
            {
                health.Attempt(false, false, at);
                Assert.Equal("", health.Status);
                health.Attempt(true, true, at + 0.2);
                health.Attempt(true, true, at + 1.9);
            }
            Assert.Equal("", health.Status);
            // The sampler stops answering: the refusal is reported after the usual wait.
            health.Attempt(false, false, 60);
            health.Attempt(false, false, 60 + CaptureHealth.ReportAfterSeconds);
            Assert.Equal(CaptureHealth.Rejected, health.Status);
        }

        [Fact]
        public void SustainedRejectionAndEmptyPicturesAreToldApartAndClearOnAPicture()
        {
            var health = new CaptureHealth();
            health.Attempt(false, false, 0);
            health.Attempt(false, false, 5);
            Assert.Equal(CaptureHealth.Rejected, health.Status);
            health.Attempt(true, false, 5.1);
            Assert.Equal(CaptureHealth.Blank, health.Status);
            health.Attempt(true, true, 5.2);
            Assert.Equal("", health.Status);
            health.Attempt(true, false, 6);
            health.Attempt(true, false, 11);
            Assert.Equal(CaptureHealth.Blank, health.Status);
            health.Paused();
            Assert.Equal("", health.Status);
            health.Attempt(true, false, 12);
            Assert.Equal("", health.Status);
        }

        [Fact]
        public void AMissingLibraryIsReportedAtOnceAndSurvivesPausing()
        {
            var health = new CaptureHealth();
            health.MarkUnavailable();
            health.Paused();
            Assert.Equal(CaptureHealth.Unavailable, health.Status);
            health.Attempt(true, true, 1);
            Assert.Equal("", health.Status);
        }

        [Fact]
        public void CapturesOfTheOpenMenuNeitherClearNorStartAReport()
        {
            bool menu = false;
            var health = new CaptureHealth(() => menu);
            health.Attempt(true, false, 0);
            health.Attempt(true, false, 6);
            menu = true;
            health.Attempt(true, true, 7);
            Assert.Equal(CaptureHealth.Blank, health.Status);
            menu = false;
            health.Attempt(true, true, 8);
            Assert.Equal("", health.Status);
            health.Attempt(false, false, 9);
            menu = true;
            health.Attempt(false, false, 30);
            menu = false;
            health.Attempt(false, false, 31);
            Assert.Equal("", health.Status);
            Assert.Throws<ArgumentException>(() => health.Attempt(true, true, double.NaN));
        }

        [Fact]
        public void TheReplyCarriesAProblemOnlyWhenThereIsOne()
        {
            var fields = new Dictionary<string, string>();
            PanelProtocol.WriteStatus((k, v) => fields.Add(k, v), true, false, "waiting", "Room", "", "", "", captureProblem: "");
            Assert.False(fields.ContainsKey("capture_problem"));
            fields.Clear();
            PanelProtocol.WriteStatus((k, v) => fields.Add(k, v), true, false, "waiting", "Room", "", "", "", captureProblem: CaptureHealth.Unavailable);
            Assert.Equal("unavailable", fields["capture_problem"]);
        }
    }
}
