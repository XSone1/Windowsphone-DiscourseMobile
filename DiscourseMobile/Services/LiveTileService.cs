using System;
using System.Collections.Generic;
using DiscourseMobile.Models;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace DiscourseMobile.Services
{
    /// <summary>
    /// Pushes crisp Windows 10 Mobile transparent Live Tile updates (Medium, Wide, Large)
    /// without overriding the transparent Start Screen tile background.
    /// </summary>
    public static class LiveTileService
    {
        private static string EscapeXml(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;")
                    .Replace("<", "&lt;")
                    .Replace(">", "&gt;")
                    .Replace("\"", "&quot;")
                    .Replace("'", "&apos;");
        }

        public static void UpdateTopicsTile(string siteName, IList<TopicSummary> topics, bool enabled)
        {
            try
            {
                TileUpdater updater = TileUpdateManager.CreateTileUpdaterForApplication();
                if (!enabled || topics == null || topics.Count == 0)
                {
                    updater.Clear();
                    return;
                }

                updater.EnableNotificationQueue(true);
                updater.Clear();

                string safeSite = EscapeXml(string.IsNullOrWhiteSpace(siteName) ? "Discourse" : siteName);
                int count = Math.Min(3, topics.Count);

                for (int i = 0; i < count; i++)
                {
                    TopicSummary t = topics[i];
                    string title = EscapeXml(t.Title ?? "");
                    string meta = EscapeXml(
                        (string.IsNullOrEmpty(t.CategoryName) ? "" : "[" + t.CategoryName + "] ") +
                        t.ReplyCount + " 回复 · " + t.RelativeTime);

                    string xmlStr =
                        "<tile>" +
                        "<visual branding='name'>" +
                        "  <binding template='TileMedium' displayName='" + safeSite + "'>" +
                        "    <text hint-style='caption' hint-wrap='true' hint-maxLines='3'>" + title + "</text>" +
                        "    <text hint-style='captionSubtle' hint-wrap='false'>" + meta + "</text>" +
                        "  </binding>" +
                        "  <binding template='TileWide' displayName='" + safeSite + "'>" +
                        "    <text hint-style='body' hint-wrap='true' hint-maxLines='2'>" + title + "</text>" +
                        "    <text hint-style='captionSubtle' hint-wrap='false'>" + meta + "</text>" +
                        "  </binding>" +
                        "  <binding template='TileLarge' displayName='" + safeSite + "'>" +
                        "    <text hint-style='subtitle' hint-wrap='true' hint-maxLines='3'>" + title + "</text>" +
                        "    <text hint-style='captionSubtle' hint-wrap='true'>" + meta + "</text>" +
                        "  </binding>" +
                        "</visual>" +
                        "</tile>";

                    var doc = new XmlDocument();
                    doc.LoadXml(xmlStr);
                    updater.Update(new TileNotification(doc));
                }
            }
            catch
            {
                // Never crash app if tile notification service is unavailable
            }
        }

        public static void ClearTile()
        {
            try
            {
                TileUpdateManager.CreateTileUpdaterForApplication().Clear();
            }
            catch
            {
            }
        }
    }
}
