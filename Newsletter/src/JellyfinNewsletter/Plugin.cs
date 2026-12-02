using System;
using System.Collections.Generic;
using JellyfinNewsletter.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JellyfinNewsletter
{
    public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
    {
        readonly ILogger<Plugin> log;

        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer, ILogger<Plugin> log) : base(applicationPaths, xmlSerializer)
        {
            Instance = this;
            this.log = log;
        }

        public static Plugin Instance { get; private set; }

        public override string Name => "Newsletter";
        public override string Description => "Emails your users the films and episodes added to Jellyfin, on a schedule you set. Telegram too.";
        public override Guid Id => new Guid("1dc06531-e99d-49ce-9e08-d58fac120e5f");

        public IEnumerable<PluginPageInfo> GetPages() => new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html"
            }
        };

        public override void UpdateConfiguration(BasePluginConfiguration configuration)
        {
            var old = Configuration;
            base.UpdateConfiguration(configuration);
            try { NewsletterService.Rearm(old, (PluginConfiguration)configuration, log); }
            catch (Exception e) { log.LogWarning("Newsletter: couldn't re-arm the schedule: {Error}", e.Message); }
        }
    }

    /// <summary>Registers the newsletter service in Jellyfin's dependency injection.</summary>
    public sealed class ServiceRegistrator : IPluginServiceRegistrator
    {
        public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
        {
            serviceCollection.AddSingleton<NewsletterService>();
        }
    }
}
