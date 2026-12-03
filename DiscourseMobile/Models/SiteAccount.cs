using System;
using Windows.Data.Json;

namespace DiscourseMobile.Models
{
    public enum DiscourseAuthType
    {
        None = 0,
        UserApiKey = 1,
        SessionCookie = 2,
        ApiKey = 3
    }

    public class SiteAccount
    {
        public const string DefaultModernUserAgent =
            "Mozilla/5.0 (Linux; Android 13; Mobile) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Mobile Safari/537.36";

        public string Id { get; set; }
        public string Name { get; set; }
        public string BaseUrl { get; set; }
        public DiscourseAuthType AuthType { get; set; }
        public string Username { get; set; }
        public string UserApiKey { get; set; }
        public string ClientId { get; set; }
        public string ApiKey { get; set; }
        public string ApiUsername { get; set; }
        public string SessionCookie { get; set; }
        public bool IgnoreCertificateErrors { get; set; }
        public string CustomUserAgent { get; set; }

        public SiteAccount()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "Discourse";
            BaseUrl = "https://meta.discourse.org";
            AuthType = DiscourseAuthType.None;
            Username = "";
            UserApiKey = "";
            ClientId = "";
            ApiKey = "";
            ApiUsername = "";
            SessionCookie = "";
            IgnoreCertificateErrors = true;
            CustomUserAgent = DefaultModernUserAgent;
        }

        public bool IsLoggedIn
        {
            get
            {
                if (AuthType == DiscourseAuthType.UserApiKey)
                {
                    return !string.IsNullOrWhiteSpace(UserApiKey);
                }
                if (AuthType == DiscourseAuthType.SessionCookie)
                {
                    return !string.IsNullOrWhiteSpace(SessionCookie);
                }
                if (AuthType == DiscourseAuthType.ApiKey)
                {
                    return !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiUsername);
                }
                return false;
            }
        }

        public string AuthStatusText
        {
            get
            {
                if (!IsLoggedIn)
                {
                    return "游客模式（未登录）";
                }
                string userLabel = string.IsNullOrWhiteSpace(Username) ? "已登录" : "@" + Username;
                switch (AuthType)
                {
                    case DiscourseAuthType.UserApiKey:
                        return userLabel + " · User API Key";
                    case DiscourseAuthType.SessionCookie:
                        return userLabel + " · Cookie 会话";
                    case DiscourseAuthType.ApiKey:
                        return userLabel + " · API Key";
                    default:
                        return userLabel;
                }
            }
        }

        public string EffectiveUserAgent
        {
            get
            {
                return string.IsNullOrWhiteSpace(CustomUserAgent)
                    ? DefaultModernUserAgent
                    : CustomUserAgent.Trim();
            }
        }

        public static string NormalizeBaseUrl(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return "";
            }
            string url = input.Trim();
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                url = "https://" + url;
            }
            while (url.EndsWith("/"))
            {
                url = url.Substring(0, url.Length - 1);
            }
            return url;
        }

        public JsonObject ToJson()
        {
            var obj = new JsonObject();
            obj["id"] = JsonValue.CreateStringValue(Id ?? "");
            obj["name"] = JsonValue.CreateStringValue(Name ?? "");
            obj["baseUrl"] = JsonValue.CreateStringValue(BaseUrl ?? "");
            obj["authType"] = JsonValue.CreateNumberValue((int)AuthType);
            obj["username"] = JsonValue.CreateStringValue(Username ?? "");
            obj["userApiKey"] = JsonValue.CreateStringValue(UserApiKey ?? "");
            obj["clientId"] = JsonValue.CreateStringValue(ClientId ?? "");
            obj["apiKey"] = JsonValue.CreateStringValue(ApiKey ?? "");
            obj["apiUsername"] = JsonValue.CreateStringValue(ApiUsername ?? "");
            obj["sessionCookie"] = JsonValue.CreateStringValue(SessionCookie ?? "");
            obj["ignoreCert"] = JsonValue.CreateBooleanValue(IgnoreCertificateErrors);
            obj["customUa"] = JsonValue.CreateStringValue(CustomUserAgent ?? DefaultModernUserAgent);
            return obj;
        }

        public static SiteAccount FromJson(JsonObject obj)
        {
            var site = new SiteAccount();
            site.Id = JsonHelper.GetString(obj, "id", site.Id);
            site.Name = JsonHelper.GetString(obj, "name", "Discourse");
            site.BaseUrl = NormalizeBaseUrl(JsonHelper.GetString(obj, "baseUrl", ""));
            site.AuthType = (DiscourseAuthType)JsonHelper.GetInt(obj, "authType", 0);
            site.Username = JsonHelper.GetString(obj, "username", "");
            site.UserApiKey = JsonHelper.GetString(obj, "userApiKey", "");
            site.ClientId = JsonHelper.GetString(obj, "clientId", "");
            site.ApiKey = JsonHelper.GetString(obj, "apiKey", "");
            site.ApiUsername = JsonHelper.GetString(obj, "apiUsername", "");
            site.SessionCookie = JsonHelper.GetString(obj, "sessionCookie", "");
            site.IgnoreCertificateErrors = JsonHelper.GetBool(obj, "ignoreCert", true);
            site.CustomUserAgent = JsonHelper.GetString(obj, "customUa", DefaultModernUserAgent);
            return site;
        }
    }
}
