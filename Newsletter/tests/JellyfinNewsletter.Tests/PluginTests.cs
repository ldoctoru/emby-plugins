using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using JellyfinNewsletter;
using JellyfinNewsletter.Configuration;
using MediaNewsletter.Core;
using Xunit;

namespace JellyfinNewsletter.Tests
{
    /// <summary>Checks the Jellyfin glue that unit tests can reach without a server: the settings page, the defaults, the wording.</summary>
    public class PluginTests
    {
        static string ConfigPage()
        {
            var asm = typeof(PluginConfiguration).Assembly;
            using var s = asm.GetManifestResourceStream("JellyfinNewsletter.Configuration.configPage.html");
            Assert.NotNull(s);
            return new StreamReader(s).ReadToEnd();
        }

        [Fact]
        public void SettingsPageHasAFieldForEverySetting()
        {
            var html = ConfigPage();
            var settings = typeof(PluginConfiguration).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(p => p.Name).ToList();
            Assert.True(settings.Count >= 30);
            foreach (var name in settings)
                Assert.Contains("id=\"" + name + "\"", html);
        }

        [Fact]
        public void SettingsPageScriptKnowsEverySetting()
        {
            var html = ConfigPage();
            var script = html.Substring(html.IndexOf("<script", StringComparison.Ordinal));
            foreach (var p in typeof(PluginConfiguration).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                Assert.Matches("['\"]" + p.Name + "['\"]|\\b" + p.Name + ":", script);
        }

        [Fact]
        public void SettingsPageUsesThePluginId()
        {
            var id = Regex.Match(File.ReadAllText(FindSource("Plugin.cs")), "new Guid\\(\"([0-9a-f-]{36})\"\\)").Groups[1].Value;
            Assert.False(string.IsNullOrEmpty(id));
            Assert.Contains("var pluginId = '" + id + "'", ConfigPage());
        }

        [Fact]
        public void EnumOptionsMatchTheEnums()
        {
            var html = ConfigPage();
            foreach (var t in new[] { typeof(Frequency), typeof(Language), typeof(Theme), typeof(PosterMode), typeof(DayOfWeek) })
                foreach (var name in Enum.GetNames(t))
                    Assert.Contains("value=\"" + name + "\"", html);
        }

        [Fact]
        public void DefaultsMatchTheEmbyPlugin()
        {
            var c = new PluginConfiguration();
            Assert.Equal(Frequency.Weekly, c.Frequency);
            Assert.Equal(DayOfWeek.Sunday, c.Weekday);
            Assert.Equal(10, c.Hour);
            Assert.Equal("smtp.gmail.com", c.SmtpHost);
            Assert.Equal(587, c.SmtpPort);
            Assert.True(c.SmtpTls);
            Assert.Equal(PosterMode.Embedded, c.Posters);
            Assert.Equal(20, c.MaxEntries);
            Assert.Equal("", c.ServerUrl);
        }

        [Fact]
        public void CountsUseSingularAndPlural()
        {
            Assert.Equal("1 entry", NewsletterService.Count(1, "entry", "entries"));
            Assert.Equal("0 entries", NewsletterService.Count(0, "entry", "entries"));
            Assert.Equal("3 recipients", NewsletterService.Count(3, "recipient", "recipients"));
        }

        [Fact]
        public void MasksAddressesForTheLog()
        {
            Assert.Equal("li***@pine.ro", NewsletterService.Mask("liviu@pine.ro"));
            Assert.Equal("***", NewsletterService.Mask("nobody"));
        }

        static string FindSource(string file)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "JellyfinNewsletter", file))) dir = dir.Parent;
            Assert.NotNull(dir);
            return Path.Combine(dir.FullName, "src", "JellyfinNewsletter", file);
        }
    }
}
