using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using Windows.Security.Cryptography.Certificates;
using Windows.Storage.Streams;
using Windows.Web.Http;
using Windows.Web.Http.Filters;
using Windows.Web.Http.Headers;

namespace DiscourseMobile.Services
{
    public class HttpResponseData
    {
        public bool IsSuccess { get; set; }
        public int StatusCode { get; set; }
        public string Body { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// High-compatibility UWP HTTP layer tailored for Windows 10 Mobile (1607/1703/1709).
    /// Supports legacy root certificate chain tolerance, modern mobile User-Agent,
    /// User-Api-Key / Api-Key / Session Cookie authentication, and binary image loading.
    /// </summary>
    public class DiscourseHttpClient : IDisposable
    {
        private HttpBaseProtocolFilter _filter;
        private HttpClient _client;
        private SiteAccount _account;
        private string _cachedCsrfToken;

        public SiteAccount Account
        {
            get { return _account; }
        }

        public DiscourseHttpClient(SiteAccount account)
        {
            Configure(account);
        }

        public void Configure(SiteAccount account)
        {
            DisposeClient();
            _account = account ?? new SiteAccount();
            _cachedCsrfToken = null;

            _filter = new HttpBaseProtocolFilter();
            _filter.AllowUI = false;
            _filter.AutomaticDecompression = true;
            _filter.AllowAutoRedirect = true;
            _filter.CacheControl.ReadBehavior = HttpCacheReadBehavior.MostRecent;
            _filter.CacheControl.WriteBehavior = HttpCacheWriteBehavior.NoCache;

            if (_account.IgnoreCertificateErrors)
            {
                // W10M 1607/1709 lacks modern root certificates (e.g. ISRG Root X1, GTS Root R1).
                _filter.IgnorableServerCertificateErrors.Add(ChainValidationResult.Untrusted);
                _filter.IgnorableServerCertificateErrors.Add(ChainValidationResult.Expired);
                _filter.IgnorableServerCertificateErrors.Add(ChainValidationResult.IncompleteChain);
                _filter.IgnorableServerCertificateErrors.Add(ChainValidationResult.RevocationInformationMissing);
                _filter.IgnorableServerCertificateErrors.Add(ChainValidationResult.RevocationFailure);
            }

            ApplyCookiesToFilter();
            _client = new HttpClient(_filter);
        }

        private void ApplyCookiesToFilter()
        {
            if (_account == null || string.IsNullOrWhiteSpace(_account.BaseUrl))
            {
                return;
            }
            Uri baseUri;
            if (!Uri.TryCreate(_account.BaseUrl, UriKind.Absolute, out baseUri))
            {
                return;
            }

            // Clear existing cookies for this host first
            try
            {
                HttpCookieCollection existing = _filter.CookieManager.GetCookies(baseUri);
                foreach (HttpCookie c in existing)
                {
                    _filter.CookieManager.DeleteCookie(c);
                }
            }
            catch
            {
            }

            if (_account.AuthType != DiscourseAuthType.SessionCookie ||
                string.IsNullOrWhiteSpace(_account.SessionCookie))
            {
                return;
            }

            string raw = _account.SessionCookie.Trim();
            if (!raw.Contains("="))
            {
                // User pasted only the _t token value
                SetFilterCookie(baseUri, "_t", raw);
                return;
            }

            string[] pairs = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string pair in pairs)
            {
                int eq = pair.IndexOf('=');
                if (eq > 0)
                {
                    string name = pair.Substring(0, eq).Trim();
                    string value = pair.Substring(eq + 1).Trim();
                    if (!string.IsNullOrEmpty(name))
                    {
                        SetFilterCookie(baseUri, name, value);
                    }
                }
            }
        }

        private void SetFilterCookie(Uri baseUri, string name, string value)
        {
            try
            {
                var cookie = new HttpCookie(name, baseUri.Host, "/");
                cookie.Value = value;
                _filter.CookieManager.SetCookie(cookie);
            }
            catch
            {
            }
        }

        public string ExportCurrentCookiesString()
        {
            if (_filter == null || _account == null || string.IsNullOrWhiteSpace(_account.BaseUrl))
            {
                return "";
            }
            Uri baseUri;
            if (!Uri.TryCreate(_account.BaseUrl, UriKind.Absolute, out baseUri))
            {
                return "";
            }
            var parts = new List<string>();
            try
            {
                HttpCookieCollection cookies = _filter.CookieManager.GetCookies(baseUri);
                foreach (HttpCookie c in cookies)
                {
                    if (!string.IsNullOrEmpty(c.Name) && !string.IsNullOrEmpty(c.Value))
                    {
                        parts.Add(c.Name + "=" + c.Value);
                    }
                }
            }
            catch
            {
            }
            return string.Join("; ", parts);
        }

        public string ResolveUrl(string pathOrUrl)
        {
            if (string.IsNullOrWhiteSpace(pathOrUrl))
            {
                return "";
            }
            string s = pathOrUrl.Trim();
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return s;
            }
            if (s.StartsWith("//"))
            {
                return "https:" + s;
            }
            if (s.StartsWith("/"))
            {
                return _account.BaseUrl + s;
            }
            return _account.BaseUrl + "/" + s;
        }

