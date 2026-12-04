using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using LightFlowSync.Panel;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    /// <summary>
    /// VERSION at the repository root is the one product version. The build
    /// stamps it on the assemblies; the manifests carry it as written there.
    /// </summary>
    public class VersionTests
    {
        static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "VERSION")) && Directory.Exists(Path.Combine(dir.FullName, "tv")))
                    return dir.FullName;
            throw new InvalidOperationException("VERSION not found above " + AppContext.BaseDirectory);
        }

        static string Version() { return File.ReadAllText(Path.Combine(Root(), "VERSION")).Trim(); }

        [Fact]
        public void VersionIsAThreePartNumber()
        {
            Assert.Matches(@"^\d+\.\d+\.\d+$", Version());
        }

        [Theory]
        [InlineData("tv/packaging/config.xml", "<widget [^>]* version=\"([^\"]*)\"")]
        [InlineData("tv/service/tizen-manifest.xml", "<manifest [^>]* version=\"([^\"]*)\"")]
        [InlineData("tv/app/package.json", "\"version\": *\"([^\"]*)\"")]
        public void TheManifestsCarryVersion(string file, string pattern)
        {
            Match match = Regex.Match(File.ReadAllText(Path.Combine(Root(), file)), pattern);
            Assert.True(match.Success, file);
            Assert.Equal(Version(), match.Groups[1].Value);
        }

        [Fact]
        public void TheProtocolReportsTheAssemblysProductVersion()
        {
            string stamped = typeof(PanelProtocol).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
            Assert.Equal(stamped.Split('+')[0], PanelProtocol.Version);
            Assert.DoesNotContain("+", PanelProtocol.Version);
            Assert.NotEqual("", PanelProtocol.Version);
        }
    }
}
