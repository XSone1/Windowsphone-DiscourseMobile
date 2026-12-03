using System;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using DiscourseMobile.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace DiscourseMobile.Views
{
    public sealed partial class LoginPage : Page
    {
        public LoginPage()
        {
            InitializeComponent();
            ManualModeCombo.SelectedIndex = 0;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            SiteAccount active = App.Settings.GetActiveSite();
            RefreshStatusHeader();

            if (active != null)
            {
                ManualUaBox.Text = active.EffectiveUserAgent;
                if (active.AuthType == DiscourseAuthType.SessionCookie)
                {
                    ManualCookieBox.Text = active.SessionCookie ?? "";
                }
                else if (active.AuthType == DiscourseAuthType.UserApiKey)
                {
                    ManualUserApiKeyBox.Text = active.UserApiKey ?? "";
                    ManualClientIdBox.Text = active.ClientId ?? "";
                }
                else if (active.AuthType == DiscourseAuthType.ApiKey)
                {
                    ManualApiKeyBox.Text = active.ApiKey ?? "";
                    ManualApiUserBox.Text = active.ApiUsername ?? "";
                }
            }

            // If launched via discourse-uwp://auth_redirect?payload=...
            string callbackUri = e.Parameter as string;
            if (!string.IsNullOrWhiteSpace(callbackUri) &&
                callbackUri.IndexOf("payload=", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                PayloadBox.Text = callbackUri;
                LoginPivot.SelectedIndex = 0;
                await DecryptAndVerifyPayloadAsync(callbackUri);
            }
        }

        private void RefreshStatusHeader()
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active != null)
            {
                CurrentStatusText.Text = active.Name + " · " + active.AuthStatusText;
            }
        }

        private void ShowBanner(string message, bool isError)
        {
            StatusBanner.Background = new SolidColorBrush(isError
                ? Color.FromArgb(255, 65, 24, 24)
                : Color.FromArgb(255, 18, 66, 36));
            StatusBannerText.Text = message ?? "";
            StatusBanner.Visibility = Visibility.Visible;
        }

        private async void GenerateAuthUrl_Click(object sender, RoutedEventArgs e)
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null) return;

            BusyRing.IsActive = true;
            try
            {
                string url = await App.RsaAuth.CreateAuthorizationUrlAsync(active, UseProtocolRedirectToggle.IsOn);
                GeneratedUrlBox.Text = url;
                ShowBanner("已生成 RSA-2048 授权链接并保存本地私钥。请打开链接完成授权。", false);
            }
            catch (Exception ex)
            {
                ShowBanner("生成授权链接失败：" + ex.Message, true);
            }
            finally
            {
                BusyRing.IsActive = false;
            }
        }

        private void CopyAuthUrl_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(GeneratedUrlBox.Text))
            {
                ShowBanner("请先点击第 1 步生成授权链接。", true);
                return;
            }
            var dp = new DataPackage();
            dp.SetText(GeneratedUrlBox.Text);
            Clipboard.SetContent(dp);
            ShowBanner("授权链接已复制到剪贴板，可在电脑或任意现代浏览器中打开。", false);
        }

        private async void OpenAuthUrl_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(GeneratedUrlBox.Text))
            {
                ShowBanner("请先点击第 1 步生成授权链接。", true);
                return;
            }
            Uri uri;
            if (Uri.TryCreate(GeneratedUrlBox.Text, UriKind.Absolute, out uri))
            {
                await Launcher.LaunchUriAsync(uri);
            }
        }

        private async void DecryptPayload_Click(object sender, RoutedEventArgs e)
        {
            await DecryptAndVerifyPayloadAsync(PayloadBox.Text);
        }

        private async Task DecryptAndVerifyPayloadAsync(string rawInput)
        {
            BusyRing.IsActive = true;
            DecryptPayloadBtn.IsEnabled = false;
            try
            {
                UserApiKeyDecryptResult res = await App.RsaAuth.DecryptPayloadAsync(rawInput);
                if (!res.Success)
                {
                    ShowBanner(res.ErrorMessage, true);
                    return;
                }

                SiteAccount site = !string.IsNullOrEmpty(res.SiteId)
                    ? App.Settings.FindSiteById(res.SiteId)
                    : App.Settings.GetActiveSite();
                if (site == null) site = App.Settings.GetActiveSite();

                site.AuthType = DiscourseAuthType.UserApiKey;
                site.UserApiKey = res.UserApiKey;
                site.ClientId = res.ClientId ?? "";
                App.ApplySiteAccount(site);

                CurrentUserInfo user = await App.Api.GetCurrentUserAsync();
                if (user != null && !string.IsNullOrEmpty(user.Username))
                {
                    site.Username = user.Username;
                }

                await App.Settings.AddOrUpdateSiteAsync(site);
                RefreshStatusHeader();
                ShowBanner("User API Key 解密并登录成功！" + (user != null ? " 当前身份：@" + user.Username : ""), false);
            }
            finally
            {
                BusyRing.IsActive = false;
                DecryptPayloadBtn.IsEnabled = true;
            }
        }

        private async void PasswordLogin_Click(object sender, RoutedEventArgs e)
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null) return;

            BusyRing.IsActive = true;
            PasswordLoginBtn.IsEnabled = false;
            try
            {
                ApiOperationResult res = await App.Api.LoginWithPasswordAsync(
                    UsernameBox.Text,
                    PasswordBox.Password,
                    TotpBox.Text);

                if (!res.Success)
                {
                    ShowBanner(res.ErrorMessage ?? "登录失败。", true);
                    return;
                }

                await App.Settings.AddOrUpdateSiteAsync(active);
                App.ApplySiteAccount(active);
                RefreshStatusHeader();
                ShowBanner("账号密码登录成功！当前身份：@" + active.Username, false);
            }
            finally
            {
                BusyRing.IsActive = false;
                PasswordLoginBtn.IsEnabled = true;
            }
        }

        private void ManualModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ManualCookiePanel == null) return;
            ComboBoxItem item = ManualModeCombo.SelectedItem as ComboBoxItem;
            string tag = item != null ? (item.Tag as string) : "Cookie";

            ManualCookiePanel.Visibility = tag == "Cookie" ? Visibility.Visible : Visibility.Collapsed;
            ManualUserApiKeyPanel.Visibility = tag == "UserApiKey" ? Visibility.Visible : Visibility.Collapsed;
            ManualApiKeyPanel.Visibility = tag == "ApiKey" ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void SaveManual_Click(object sender, RoutedEventArgs e)
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null) return;

            ComboBoxItem item = ManualModeCombo.SelectedItem as ComboBoxItem;
            string tag = item != null ? (item.Tag as string) : "Cookie";

            if (tag == "Cookie")
            {
                string cookie = (ManualCookieBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(cookie))
                {
                    ShowBanner("请填入 Cookie 字符串。", true);
                    return;
                }
                active.AuthType = DiscourseAuthType.SessionCookie;
                active.SessionCookie = cookie;
                if (!string.IsNullOrWhiteSpace(ManualUaBox.Text))
                {
                    active.CustomUserAgent = ManualUaBox.Text.Trim();
                }
            }
            else if (tag == "UserApiKey")
            {
                string key = (ManualUserApiKeyBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(key))
                {
                    ShowBanner("请填入 User-Api-Key。", true);
                    return;
                }
                active.AuthType = DiscourseAuthType.UserApiKey;
                active.UserApiKey = key;
                active.ClientId = (ManualClientIdBox.Text ?? "").Trim();
            }
            else
            {
                string key = (ManualApiKeyBox.Text ?? "").Trim();
                string user = (ManualApiUserBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(user))
                {
                    ShowBanner("请同时填入 Api-Key 和 Api-Username。", true);
                    return;
                }
                active.AuthType = DiscourseAuthType.ApiKey;
                active.ApiKey = key;
                active.ApiUsername = user;
                active.Username = user;
            }

            App.ApplySiteAccount(active);
            await VerifyAndPersistCurrentSiteAsync(active);
        }

        private async void TestIdentity_Click(object sender, RoutedEventArgs e)
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null) return;
            await VerifyAndPersistCurrentSiteAsync(active);
        }

        private async Task VerifyAndPersistCurrentSiteAsync(SiteAccount active)
        {
            BusyRing.IsActive = true;
            try
            {
                CurrentUserInfo user = await App.Api.GetCurrentUserAsync();
                if (user != null && !string.IsNullOrEmpty(user.Username))
                {
                    active.Username = user.Username;
                    await App.Settings.AddOrUpdateSiteAsync(active);
                    RefreshStatusHeader();
                    ShowBanner("验证通过！已登录身份：@" + user.Username + "（未读通知 " + user.UnreadNotifications + " 条）", false);
                }
                else
                {
                    await App.Settings.AddOrUpdateSiteAsync(active);
                    RefreshStatusHeader();
                    ShowBanner("凭据已保存，但 /session/current.json 未返回登录用户（可能是 Cookie 已过期、缺少 cf_clearance 或 Key 权限不足）。", true);
                }
            }
            finally
            {
                BusyRing.IsActive = false;
            }
        }

        private async void Logout_Click(object sender, RoutedEventArgs e)
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null) return;

            active.AuthType = DiscourseAuthType.None;
            active.Username = "";
            active.UserApiKey = "";
            active.ClientId = "";
            active.ApiKey = "";
            active.ApiUsername = "";
            active.SessionCookie = "";

            await App.Settings.AddOrUpdateSiteAsync(active);
            App.ApplySiteAccount(active);
            RefreshStatusHeader();
            ShowBanner("已清除当前站点的登录凭据。", false);
        }
    }
}