        public async Task<string> EnsureCsrfTokenAsync(bool forceRefresh = false)
        {
            if (!forceRefresh && !string.IsNullOrEmpty(_cachedCsrfToken))
            {
                return _cachedCsrfToken;
            }
            HttpResponseData res = await SendJsonAsync(HttpMethod.Get, "/session/csrf.json", null, false);
            if (res.IsSuccess)
            {
                var obj = JsonHelper.TryParseObject(res.Body);
                string token = JsonHelper.GetString(obj, "csrf");
                if (!string.IsNullOrEmpty(token))
                {
                    _cachedCsrfToken = token;
                    return token;
                }
            }
            return "";
        }

        public async Task<HttpResponseData> GetJsonAsync(string path)
        {
            return await SendJsonAsync(HttpMethod.Get, path, null, false);
        }

        public async Task<HttpResponseData> PostFormAsync(string path, IDictionary<string, string> fields, bool requireCsrf = true)
        {
            var content = new HttpFormUrlEncodedContent(fields);
            return await SendRequestAsync(HttpMethod.Post, path, content, requireCsrf);
        }

        public async Task<HttpResponseData> PostJsonAsync(string path, string jsonBody, bool requireCsrf = true)
        {
            var content = new HttpStringContent(jsonBody ?? "{}", Windows.Storage.Streams.UnicodeEncoding.Utf8, "application/json");
            return await SendRequestAsync(HttpMethod.Post, path, content, requireCsrf);
        }

        public async Task<HttpResponseData> DeleteAsync(string path, bool requireCsrf = true)
        {
            return await SendRequestAsync(HttpMethod.Delete, path, null, requireCsrf);
        }

        private async Task<HttpResponseData> SendJsonAsync(HttpMethod method, string path, IHttpContent content, bool requireCsrf)
        {
            return await SendRequestAsync(method, path, content, requireCsrf);
        }

