using System.Collections.Generic;
using DiscourseMobile.Models;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace DiscourseMobile.Views
{
    public class ComposerNavParams
    {
        public bool IsNewTopic { get; set; }
        public int TopicId { get; set; }
        public string TopicTitle { get; set; }
        public int ReplyToPostNumber { get; set; }
        public string ReplyToUsername { get; set; }
    }

    public sealed partial class ComposerPage : Page
    {
        private ComposerNavParams _params = new ComposerNavParams();

        public ComposerPage()
        {
            InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ComposerNavParams nav = e.Parameter as ComposerNavParams;
            if (nav != null)
            {
                _params = nav;
            }

            if (_params.IsNewTopic)
            {
                HeaderTitleText.Text = "发布新主题";
                HeaderSubText.Text = App.Settings.GetActiveSite().Name;
                NewTopicFieldsPanel.Visibility = Visibility.Visible;
                SubmitBtn.Content = "发布新主题";

                List<CategoryItem> cats = await App.Api.GetCategoriesAsync(false);
                CategoryComboBox.ItemsSource = cats;
                if (cats.Count > 0)
                {
                    CategoryComboBox.SelectedIndex = 0;
                }
            }
            else
            {
                NewTopicFieldsPanel.Visibility = Visibility.Collapsed;
                if (_params.ReplyToPostNumber > 0)
                {
                    HeaderTitleText.Text = "回复 #" + _params.ReplyToPostNumber +
                        (string.IsNullOrEmpty(_params.ReplyToUsername) ? "" : " @" + _params.ReplyToUsername);
                }
                else
                {
                    HeaderTitleText.Text = "回复主题";
                }
                HeaderSubText.Text = _params.TopicTitle ?? ("主题 #" + _params.TopicId);
                SubmitBtn.Content = "发送回复";
            }
        }

        private void InsertSnippet(string before, string after, string placeholder)
        {
            int start = BodyTextBox.SelectionStart;
            int length = BodyTextBox.SelectionLength;
            string text = BodyTextBox.Text ?? "";
            string selected = length > 0 ? text.Substring(start, length) : placeholder;
            string replacement = before + selected + after;
            BodyTextBox.Text = text.Substring(0, start) + replacement + text.Substring(start + length);
            BodyTextBox.SelectionStart = start + before.Length;
            BodyTextBox.SelectionLength = selected.Length;
            BodyTextBox.Focus(FocusState.Programmatic);
        }

        private void MdBold_Click(object sender, RoutedEventArgs e) { InsertSnippet("**", "**", "粗体文字"); }
        private void MdItalic_Click(object sender, RoutedEventArgs e) { InsertSnippet("*", "*", "斜体文字"); }
        private void MdInlineCode_Click(object sender, RoutedEventArgs e) { InsertSnippet("`", "`", "code"); }
        private void MdCodeBlock_Click(object sender, RoutedEventArgs e) { InsertSnippet("\n```\n", "\n```\n", "代码内容"); }
        private void MdQuote_Click(object sender, RoutedEventArgs e) { InsertSnippet("\n> ", "\n", "引用内容"); }
        private void MdLink_Click(object sender, RoutedEventArgs e) { InsertSnippet("[", "](https://)", "链接说明"); }

        private async void Submit_Click(object sender, RoutedEventArgs e)
        {
            ErrorBanner.Visibility = Visibility.Collapsed;
            string body = (BodyTextBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(body))
            {
                ShowError("请输入正文内容。");
                return;
            }

            SubmitBtn.IsEnabled = false;
            SubmittingRing.IsActive = true;
            try
            {
                ApiOperationResult res;
                if (_params.IsNewTopic)
                {
                    string title = (TitleTextBox.Text ?? "").Trim();
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        ShowError("请输入主题标题。");
                        return;
                    }
                    CategoryItem selectedCat = CategoryComboBox.SelectedItem as CategoryItem;
                    int catId = selectedCat != null ? selectedCat.Id : 0;
                    res = await App.Api.CreateTopicAsync(title, body, catId);
                }
                else
                {
                    res = await App.Api.ReplyToTopicAsync(_params.TopicId, body, _params.ReplyToPostNumber);
                }

                if (!res.Success)
                {
                    ShowError(res.ErrorMessage ?? "发送失败，请检查登录状态或帖子长度限制。");
                    return;
                }

                if (_params.IsNewTopic && res.CreatedTopicId > 0)
                {
                    // Navigate straight to the newly created topic
                    Frame.Navigate(typeof(TopicDetailPage), res.CreatedTopicId);
                    if (Frame.BackStack.Count > 0)
                    {
                        Frame.BackStack.RemoveAt(Frame.BackStack.Count - 1);
                    }
                }
                else if (Frame.CanGoBack)
                {
                    Frame.GoBack();
                }
            }
            finally
            {
                SubmitBtn.IsEnabled = true;
                SubmittingRing.IsActive = false;
            }
        }

        private void ShowError(string msg)
        {
            ErrorText.Text = msg;
            ErrorBanner.Visibility = Visibility.Visible;
        }
    }
}
