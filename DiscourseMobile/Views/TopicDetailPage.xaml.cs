using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiscourseMobile.Controls;
using DiscourseMobile.Models;
using DiscourseMobile.Services;
using Windows.System;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

namespace DiscourseMobile.Views
{
    public sealed partial class TopicDetailPage : Page
    {
        private int _topicId;
        private TopicDetail _topic;
        private readonly HashSet<int> _loadedPostIds = new HashSet<int>();

        public TopicDetailPage()
        {
            InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            var wp = await App.Settings.LoadWallpaperBitmapAsync();
            WallpaperImage.Source = wp;
            WallpaperScrim.Visibility = wp != null ? Visibility.Visible : Visibility.Collapsed;

            if (e.Parameter is int)
            {
                _topicId = (int)e.Parameter;
            }
            if (_topicId > 0)
            {
                await LoadTopicAsync();
            }
        }

        private void ShowBanner(string message, bool isError = true)
        {
            StatusBanner.Background = new SolidColorBrush(isError
                ? Color.FromArgb(255, 59, 26, 26)
                : Color.FromArgb(255, 20, 56, 36));
            StatusBannerText.Text = message ?? "";
            StatusBanner.Visibility = Visibility.Visible;
        }

        private void HideBanner()
        {
            StatusBanner.Visibility = Visibility.Collapsed;
        }

        private async Task LoadTopicAsync()
        {
            HideBanner();
            LoadingRing.IsActive = true;
            PostsStackPanel.Children.Clear();
            _loadedPostIds.Clear();
            LoadMorePostsPanel.Visibility = Visibility.Collapsed;

            try
            {
                TopicDetailResult res = await App.Api.GetTopicDetailAsync(_topicId);
                if (!res.Success || res.Topic == null)
                {
                    ShowBanner(res.ErrorMessage ?? "加载主题失败。");
                    return;
                }

                _topic = res.Topic;
                TopicTitleText.Text = _topic.Title;

                var metaParts = new List<string>();
                if (!string.IsNullOrEmpty(_topic.CategoryName)) metaParts.Add(_topic.CategoryName);
                metaParts.Add(_topic.PostsCount + " 楼");
                metaParts.Add(_topic.Views + " 浏览");
                if (_topic.Tags != null && _topic.Tags.Count > 0)
                {
                    metaParts.Add("#" + string.Join(" #", _topic.Tags));
                }
                if (_topic.Closed) metaParts.Add("[已关闭]");
                TopicMetaText.Text = string.Join(" · ", metaParts);

                AppendPosts(_topic.Posts);
                UpdateLoadMoreButton();
            }
            finally
            {
                LoadingRing.IsActive = false;
            }
        }

        private void AppendPosts(IList<PostItem> posts)
        {
            if (posts == null) return;
            double fontSize = App.Settings.PostFontSize;
            bool autoImages = App.Settings.AutoLoadImages;

            foreach (PostItem post in posts)
            {
                if (_loadedPostIds.Contains(post.Id)) continue;
                _loadedPostIds.Add(post.Id);
                PostsStackPanel.Children.Add(BuildPostCard(post, fontSize, autoImages));
            }
        }

        private UIElement BuildPostCard(PostItem post, double fontSize, bool autoImages)
        {
            Brush cardBg = Application.Current.Resources["CardSurfaceBrush"] as Brush
                ?? new SolidColorBrush(Color.FromArgb(200, 16, 18, 22));
            Brush borderBg = Application.Current.Resources["CardBorderBrush"] as Brush
                ?? new SolidColorBrush(Color.FromArgb(51, 255, 255, 255));
            Brush accentBg = Application.Current.Resources["AccentBlueBrush"] as Brush
                ?? new SolidColorBrush(Color.FromArgb(255, 0, 120, 215));

            var card = new Border
            {
                Background = cardBg,
                BorderBrush = borderBg,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(10, 0, 10, 8),
                Padding = new Thickness(12, 12, 12, 12)
            };

            var root = new StackPanel();

            // Header row: Sharp Square Metro Avatar Tile + Author + Floor/Time
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var avatarBorder = new Border
            {
                Width = 38,
                Height = 38,
                Background = accentBg,
                BorderBrush = borderBg,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Top
            };

            string initial = !string.IsNullOrEmpty(post.Username)
                ? post.Username.Substring(0, 1).ToUpperInvariant()
                : "?";
            var avatarLetter = new TextBlock
            {
                Text = initial,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            avatarBorder.Child = avatarLetter;

            // Load real avatar asynchronously via DiscourseHttpClient
            string avatarUrl = App.Images.ResolveAvatarUrl(post.AvatarTemplate, 96);
            if (!string.IsNullOrEmpty(avatarUrl) && autoImages)
            {
                var ignored = LoadAvatarIntoBorderAsync(avatarBorder, avatarUrl);
            }

            Grid.SetColumn(avatarBorder, 0);

            var authorStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            authorStack.Children.Add(new TextBlock
            {
                Text = post.AuthorHeader + (post.IsStaff ? " [管理]" : ""),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Colors.White),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            authorStack.Children.Add(new TextBlock
            {
                Text = post.FloorAndTime,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 155, 160, 168))
            });
            Grid.SetColumn(authorStack, 1);

            headerGrid.Children.Add(avatarBorder);
            headerGrid.Children.Add(authorStack);
            root.Children.Add(headerGrid);

            // Native XAML rendered body
            UIElement bodyElement = NativePostRenderer.RenderCookedHtml(
                post.CookedHtml,
                App.Images,
                App.Http,
                fontSize,
                autoImages,
                imageUrl => Frame.Navigate(typeof(ImageViewerPage), imageUrl),
                linkedTopicId => Frame.Navigate(typeof(TopicDetailPage), linkedTopicId));
            root.Children.Add(bodyElement);

            // Action row: Like + Reply to floor
            var actionBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0)
            };

