using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using Windows.Storage;
using Windows.Storage.Pickers;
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

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ReloadListAndPrefs();
            await RefreshWallpaperAsync();
        }

        private async Task RefreshWallpaperAsync()
        {
            var bmp = await App.Settings.LoadWallpaperBitmapAsync();
            WallpaperImage.Source = bmp;
            WallpaperScrim.Visibility = bmp != null ? Visibility.Visible : Visibility.Collapsed;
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
            TileOpacitySlider.Value = Math.Round(App.Settings.TileOpacity * 100.0);
            LiveTileToggle.IsOn = App.Settings.EnableLiveTile;
            _initializing = false;
        }

        private void ShowBanner(string message, bool isError)
        {
            StatusBanner.Background = new SolidColorBrush(isError
                ? Color.FromArgb(204, 74, 20, 20)
                : Color.FromArgb(204, 22, 74, 40));
            StatusBannerText.Text = message ?? "";
            StatusBanner.Visibility = Visibility.Visible;
        }

        private async void PickWallpaper_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var picker = new FileOpenPicker();
                picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
                picker.ViewMode = PickerViewMode.Thumbnail;
                picker.FileTypeFilter.Add(".jpg");
                picker.FileTypeFilter.Add(".jpeg");
                picker.FileTypeFilter.Add(".png");

                StorageFile file = await picker.PickSingleFileAsync();
                if (file != null)
                {
                    await App.Settings.SaveWallpaperAsync(file);
                    await RefreshWallpaperAsync();
                    ShowBanner("已应用背景壁纸！拖动下方「磁贴不透明度」可实时预览透底效果。", false);
                }
            }
            catch (Exception ex)
            {
                ShowBanner("选择壁纸失败：" + ex.Message, true);
            }
        }

        private async void ClearWallpaper_Click(object sender, RoutedEventArgs e)
        {
            await App.Settings.ClearWallpaperAsync();
            await RefreshWallpaperAsync();
            ShowBanner("已清除背景壁纸，恢复纯黑 OLED 底色。", false);
        }

        private void TileOpacitySlider_ValueChanged(object sender, Windows.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_initializing) return;
            App.Settings.TileOpacity = e.NewValue / 100.0;
        }

        private void LiveTileToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_initializing) return;
            App.Settings.EnableLiveTile = LiveTileToggle.IsOn;
            ShowBanner(LiveTileToggle.IsOn ? "已开启开始屏幕透明动态磁贴更新。" : "已关闭动态磁贴并清空磁贴内容。", false);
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
