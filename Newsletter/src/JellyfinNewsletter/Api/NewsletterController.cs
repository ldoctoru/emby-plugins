using System;
using System.Linq;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Api;
using MediaNewsletter.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace JellyfinNewsletter.Api
{
    /// <summary>Status, preview and the Send Test / Send Now buttons of the settings page. Administrators only.</summary>
    [ApiController]
    [Route("Newsletter")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public class NewsletterController : ControllerBase
    {
        readonly NewsletterService newsletter;
        readonly ILogger<NewsletterController> log;

        public NewsletterController(NewsletterService newsletter, ILogger<NewsletterController> log)
        {
            this.newsletter = newsletter;
            this.log = log;
        }

        /// <summary>The status boxes: next issue (counts first), last sent, last test, library check.</summary>
        [HttpGet("Status")]
        [Produces(MediaTypeNames.Application.Json)]
        public ActionResult<StatusDto> Status()
        {
            var o = Plugin.Instance.Configuration;
            var state = newsletter.ReadState();
            var dto = new StatusDto();
            try
            {
                var issue = newsletter.NewIssue(o, state, DateTimeOffset.UtcNow);
                var entries = newsletter.Collect(o, issue);
                var s = new Strings(o.Language);
                var recipients = Schedule.ParseRecipients(o.Recipients).Count;
                var next = Timing.NextSlot(DateTime.Now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour);
                dto.NextIssue = Timing.NextIssueText(entries.Count, recipients, Timing.When(o.Frequency, o.Weekday, o.DayOfMonth, o.Hour), next,
                    entries.Take(10).Select(e => e.Title + (e.Detail.Length > 0 ? " (" + e.Detail + ")" : ""))) + " (since " + s.Date(issue.Since) + ")";
                dto.NextIssueLevel = recipients == 0 && !o.TelegramEnabled ? "warning" : entries.Count > 0 ? "ok" : "none";
            }
            catch (Exception e)
            {
                log.LogWarning("Newsletter: status failed: {Error}", e.Message);
                dto.NextIssue = "Couldn't build the preview: " + e.Message;
                dto.NextIssueLevel = "error";
            }

            if (state.LastSentUtc.HasValue)
            {
                dto.LastSent = state.LastSentUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " · " + NewsletterService.Count(state.LastEntries, "entry", "entries") + " to " + NewsletterService.Count(state.LastRecipients, "recipient", "recipients") +
                    (state.LastError.Length > 0 ? " · failed: " + state.LastError : "");
                dto.LastSentLevel = state.LastError.Length > 0 ? "warning" : "ok";
            }
            else
            {
                dto.LastSent = "Never." + (state.LastError.Length > 0 ? " Last error: " + state.LastError : "");
                dto.LastSentLevel = state.LastError.Length > 0 ? "error" : "none";
            }

            if (state.LastTestAt.HasValue)
            {
                dto.LastTest = state.LastTestAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " · " + state.LastTestResult;
                dto.LastTestLevel = state.LastTestOk ? "ok" : "error";
            }
            else
            {
                dto.LastTest = "Not sent yet. Save, then press Send Test.";
                dto.LastTestLevel = "none";
            }

            var libraries = newsletter.LibraryNames();
            var unknown = newsletter.UnknownLibraries(o);
            dto.Libraries = "Film and series libraries on this server: " + (libraries.Count > 0 ? string.Join(", ", libraries) : "none") +
                (unknown.Count > 0 ? ". Not found: " + string.Join(", ", unknown) + " (check the spelling)." : ".");
            dto.LibrariesLevel = unknown.Count > 0 ? "warning" : "ok";
            return dto;
        }

        /// <summary>Sends the next issue, marked as a test, to the test address (and the Telegram chats when Telegram is on).</summary>
        [HttpPost("Test")]
        [Produces(MediaTypeNames.Application.Json)]
        public async Task<ActionResult<RunResultDto>> Test(CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(90));
            try
            {
                var (result, ok) = await newsletter.RunAsync(true, null, cts.Token).ConfigureAwait(false);
                return new RunResultDto { Ok = ok, Result = result };
            }
            catch (Exception e)
            {
                log.LogWarning("Newsletter: test failed: {Error}", e.Message);
                return new RunResultDto { Ok = false, Result = e.Message };
            }
        }

        /// <summary>Sends the issue to every recipient now (only when something new was added).</summary>
        [HttpPost("SendNow")]
        [Produces(MediaTypeNames.Application.Json)]
        public async Task<ActionResult<RunResultDto>> SendNow(CancellationToken ct)
        {
            try
            {
                var (result, ok) = await newsletter.RunAsync(false, null, ct).ConfigureAwait(false);
                log.LogInformation("Newsletter: send now (settings page): {Result}", result);
                return new RunResultDto { Ok = ok, Result = result };
            }
            catch (Exception e)
            {
                log.LogWarning("Newsletter: send now failed: {Error}", e.Message);
                return new RunResultDto { Ok = false, Result = e.Message };
            }
        }

        /// <summary>The next issue as a web page (posters loaded from this server).</summary>
        [HttpGet("Preview")]
        [Produces(MediaTypeNames.Text.Html)]
        public async Task<ContentResult> Preview(CancellationToken ct)
        {
            var baseUrl = Request.Scheme + "://" + Request.Host + Request.PathBase;
            var html = await newsletter.PreviewHtmlAsync(baseUrl, ct).ConfigureAwait(false);
            return Content(html, "text/html; charset=utf-8");
        }
    }

    public sealed class StatusDto
    {
        public string NextIssue { get; set; } = "";
        public string NextIssueLevel { get; set; } = "none";
        public string LastSent { get; set; } = "";
        public string LastSentLevel { get; set; } = "none";
        public string LastTest { get; set; } = "";
        public string LastTestLevel { get; set; } = "none";
        public string Libraries { get; set; } = "";
        public string LibrariesLevel { get; set; } = "ok";
    }

    public sealed class RunResultDto
    {
        public bool Ok { get; set; }
        public string Result { get; set; } = "";
    }
}
