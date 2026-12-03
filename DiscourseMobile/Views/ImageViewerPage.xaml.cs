using System;
using System.Collections.Generic;
using DiscourseMobile.Services;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

namespace DiscourseMobile.Views
{
    public sealed partial class ImageViewerPage : Page
    {
        private string _imageUrl;
        private byte[] _imageBytes;

        public ImageViewerPage()
        {
            InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _imageUrl = e.Parameter as string;
            if (string.IsNullOrWhiteSpace(_imageUrl))
            {
                StatusText.Text = "无效的图片地址。";
                return;
            }

            LoadingRing.IsActive = true;
            StatusText.Text = "正在加载原图...";
            StatusText.Visibility = Visibility.Visible;
            try
            {
                _imageBytes = await App.Images.FetchImageBytesAsync(_imageUrl);
                if (_imageBytes == null || _imageBytes.Length == 0)
                {
                    StatusText.Text = "图片下载失败，可点击底部「原图链接」在浏览器打开。";
                    return;
                }

                BitmapImage bmp = await ImageLoaderService.BytesToBitmapAsync(_imageBytes, 0);
                if (bmp != null)
                {
                    FullImage.Source = bmp;
                    StatusText.Visibility = Visibility.Collapsed;
                }
                else
                {
                    StatusText.Text = "图片格式不受当前系统支持（如 WebP/AVIF），可点击「原图链接」查看。";
                }
            }
            finally
            {
                LoadingRing.IsActive = false;
            }
        }

        private async void SaveImage_Click(object sender, RoutedEventArgs e)
        {
            if (_imageBytes == null || _imageBytes.Length == 0)
            {
                return;
            }
            try
            {
                var picker = new FileSavePicker();
                picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
                picker.FileTypeChoices.Add("PNG 图片", new List<string> { ".png" });
                picker.FileTypeChoices.Add("JPEG 图片", new List<string> { ".jpg" });
                picker.SuggestedFileName = "discourse_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

                StorageFile file = await picker.PickSaveFileAsync();
                if (file != null)
                {
                    await FileIO.WriteBytesAsync(file, _imageBytes);
                    StatusText.Text = "已保存到：" + file.Name;
                    StatusText.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = "保存失败：" + ex.Message;
                StatusText.Visibility = Visibility.Visible;
            }
        }

        private async void OpenUrl_Click(object sender, RoutedEventArgs e)
        {
            Uri uri;
            if (!string.IsNullOrWhiteSpace(_imageUrl) && Uri.TryCreate(_imageUrl, UriKind.Absolute, out uri))
            {
                await Launcher.LaunchUriAsync(uri);
            }
        }
    }
}
