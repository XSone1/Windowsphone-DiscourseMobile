using System;
using System.Collections.ObjectModel;
using DiscourseMobile.Models;
using DiscourseMobile.Services;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace DiscourseMobile.Views
{
    public sealed partial class SiteManagerPage : Page
    {
        private readonly ObservableCollection<SiteAccount> _sites = new ObservableCollection<SiteAccount>();
        private bool _initializing;

        public SiteManagerPage()
        {
            InitializeComponent();
            SitesListView.ItemsSource = _sites;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ReloadListAndPrefs();
        }

        private void ReloadListAndPrefs()
        {
            _initializing = true;
            _sites.Clear();
            foreach (SiteAccount s in App.Settings.Sites)
            {
                _sites.Add(s);
            }

            SiteAccount active = App.Settings.GetActiveSite();
            ActiveSiteCertToggle.IsOn = active != null ? active.IgnoreCertificateErrors : true;
            AutoLoadImagesToggle.IsOn = App.Settings.AutoLoadImages;
            FontSizeSlider.Value = App.Settings.PostFontSize;
            _initializing = false;
        }

        private void ShowBanner(string message, bool isError)
        {
            StatusBanner.Background = new SolidColorBrush(isError
                ? Color.FromArgb(255, 65, 24, 24)
                : Color.FromArgb(255, 18, 66, 36));
            StatusBannerText.Text = message ?? "";
            StatusBanner.Visibility = Visibility.Visible;
        }

        private void Site_ItemClick(object sender, ItemClickEventArgs e)
        {
            SiteAccount site = e.ClickedItem as SiteAccount;
            if (site == null) return;
            App.ApplySiteAccount(site);
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
        }

        private async void DeleteSite_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            string siteId = btn != null ? (btn.Tag as string) : null;
            if (string.IsNullOrEmpty(siteId)) return;

            await App.Settings.RemoveSiteAsync(siteId);
            App.ApplySiteAccount(App.Settings.GetActiveSite());
            ReloadListAndPrefs();
            ShowBanner("已删除站点。", false);
        }

        private async void AddSite_Click(object sender, RoutedEventArgs e)
        {
            string url = SiteAccount.NormalizeBaseUrl(NewSiteUrlBox.Text);
            Uri parsed;
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out parsed))
            {
                ShowBanner("请输入有效的站点地址（例如 https://meta.discourse.org）。", true);
                return;
            }

            AddSiteBtn.IsEnabled = false;
            BusyRing.IsActive = true;
            try
            {
                var site = new SiteAccount
                {
                    BaseUrl = url,
                    Name = (NewSiteNameBox.Text ?? "").Trim(),
                    IgnoreCertificateErrors = NewSiteCertToggle.IsOn
                };

                App.ApplySiteAccount(site);
                if (string.IsNullOrWhiteSpace(site.Name))
                {
                    string fetchedTitle = await App.Api.FetchSiteTitleAsync();
                    site.Name = !string.IsNullOrWhiteSpace(fetchedTitle) ? fetchedTitle : parsed.Host;
                }

                await App.Settings.AddOrUpdateSiteAsync(site);
                App.ApplySiteAccount(site);

                NewSiteUrlBox.Text = "";
                NewSiteNameBox.Text = "";
                ReloadListAndPrefs();

                if (Frame.CanGoBack)
                {
                    Frame.GoBack();
                }
            }
            finally
            {
                AddSiteBtn.IsEnabled = true;
                BusyRing.IsActive = false;
            }
        }

        private void PresetMeta_Click(object sender, RoutedEventArgs e)
        {
            NewSiteUrlBox.Text = "https://meta.discourse.org";
            NewSiteNameBox.Text = "Discourse Meta";
        }

        private void PresetLinuxDo_Click(object sender, RoutedEventArgs e)
        {
            NewSiteUrlBox.Text = "https://linux.do";
            NewSiteNameBox.Text = "LINUX DO";
        }

        private async void ActiveSiteCertToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_initializing) return;
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null) return;
            active.IgnoreCertificateErrors = ActiveSiteCertToggle.IsOn;
            await App.Settings.AddOrUpdateSiteAsync(active);
            App.ApplySiteAccount(active);
            ShowBanner("已更新当前站点的旧系统证书兼容设置。", false);
        }

        private void AutoLoadImagesToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_initializing) return;
            App.Settings.AutoLoadImages = AutoLoadImagesToggle.IsOn;
        }

        private void FontSizeSlider_ValueChanged(object sender, Windows.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_initializing) return;
            App.Settings.PostFontSize = e.NewValue;
        }
    }
}
