using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using DiscourseMobile.Services;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace DiscourseMobile.Views
{
    public sealed partial class MainPage : Page
    {
        private readonly ObservableCollection<TopicSummary> _latestTopics = new ObservableCollection<TopicSummary>();
        private readonly ObservableCollection<TopicSummary> _topTopics = new ObservableCollection<TopicSummary>();
        private readonly ObservableCollection<CategoryItem> _categories = new ObservableCollection<CategoryItem>();
        private readonly ObservableCollection<TopicSummary> _categoryTopics = new ObservableCollection<TopicSummary>();
        private readonly ObservableCollection<SearchResultItem> _searchResults = new ObservableCollection<SearchResultItem>();
        private readonly ObservableCollection<NotificationItem> _notifications = new ObservableCollection<NotificationItem>();

        private int _latestPage;
        private int _topPage;
        private int _categoryPage;
        private CategoryItem _selectedCategory;
        private string _loadedSiteId;
        private bool _topLoaded;
        private bool _categoriesLoaded;
        private bool _notifsLoaded;

        public MainPage()
        {
            InitializeComponent();
            NavigationCacheMode = NavigationCacheMode.Required;

            LatestListView.ItemsSource = _latestTopics;
            TopListView.ItemsSource = _topTopics;
            CategoriesGridView.ItemsSource = _categories;
            CategoryTopicsListView.ItemsSource = _categoryTopics;
            SearchListView.ItemsSource = _searchResults;
            NotificationsListView.ItemsSource = _notifications;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            await RefreshWallpaperAsync();
            SiteAccount active = App.Settings.GetActiveSite();
            UpdateHeader(active);

            if (active != null && (_loadedSiteId != active.Id || _latestTopics.Count == 0))
            {
                _loadedSiteId = active.Id;
                ResetAllTabs();
                await LoadLatestAsync(true);
            }
        }

        private async Task RefreshWallpaperAsync()
        {
            var bmp = await App.Settings.LoadWallpaperBitmapAsync();
            WallpaperImage.Source = bmp;
            WallpaperScrim.Visibility = bmp != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateHeader(SiteAccount active)
        {
            if (active == null) return;
            SiteTitleText.Text = string.IsNullOrWhiteSpace(active.Name) ? active.BaseUrl : active.Name;
            AuthSubtitleText.Text = active.AuthStatusText + " · " + active.BaseUrl;
        }

        private void ResetAllTabs()
        {
            _latestTopics.Clear();
            _topTopics.Clear();
            _categories.Clear();
            _categoryTopics.Clear();
            _searchResults.Clear();
            _notifications.Clear();
            _latestPage = 0;
            _topPage = 0;
            _categoryPage = 0;
            _selectedCategory = null;
            _topLoaded = false;
            _categoriesLoaded = false;
            _notifsLoaded = false;
            CategoryFilterBar.Visibility = Visibility.Collapsed;
            CategoriesGridView.Visibility = Visibility.Visible;
            CategoryTopicsListView.Visibility = Visibility.Collapsed;
            HideBanner();
        }

        private void ShowBanner(string message)
        {
            StatusBannerText.Text = message ?? "";
            StatusBanner.Visibility = Visibility.Visible;
        }

        private void HideBanner()
        {
            StatusBanner.Visibility = Visibility.Collapsed;
        }

        private async Task LoadLatestAsync(bool reset)
        {
            HideBanner();
            if (reset)
            {
                _latestPage = 0;
                _latestTopics.Clear();
            }
            LatestRing.IsActive = true;
            LoadMoreLatestBtn.Visibility = Visibility.Collapsed;
            try
            {
                TopicsPageResult res = await App.Api.GetTopicsAsync("latest", _latestPage);
                if (!res.Success)
                {
                    ShowBanner(res.ErrorMessage);
                    return;
                }
                foreach (TopicSummary t in res.Topics)
                {
                    _latestTopics.Add(t);
                }
                LoadMoreLatestBtn.Visibility = res.HasMore ? Visibility.Visible : Visibility.Collapsed;

                SiteAccount active = App.Settings.GetActiveSite();
                LiveTileService.UpdateTopicsTile(
                    active != null ? active.Name : "Discourse",
                    _latestTopics,
                    App.Settings.EnableLiveTile);
            }
            finally
            {
                LatestRing.IsActive = false;
            }
        }

        private async Task LoadTopAsync(bool reset)
        {
            HideBanner();
            if (reset)
            {
                _topPage = 0;
                _topTopics.Clear();
            }
            TopRing.IsActive = true;
            LoadMoreTopBtn.Visibility = Visibility.Collapsed;
            try
            {
                TopicsPageResult res = await App.Api.GetTopicsAsync("top", _topPage);
                if (!res.Success)
                {
                    ShowBanner(res.ErrorMessage);
                    return;
                }
                foreach (TopicSummary t in res.Topics)
                {
                    _topTopics.Add(t);
                }
                _topLoaded = true;
                LoadMoreTopBtn.Visibility = res.HasMore ? Visibility.Visible : Visibility.Collapsed;
            }
            finally
            {
                TopRing.IsActive = false;
            }
        }

        private async Task LoadCategoriesAsync(bool force)
        {
            HideBanner();
            CategoryRing.IsActive = true;
            try
            {
                List<CategoryItem> list = await App.Api.GetCategoriesAsync(force);
                _categories.Clear();
                foreach (CategoryItem c in list)
                {
                    _categories.Add(c);
                }
                _categoriesLoaded = true;
            }
            finally
            {
                CategoryRing.IsActive = false;
            }
        }

        private async Task LoadCategoryTopicsAsync(bool reset)
        {
            if (_selectedCategory == null) return;
            HideBanner();
            if (reset)
            {
                _categoryPage = 0;
                _categoryTopics.Clear();
            }
            CategoryRing.IsActive = true;
            LoadMoreCatBtn.Visibility = Visibility.Collapsed;
            try
            {
                TopicsPageResult res = await App.Api.GetTopicsAsync(null, _categoryPage, _selectedCategory);
                if (!res.Success)
                {
                    ShowBanner(res.ErrorMessage);
                    return;
                }
                foreach (TopicSummary t in res.Topics)
                {
                    _categoryTopics.Add(t);
                }
                LoadMoreCatBtn.Visibility = res.HasMore ? Visibility.Visible : Visibility.Collapsed;
            }
            finally
            {
                CategoryRing.IsActive = false;
            }
        }

        private async Task LoadNotificationsAsync()
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null || !active.IsLoggedIn)
            {
                _notifications.Clear();
                NotifLoginHint.Visibility = Visibility.Visible;
                return;
            }
            NotifLoginHint.Visibility = Visibility.Collapsed;
            NotifRing.IsActive = true;
            try
            {
                List<NotificationItem> list = await App.Api.GetNotificationsAsync();
                _notifications.Clear();
                foreach (NotificationItem n in list)
                {
                    _notifications.Add(n);
                }
                _notifsLoaded = true;
            }
            finally
            {
                NotifRing.IsActive = false;
            }
        }

        private async void MainPivot_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int idx = MainPivot.SelectedIndex;
            if (idx == 1 && !_topLoaded)
            {
                await LoadTopAsync(true);
            }
            else if (idx == 2 && !_categoriesLoaded)
            {
                await LoadCategoriesAsync(false);
            }
            else if (idx == 4 && !_notifsLoaded)
            {
                await LoadNotificationsAsync();
            }
        }

        private async void LoadMoreLatest_Click(object sender, RoutedEventArgs e)
        {
            _latestPage++;
            await LoadLatestAsync(false);
        }

        private async void LoadMoreTop_Click(object sender, RoutedEventArgs e)
        {
            _topPage++;
            await LoadTopAsync(false);
        }

        private async void LoadMoreCat_Click(object sender, RoutedEventArgs e)
        {
            _categoryPage++;
            await LoadCategoryTopicsAsync(false);
        }

        private async void Category_ItemClick(object sender, ItemClickEventArgs e)
        {
            CategoryItem cat = e.ClickedItem as CategoryItem;
            if (cat == null) return;
            _selectedCategory = cat;
            SelectedCategoryTitle.Text = cat.Name;
            CategoryFilterBar.Visibility = Visibility.Visible;
            CategoriesGridView.Visibility = Visibility.Collapsed;
            CategoryTopicsListView.Visibility = Visibility.Visible;
            await LoadCategoryTopicsAsync(true);
        }

        private void BackToCategories_Click(object sender, RoutedEventArgs e)
        {
            _selectedCategory = null;
            CategoryFilterBar.Visibility = Visibility.Collapsed;
            CategoryTopicsListView.Visibility = Visibility.Collapsed;
            CategoriesGridView.Visibility = Visibility.Visible;
        }

        private void Topic_ItemClick(object sender, ItemClickEventArgs e)
        {
            TopicSummary topic = e.ClickedItem as TopicSummary;
            if (topic == null) return;
            Frame.Navigate(typeof(TopicDetailPage), topic.Id);
        }

        private void SearchResult_ItemClick(object sender, ItemClickEventArgs e)
        {
            SearchResultItem item = e.ClickedItem as SearchResultItem;
            if (item == null || item.TopicId <= 0) return;
            Frame.Navigate(typeof(TopicDetailPage), item.TopicId);
        }

        private void Notification_ItemClick(object sender, ItemClickEventArgs e)
        {
            NotificationItem item = e.ClickedItem as NotificationItem;
            if (item == null || item.TopicId <= 0) return;
            Frame.Navigate(typeof(TopicDetailPage), item.TopicId);
        }

        private async void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            await ExecuteSearchAsync();
        }

        private async void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                await ExecuteSearchAsync();
            }
        }

        private async Task ExecuteSearchAsync()
        {
            string q = (SearchBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(q)) return;
            SearchRing.IsActive = true;
            try
            {
                List<SearchResultItem> list = await App.Api.SearchAsync(q);
                _searchResults.Clear();
                foreach (SearchResultItem item in list)
                {
                    _searchResults.Add(item);
                }
                if (_searchResults.Count == 0)
                {
                    ShowBanner("未搜索到与「" + q + "」相关的帖子。");
                }
                else
                {
                    HideBanner();
                }
            }
            finally
            {
                SearchRing.IsActive = false;
            }
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            int idx = MainPivot.SelectedIndex;
            if (idx == 0) await LoadLatestAsync(true);
            else if (idx == 1) await LoadTopAsync(true);
            else if (idx == 2)
            {
                if (_selectedCategory != null) await LoadCategoryTopicsAsync(true);
                else await LoadCategoriesAsync(true);
            }
            else if (idx == 3) await ExecuteSearchAsync();
            else if (idx == 4) await LoadNotificationsAsync();
        }

        private void NewTopic_Click(object sender, RoutedEventArgs e)
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null || !active.IsLoggedIn)
            {
                ShowBanner("发布新主题前请先登录当前站点。");
                Frame.Navigate(typeof(LoginPage));
                return;
            }
            Frame.Navigate(typeof(ComposerPage), new ComposerNavParams { IsNewTopic = true });
        }

        private void Login_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(LoginPage));
        }

        private void SiteSwitch_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(SiteManagerPage));
        }
    }
}
