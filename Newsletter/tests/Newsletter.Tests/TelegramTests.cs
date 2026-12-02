using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediaNewsletter.Core;
using Xunit;

namespace MediaNewsletter.Tests
{
    public class TelegramTests
    {
        static readonly Strings En = new Strings(Language.English);

        static Issue NewIssue(int max = 20) => new Issue
        {
            Title = "What's new on {server}", Intro = "From {from}", ServerName = "Kong<Flix>", ServerUrl = "https://emby.example", MaxEntries = max,
            Since = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero), Until = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero)
        };

        static List<Entry> Entries(int n) => Enumerable.Range(1, n).Select(i => new Entry
        {
            Kind = i % 2 == 0 ? EntryKind.Episodes : EntryKind.Movie, LinkId = i.ToString(), Title = "Title & <" + i + ">", Year = 2026,
            Detail = i % 2 == 0 ? "Season 1 · 1 new episode (E" + i + ")" : ""
        }).ToList();

        [Fact]
        public void MessageEscapesAndLinks()
        {
            var m = TelegramFormat.Messages(NewIssue(), Entries(2), En);
            var text = Assert.Single(m);
            Assert.StartsWith("<b>What's new on Kong&lt;Flix&gt;</b>", text);
            Assert.Contains("<a href=\"https://emby.example/web/index.html#!/item?id=1\"><b>Title &amp; &lt;1&gt;</b></a>", text);
            Assert.Contains("<b>FILMS</b>", text);
            Assert.Contains("<b>SERIES</b>", text);
            Assert.Contains("— Season 1 · 1 new episode (E2)", text);
            Assert.Contains("<i>2026</i>", text);
        }

        [Fact]
        public void LongListsSplitUnderLimitAndCapWithMore()
        {
            var many = Entries(200);
            var m = TelegramFormat.Messages(NewIssue(max: 150), many, En);
            Assert.True(m.Count > 1);
            Assert.All(m, x => Assert.True(x.Length <= TelegramFormat.MessageLimit));
            Assert.Contains("…and 50 more", m.Last());
            Assert.Equal(150, m.Sum(x => x.Split('\n').Count(l => l.StartsWith("• "))));
        }

        [Fact]
        public void CaptionsAndChats()
        {
            Assert.Equal("<b>A &amp; B</b>\nSeason 2", TelegramFormat.Caption(new Entry { Title = "A & B", Detail = "Season 2" }));
            Assert.Equal(new[] { "710404876", "-1001234567890", "@kongflix" }, TelegramFormat.ParseChats("710404876, -1001234567890;@kongflix bad @x 12"));
            Assert.Equal("1234567:***", TelegramFormat.MaskToken("1234567:AAEsecret"));
            Assert.Equal("a\\\"b\\nc", TelegramClient.JsonEsc("a\"b\nc"));
        }

        sealed class FakeTelegram : HttpMessageHandler
        {
            public readonly List<(string Url, string Body)> Calls = new List<(string, string)>();
            public Func<string, string> Answer = url => "{\"ok\":true,\"result\":{}}";

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync();
                Calls.Add((request.RequestUri.ToString(), body));
                var a = Answer(request.RequestUri.ToString());
                return new HttpResponseMessage(a.Contains("\"ok\":true") ? HttpStatusCode.OK : HttpStatusCode.BadRequest)
                { Content = new StringContent(a, Encoding.UTF8, "application/json") };
            }
        }

        [Fact]
        public async Task SendsMessagesThenAlbumsOfTen()
        {
            var fake = new FakeTelegram();
            var client = new TelegramClient("123:SECRET", fake) { Gap = TimeSpan.Zero };
            var photos = Enumerable.Range(1, 12).Select(i => (new byte[] { 0xFF, 0xD8, (byte)i }, "<b>T" + i + "</b>")).ToList();
            var failed = await client.SendIssueAsync(new[] { "710404876" }, new[] { "hello" }, photos, CancellationToken.None);
            Assert.Empty(failed);
            Assert.Equal(new[] { "sendMessage", "sendMediaGroup", "sendMediaGroup" }, fake.Calls.Select(c => c.Url.Split('/').Last()));
            Assert.All(fake.Calls, c => Assert.StartsWith("https://api.telegram.org/bot123:SECRET/", c.Url));
            Assert.Contains("parse_mode=HTML", fake.Calls[0].Body);
            Assert.Contains("attach://p9", fake.Calls[1].Body);
            Assert.Contains("attach://p1", fake.Calls[2].Body);
            Assert.DoesNotContain("attach://p2", fake.Calls[2].Body);
        }

        [Fact]
        public async Task SinglePhotoUsesSendPhoto()
        {
            var fake = new FakeTelegram();
            var client = new TelegramClient("1:X", fake) { Gap = TimeSpan.Zero };
            await client.SendIssueAsync(new[] { "1" }, new string[0], new List<(byte[], string)> { (new byte[] { 1 }, "c") }, CancellationToken.None);
            Assert.EndsWith("sendPhoto", fake.Calls.Single().Url);
        }

        [Fact]
        public async Task ReportsTelegramErrorPerChatWithoutToken()
        {
            var fake = new FakeTelegram { Answer = url => url.Contains("bot123:SECRET") ? "{\"ok\":false,\"description\":\"Bad Request: chat not found\"}" : "{\"ok\":true}" };
            var client = new TelegramClient("123:SECRET", fake) { Gap = TimeSpan.Zero };
            var failed = await client.SendIssueAsync(new[] { "-100", "-200" }, new[] { "x" }, new List<(byte[], string)>(), CancellationToken.None);
            Assert.Equal(2, failed.Count);
            Assert.Equal("-100: sendMessage: Bad Request: chat not found", failed[0]);
            Assert.DoesNotContain("SECRET", string.Join(" ", failed));
        }
    }
}
