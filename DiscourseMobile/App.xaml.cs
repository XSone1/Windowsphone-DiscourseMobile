using System;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using DiscourseMobile.Services;
using DiscourseMobile.Views;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace DiscourseMobile
{
    sealed partial class App : Application
    {
        public static AppSettingsService Settings { get; private set; }
        public static DiscourseHttpClient Http { get; private set; }
        public static DiscourseApiService Api { get; private set; }
        public static ImageLoaderService Images { get; private set; }
        public static RsaUserApiAuthService RsaAuth { get; private set; }

        public App()
        {
            InitializeComponent();
            Suspending += OnSuspending;
        }

        private static async Task EnsureServicesInitializedAsync()
        {
            if (Settings == null)
            {
                Settings = new AppSettingsService();
                await Settings.InitializeAsync();

                SiteAccount active = Settings.GetActiveSite();
                Http = new DiscourseHttpClient(active);
                Api = new DiscourseApiService(Http);
                Images = new ImageLoaderService(Http);
                RsaAuth = new RsaUserApiAuthService(Settings);
                Settings.AppearanceChanged += RefreshThemeBrushes;
                RefreshThemeBrushes();
            }
        }

        public static void RefreshThemeBrushes()
        {
            try
            {
                double op = Settings != null ? Settings.TileOpacity : 0.72;
                byte cardAlpha = (byte)Math.Max(60, Math.Min(255, (int)(op * 255)));
                byte headerAlpha = (byte)Math.Max(90, Math.Min(255, (int)(Math.Min(1.0, op + 0.14) * 255)));

                var cardBrush = Current.Resources["CardSurfaceBrush"] as Windows.UI.Xaml.Media.SolidColorBrush;
                if (cardBrush != null)
                {
                    cardBrush.Color = Color.FromArgb(cardAlpha, 16, 18, 22);
                }

                var headerBrush = Current.Resources["HeaderBarBrush"] as Windows.UI.Xaml.Media.SolidColorBrush;
                if (headerBrush != null)
                {
                    headerBrush.Color = Color.FromArgb(headerAlpha, 6, 7, 10);
                }
            }
            catch
            {
            }
        }

        public static void ApplySiteAccount(SiteAccount account)
        {
            if (account == null) return;
            Settings.SetActiveSiteId(account.Id);
            Http.Configure(account);
            Api.ResetSiteCache();
            Images.ClearCache();
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs e)
        {
            await EnsureServicesInitializedAsync();
            ConfigureTitleBar();

            Frame rootFrame = EnsureRootFrame();
            if (e.PrelaunchActivated == false)
            {
                if (rootFrame.Content == null)
                {
                    rootFrame.Navigate(typeof(MainPage), e.Arguments);
                }
                Window.Current.Activate();
            }
        }

        protected override async void OnActivated(IActivatedEventArgs args)
        {
            await EnsureServicesInitializedAsync();
            ConfigureTitleBar();

            Frame rootFrame = EnsureRootFrame();

            if (args.Kind == ActivationKind.Protocol)
            {
                var protocolArgs = args as ProtocolActivatedEventArgs;
                string callbackUri = protocolArgs != null && protocolArgs.Uri != null
                    ? protocolArgs.Uri.AbsoluteUri
                    : "";

                if (rootFrame.Content == null)
                {
                    rootFrame.Navigate(typeof(MainPage));
                }

                // Route directly to LoginPage with the returned discourse-uwp:// payload
                rootFrame.Navigate(typeof(LoginPage), callbackUri);
            }
            else if (rootFrame.Content == null)
            {
                rootFrame.Navigate(typeof(MainPage));
            }

            Window.Current.Activate();
        }

        private Frame EnsureRootFrame()
        {
            Frame rootFrame = Window.Current.Content as Frame;
            if (rootFrame == null)
            {
                rootFrame = new Frame();
                rootFrame.NavigationFailed += OnNavigationFailed;
                rootFrame.Navigated += OnFrameNavigated;
                Window.Current.Content = rootFrame;

                SystemNavigationManager.GetForCurrentView().BackRequested += OnBackRequested;
            }
            return rootFrame;
        }

        private void OnFrameNavigated(object sender, NavigationEventArgs e)
        {
            Frame rootFrame = Window.Current.Content as Frame;
            if (rootFrame != null)
            {
                SystemNavigationManager.GetForCurrentView().AppViewBackButtonVisibility =
                    rootFrame.CanGoBack ? AppViewBackButtonVisibility.Visible : AppViewBackButtonVisibility.Collapsed;
            }
        }

        private void OnBackRequested(object sender, BackRequestedEventArgs e)
        {
            Frame rootFrame = Window.Current.Content as Frame;
            if (rootFrame != null && rootFrame.CanGoBack)
            {
                e.Handled = true;
                rootFrame.GoBack();
            }
        }

        private static void ConfigureTitleBar()
        {
            try
            {
                ApplicationViewTitleBar titleBar = ApplicationView.GetForCurrentView().TitleBar;
                if (titleBar != null)
                {
                    Color bg = Color.FromArgb(255, 10, 10, 12);
                    titleBar.BackgroundColor = bg;
                    titleBar.InactiveBackgroundColor = bg;
                    titleBar.ButtonBackgroundColor = bg;
                    titleBar.ButtonInactiveBackgroundColor = bg;
                    titleBar.ForegroundColor = Colors.White;
                    titleBar.ButtonForegroundColor = Colors.White;
                }
            }
            catch
            {
            }
        }

        private void OnNavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            throw new Exception("Failed to load Page " + e.SourcePageType.FullName);
        }

        private void OnSuspending(object sender, SuspendingEventArgs e)
        {
            SuspendingDeferral deferral = e.SuspendingOperation.GetDeferral();
            deferral.Complete();
        }
    }
}
