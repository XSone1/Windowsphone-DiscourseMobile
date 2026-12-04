using System;
using System.Text;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using Windows.Data.Json;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Storage.Streams;

namespace DiscourseMobile.Services
{
    public class UserApiKeyDecryptResult
    {
        public bool Success { get; set; }
        public string UserApiKey { get; set; }
        public string ClientId { get; set; }
        public string SiteId { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class RsaUserApiAuthService
    {
        private readonly AppSettingsService _settings;

        public RsaUserApiAuthService(AppSettingsService settings)
        {
            _settings = settings;
        }

        /// <summary>
        /// Generates a 2048-bit RSA keypair using native WinRT Crypto (14393+),
        /// persists the private key for app-suspension safety, and returns the
        /// Discourse /user-api-key/new authorization URL.
        /// </summary>
        public async Task<string> CreateAuthorizationUrlAsync(SiteAccount site, bool includeProtocolRedirect)
        {
            AsymmetricKeyAlgorithmProvider rsa = AsymmetricKeyAlgorithmProvider.OpenAlgorithm(
                AsymmetricAlgorithmNames.RsaPkcs1);
            CryptographicKey keyPair = rsa.CreateKeyPair(2048);

            IBuffer pubKeyBuffer = keyPair.ExportPublicKey(CryptographicPublicKeyBlobType.X509SubjectPublicKeyInfo);
            IBuffer privKeyBuffer = keyPair.Export(CryptographicPrivateKeyBlobType.Pkcs8RawPrivateKeyInfo);

            string pubBase64 = CryptographicBuffer.EncodeToBase64String(pubKeyBuffer);
            string privBase64 = CryptographicBuffer.EncodeToBase64String(privKeyBuffer);
            string publicKeyPem = FormatPem("PUBLIC KEY", pubBase64);

            string clientId = "discourse-uwp-" + Guid.NewGuid().ToString("N");
            string nonce = Guid.NewGuid().ToString("N");

            var pending = new PendingUserApiAuth
            {
                SiteId = site.Id,
                SiteBaseUrl = site.BaseUrl,
                ClientId = clientId,
                Nonce = nonce,
                PrivateKeyPkcs8Base64 = privBase64
            };
            await _settings.SavePendingAuthAsync(pending);

            var sb = new StringBuilder();
            sb.Append(site.BaseUrl);
            sb.Append("/user-api-key/new");
            sb.Append("?application_name=").Append(Uri.EscapeDataString("Discourse Mobile UWP"));
            sb.Append("&client_id=").Append(Uri.EscapeDataString(clientId));
            sb.Append("&scopes=").Append(Uri.EscapeDataString("read,write,notifications,session_info"));
            sb.Append("&public_key=").Append(Uri.EscapeDataString(publicKeyPem));
            sb.Append("&nonce=").Append(Uri.EscapeDataString(nonce));
            if (includeProtocolRedirect)
            {
                sb.Append("&auth_redirect=").Append(Uri.EscapeDataString("discourse-uwp://auth_redirect"));
            }

            return sb.ToString();
        }

        /// <summary>
        /// Decrypts the RSAES-PKCS1-v1_5 Base64 payload returned by Discourse User API Key flow.
        /// Accepts either the raw Base64 payload or a full discourse-uwp:// callback URL.
        /// </summary>
        public async Task<UserApiKeyDecryptResult> DecryptPayloadAsync(string rawPayloadOrUrl)
        {
            if (string.IsNullOrWhiteSpace(rawPayloadOrUrl))
            {
                return new UserApiKeyDecryptResult
                {
                    Success = false,
                    ErrorMessage = "请先粘贴 Discourse 返回的加密授权口令。"
                };
            }

            PendingUserApiAuth pending = await _settings.LoadPendingAuthAsync();
            if (pending == null || string.IsNullOrEmpty(pending.PrivateKeyPkcs8Base64))
            {
                return new UserApiKeyDecryptResult
                {
                    Success = false,
                    ErrorMessage = "未找到本次授权对应的本地 RSA 私钥，请重新点击「生成授权链接」。"
                };
            }

            string base64Payload = ExtractBase64Payload(rawPayloadOrUrl);
            if (string.IsNullOrWhiteSpace(base64Payload))
            {
                return new UserApiKeyDecryptResult
                {
                    Success = false,
                    ErrorMessage = "无法从输入中提取有效的 Base64 授权密文。"
                };
            }

            try
            {
                AsymmetricKeyAlgorithmProvider rsa = AsymmetricKeyAlgorithmProvider.OpenAlgorithm(
                    AsymmetricAlgorithmNames.RsaPkcs1);
                IBuffer privKeyBuffer = CryptographicBuffer.DecodeFromBase64String(pending.PrivateKeyPkcs8Base64);
                CryptographicKey privateKey = rsa.ImportKeyPair(privKeyBuffer, CryptographicPrivateKeyBlobType.Pkcs8RawPrivateKeyInfo);

                IBuffer encryptedBuffer = CryptographicBuffer.DecodeFromBase64String(base64Payload);
                IBuffer decryptedBuffer = CryptographicEngine.Decrypt(privateKey, encryptedBuffer, null);
                string decryptedJson = CryptographicBuffer.ConvertBinaryToString(BinaryStringEncoding.Utf8, decryptedBuffer);

                JsonObject obj = JsonHelper.TryParseObject(decryptedJson);
                if (obj == null)
                {
                    return new UserApiKeyDecryptResult
                    {
                        Success = false,
                        ErrorMessage = "解密后的内容不是有效的 JSON。"
                    };
                }

                string key = JsonHelper.GetString(obj, "key");
                string returnedNonce = JsonHelper.GetString(obj, "nonce");

                if (string.IsNullOrWhiteSpace(key))
                {
                    return new UserApiKeyDecryptResult
                    {
                        Success = false,
                        ErrorMessage = "解密成功但缺少 key 字段。"
                    };
                }

                if (!string.IsNullOrEmpty(pending.Nonce) &&
                    !string.IsNullOrEmpty(returnedNonce) &&
                    !string.Equals(pending.Nonce, returnedNonce, StringComparison.Ordinal))
                {
                    return new UserApiKeyDecryptResult
                    {
                        Success = false,
                        ErrorMessage = "安全校验失败（nonce 不匹配），请重新生成授权链接。"
                    };
                }

                await _settings.ClearPendingAuthAsync();

                return new UserApiKeyDecryptResult
                {
                    Success = true,
                    UserApiKey = key,
                    ClientId = pending.ClientId,
                    SiteId = pending.SiteId
                };
            }
            catch (Exception ex)
            {
                return new UserApiKeyDecryptResult
                {
                    Success = false,
                    ErrorMessage = "RSA 解密失败（请确认粘贴完整，且使用的是刚生成的授权链接）：" + ex.Message
                };
            }
        }

        private static string ExtractBase64Payload(string input)
        {
            string trimmed = input.Trim();
            int payloadIdx = trimmed.IndexOf("payload=", StringComparison.OrdinalIgnoreCase);
            if (payloadIdx >= 0)
            {
                string part = trimmed.Substring(payloadIdx + 8);
                int ampIdx = part.IndexOf('&');
                if (ampIdx >= 0)
                {
                    part = part.Substring(0, ampIdx);
                }
                trimmed = Uri.UnescapeDataString(part);
            }

            // Discourse often inserts spaces/newlines into the displayed Base64 block
            var sb = new StringBuilder(trimmed.Length);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (!char.IsWhiteSpace(c))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string FormatPem(string label, string base64)
        {
            var sb = new StringBuilder();
            sb.Append("-----BEGIN ").Append(label).Append("-----\n");
            for (int i = 0; i < base64.Length; i += 64)
            {
                int len = Math.Min(64, base64.Length - i);
                sb.Append(base64.Substring(i, len)).Append('\n');
            }
            sb.Append("-----END ").Append(label).Append("-----\n");
            return sb.ToString();
        }
    }
}