        private async Task<HttpResponseData> SendRequestAsync(HttpMethod method, string path, IHttpContent content, bool requireCsrf)
        {
            string fullUrl = ResolveUrl(path);
            Uri uri;
            if (!Uri.TryCreate(fullUrl, UriKind.Absolute, out uri))
            {
                return new HttpResponseData
                {
                    IsSuccess = false,
                    StatusCode = 0,
                    ErrorMessage = "无效的网址：" + fullUrl
                };
            }

            string csrfToken = null;
            if (requireCsrf && _account.AuthType != DiscourseAuthType.UserApiKey && _account.AuthType != DiscourseAuthType.ApiKey)
            {
                csrfToken = await EnsureCsrfTokenAsync(false);
            }

            try
            {
                using (var request = new HttpRequestMessage(method, uri))
                {
                    ApplyCommonHeaders(request, true);
                    if (!string.IsNullOrEmpty(csrfToken))
                    {
                        request.Headers["X-CSRF-Token"] = csrfToken;
                    }
                    if (content != null)
                    {
                        request.Content = content;
                    }

                    using (HttpResponseMessage response = await _client.SendRequestAsync(request))
                    {
                        string body = await response.Content.ReadAsStringAsync();
                        int code = (int)response.StatusCode;
                        if (response.IsSuccessStatusCode)
                        {
                            return new HttpResponseData
                            {
                                IsSuccess = true,
                                StatusCode = code,
                                Body = body
                            };
                        }

                        return new HttpResponseData
                        {
                            IsSuccess = false,
                            StatusCode = code,
                            Body = body,
                            ErrorMessage = BuildFriendlyError(code, body)
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                return new HttpResponseData
                {
                    IsSuccess = false,
                    StatusCode = 0,
                    ErrorMessage = FormatNetworkException(ex)
                };
            }
        }

        public async Task<byte[]> GetBytesAsync(string urlOrPath)
        {
            string fullUrl = ResolveUrl(urlOrPath);
            Uri uri;
            if (!Uri.TryCreate(fullUrl, UriKind.Absolute, out uri))
            {
                return null;
            }
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    ApplyCommonHeaders(request, false);
                    Uri refUri;
                    if (Uri.TryCreate(_account.BaseUrl + "/", UriKind.Absolute, out refUri))
                    {
                        request.Headers.Referer = refUri;
                    }

                    using (HttpResponseMessage response = await _client.SendRequestAsync(request))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            return null;
                        }
                        IBuffer buffer = await response.Content.ReadAsBufferAsync();
                        if (buffer == null || buffer.Length == 0)
                        {
                            return null;
                        }
                        return buffer.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private void ApplyCommonHeaders(HttpRequestMessage request, bool isApiJson)
        {
            request.Headers.UserAgent.Clear();
            request.Headers.UserAgent.TryParseAdd(_account.EffectiveUserAgent);

            if (isApiJson)
            {
                request.Headers.Accept.Clear();
                request.Headers.Accept.Add(new HttpMediaTypeWithQualityHeaderValue("application/json"));
                request.Headers["X-Requested-With"] = "XMLHttpRequest";
            }

            // Only send auth headers to the active Discourse host (avoid leaking credentials to external image CDNs)
            Uri baseUri;
            bool isSameHost = Uri.TryCreate(_account.BaseUrl, UriKind.Absolute, out baseUri) &&
                              string.Equals(request.RequestUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase);

            if (isSameHost)
            {
                if (_account.AuthType == DiscourseAuthType.UserApiKey && !string.IsNullOrWhiteSpace(_account.UserApiKey))
                {
                    request.Headers["User-Api-Key"] = _account.UserApiKey.Trim();
                    if (!string.IsNullOrWhiteSpace(_account.ClientId))
                    {
                        request.Headers["User-Api-Client-Id"] = _account.ClientId.Trim();
                    }
                }
                else if (_account.AuthType == DiscourseAuthType.ApiKey && !string.IsNullOrWhiteSpace(_account.ApiKey))
                {
                    request.Headers["Api-Key"] = _account.ApiKey.Trim();
                    if (!string.IsNullOrWhiteSpace(_account.ApiUsername))
                    {
                        request.Headers["Api-Username"] = _account.ApiUsername.Trim();
                    }
                }
            }
        }

        private static string BuildFriendlyError(int statusCode, string body)
        {
            var obj = JsonHelper.TryParseObject(body);
            if (obj != null)
            {
                var errors = JsonHelper.GetStringList(obj, "errors");
                if (errors.Count > 0)
                {
                    return "HTTP " + statusCode + "：" + string.Join("；", errors);
                }
                string err = JsonHelper.GetString(obj, "error");
                if (!string.IsNullOrEmpty(err))
                {
                    return "HTTP " + statusCode + "：" + err;
                }
            }

            if (statusCode == 403 && body != null &&
                (body.IndexOf("cloudflare", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 body.IndexOf("cf-browser-verification", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 body.IndexOf("Just a moment", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return "HTTP 403：被站点 Cloudflare 防护拦截。请尝试在登录页使用「手动导入凭据」，填入浏览器中的 cf_clearance + _t Cookie 及相同 User-Agent。";
            }

            if (statusCode == 401 || statusCode == 403)
            {
                return "HTTP " + statusCode + "：需要登录或权限不足。";
            }
            if (statusCode == 429)
            {
                return "HTTP 429：请求过于频繁，请稍后再试。";
            }
            if (statusCode == 404)
            {
                return "HTTP 404：目标接口或帖子不存在。";
            }
            return "HTTP " + statusCode + " 请求失败。";
        }

        private static string FormatNetworkException(Exception ex)
        {
            string msg = ex.Message ?? "未知网络错误";
            if (msg.IndexOf("certificate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("0x800B", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "HTTPS 证书验证失败，请在站点管理中开启「兼容旧系统证书」开关。\n" + msg;
            }
            if (msg.IndexOf("0x80072F8F", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("TLS", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "TLS 安全连接握手失败（可能该站点仅支持 TLS 1.3 或特殊加密套件）。\n" + msg;
            }
            return "网络连接失败：" + msg;
        }

        private void DisposeClient()
        {
            if (_client != null)
            {
                _client.Dispose();
                _client = null;
            }
            if (_filter != null)
            {
                _filter.Dispose();
                _filter = null;
            }
        }

        public void Dispose()
        {
            DisposeClient();
        }
    }
}