            var likeBtn = new Button
            {
                Content = post.LikeButtonText,
                FontSize = 12,
                Background = new SolidColorBrush(Color.FromArgb(255, 28, 30, 36)),
                Foreground = new SolidColorBrush(post.LikedByMe ? Color.FromArgb(255, 255, 105, 135) : Color.FromArgb(255, 210, 215, 222)),
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 0, 10, 0)
            };

            likeBtn.Click += async (s, e) =>
            {
                if (!App.Settings.GetActiveSite().IsLoggedIn)
                {
                    ShowBanner("点赞前请先登录当前站点。");
                    return;
                }
                likeBtn.IsEnabled = false;
                try
                {
                    bool wasLiked = post.LikedByMe;
                    ApiOperationResult op = await App.Api.ToggleLikePostAsync(post.Id, wasLiked);
                    if (op.Success)
                    {
                        post.LikedByMe = !wasLiked;
                        post.LikeCount = Math.Max(0, post.LikeCount + (wasLiked ? -1 : 1));
                        likeBtn.Content = post.LikeButtonText;
                        likeBtn.Foreground = new SolidColorBrush(post.LikedByMe
                            ? Color.FromArgb(255, 255, 105, 135)
                            : Color.FromArgb(255, 210, 215, 222));
                    }
                    else
                    {
                        ShowBanner(op.ErrorMessage ?? "操作失败。");
                    }
                }
                finally
                {
                    likeBtn.IsEnabled = true;
                }
            };

            var replyBtn = new Button
            {
                Content = "回复 #" + post.PostNumber,
                FontSize = 12,
                Background = new SolidColorBrush(Color.FromArgb(255, 28, 30, 36)),
                Foreground = new SolidColorBrush(Color.FromArgb(255, 130, 195, 255)),
                Padding = new Thickness(12, 4, 12, 4)
            };
            replyBtn.Click += (s, e) => OpenReplyComposer(post.PostNumber, post.Username);

            actionBar.Children.Add(likeBtn);
            actionBar.Children.Add(replyBtn);
            root.Children.Add(actionBar);

            card.Child = root;
            return card;
        }

        private async Task LoadAvatarIntoBorderAsync(Border avatarBorder, string url)
        {
            BitmapImage bmp = await App.Images.LoadBitmapAsync(url, 96);
            if (bmp != null)
            {
                avatarBorder.Background = new ImageBrush
                {
                    ImageSource = bmp,
                    Stretch = Stretch.UniformToFill
                };
                avatarBorder.Child = null;
            }
        }

        private void UpdateLoadMoreButton()
        {
            if (_topic == null || _topic.StreamPostIds == null)
            {
                LoadMorePostsPanel.Visibility = Visibility.Collapsed;
                return;
            }

            int remaining = _topic.StreamPostIds.Count(id => !_loadedPostIds.Contains(id));
            if (remaining > 0)
            {
                LoadMorePostsBtn.Content = "加载后续楼层（剩余 " + remaining + " 楼）";
                LoadMorePostsPanel.Visibility = Visibility.Visible;
            }
            else
            {
                LoadMorePostsPanel.Visibility = Visibility.Collapsed;
            }
        }

        private async void LoadMorePosts_Click(object sender, RoutedEventArgs e)
        {
            if (_topic == null || _topic.StreamPostIds == null) return;
            List<int> nextBatch = _topic.StreamPostIds.Where(id => !_loadedPostIds.Contains(id)).Take(20).ToList();
            if (nextBatch.Count == 0)
            {
                LoadMorePostsPanel.Visibility = Visibility.Collapsed;
                return;
            }

            LoadMorePostsBtn.IsEnabled = false;
            LoadingRing.IsActive = true;
            try
            {
                List<PostItem> fetched = await App.Api.GetPostsByIdsAsync(_topic.Id, nextBatch);
                AppendPosts(fetched);
                UpdateLoadMoreButton();
            }
            finally
            {
                LoadMorePostsBtn.IsEnabled = true;
                LoadingRing.IsActive = false;
            }
        }

        private void OpenReplyComposer(int replyToPostNumber, string replyToUsername)
        {
            SiteAccount active = App.Settings.GetActiveSite();
            if (active == null || !active.IsLoggedIn)
            {
                ShowBanner("回帖前请先登录当前站点。");
                Frame.Navigate(typeof(LoginPage));
                return;
            }
            Frame.Navigate(typeof(ComposerPage), new ComposerNavParams
            {
                IsNewTopic = false,
                TopicId = _topicId,
                TopicTitle = _topic != null ? _topic.Title : "",
                ReplyToPostNumber = replyToPostNumber,
                ReplyToUsername = replyToUsername
            });
        }

        private void ReplyTopic_Click(object sender, RoutedEventArgs e)
        {
            OpenReplyComposer(0, "");
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadTopicAsync();
        }

        private async void OpenInBrowser_Click(object sender, RoutedEventArgs e)
        {
            if (_topicId <= 0) return;
            string url = App.Http.ResolveUrl("/t/" + _topicId);
            Uri uri;
            if (Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                await Launcher.LaunchUriAsync(uri);
            }
        }
    }
}
