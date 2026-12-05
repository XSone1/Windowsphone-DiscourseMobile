using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using Windows.Data.Json;
using Windows.Storage;

namespace DiscourseMobile.Services
{
    public class PendingUserApiAuth
    {
        public string SiteId { get; set; }
        public string SiteBaseUrl { get; set; }
        public string ClientId { get; set; }
        public string Nonce { get; set; }
        public string PrivateKeyPkcs8Base64 { get; set; }
    }

    public class AppSettingsService
    {
        private const string SitesFileName = "discourse_sites_v1.json";
        private const string PendingAuthFileName = "pending_rsa_auth_v1.json";
        private const string WallpaperFileName = "app_wallpaper.img";
        private const string KeyActiveSiteId = "ActiveSiteId";
        private const string KeyAutoLoadImages = "AutoLoadImages";
        private const string KeyUseOledBlack = "UseOledBlack";
        private const string KeyPostFontSize = "PostFontSize";
        private const string KeyEnableLiveTile = "EnableLiveTile";
        private const string KeyTileOpacity = "TileOpacity";
        private const string KeyHasWallpaper = "HasWallpaper";

        private List<SiteAccount> _sites = new List<SiteAccount>();
        private bool _loaded;

        public event Action AppearanceChanged;

        public void NotifyAppearanceChanged()
        {
            Action handler = AppearanceChanged;
            if (handler != null)
            {
                handler();
            }
        }

        public IReadOnlyList<SiteAccount> Sites
        {
            get { return _sites; }
        }

        public bool AutoLoadImages
        {
            get
            {
                object val = ApplicationData.Current.LocalSettings.Values[KeyAutoLoadImages];
                return val is bool ? (bool)val : true;
            }
            set
            {
                ApplicationData.Current.LocalSettings.Values[KeyAutoLoadImages] = value;
            }
        }

        public bool UseOledBlack
        {
            get
            {
                object val = ApplicationData.Current.LocalSettings.Values[KeyUseOledBlack];
                return val is bool ? (bool)val : true;
            }
            set
            {
                ApplicationData.Current.LocalSettings.Values[KeyUseOledBlack] = value;
            }
        }

        public double PostFontSize
        {
            get
            {
                object val = ApplicationData.Current.LocalSettings.Values[KeyPostFontSize];
                if (val is double)
                {
                    double size = (double)val;
                    if (size >= 12.0 && size <= 24.0)
                    {
                        return size;
                    }
                }
                return 15.0;
            }
            set
            {
                ApplicationData.Current.LocalSettings.Values[KeyPostFontSize] = value;
            }
        }

        public bool EnableLiveTile
        {
            get
            {
                object val = ApplicationData.Current.LocalSettings.Values[KeyEnableLiveTile];
                return val is bool ? (bool)val : true;
            }
            set
            {
                ApplicationData.Current.LocalSettings.Values[KeyEnableLiveTile] = value;
                if (!value)
                {
                    LiveTileService.ClearTile();
                }
            }
        }

        public double TileOpacity
        {
            get
            {
                object val = ApplicationData.Current.LocalSettings.Values[KeyTileOpacity];
                if (val is double)
                {
                    double op = (double)val;
                    if (op >= 0.25 && op <= 1.0)
                    {
                        return op;
                    }
                }
                return 0.72;
            }
            set
            {
                double clamped = Math.Max(0.25, Math.Min(1.0, value));
                ApplicationData.Current.LocalSettings.Values[KeyTileOpacity] = clamped;
                NotifyAppearanceChanged();
            }
        }

        public bool HasWallpaper
        {
            get
            {
                object val = ApplicationData.Current.LocalSettings.Values[KeyHasWallpaper];
                return val is bool && (bool)val;
            }
            private set
            {
                ApplicationData.Current.LocalSettings.Values[KeyHasWallpaper] = value;
            }
        }

        public async Task SaveWallpaperAsync(StorageFile sourceFile)
        {
            if (sourceFile == null) return;
            await sourceFile.CopyAsync(ApplicationData.Current.LocalFolder, WallpaperFileName, NameCollisionOption.ReplaceExisting);
            HasWallpaper = true;
            NotifyAppearanceChanged();
        }

        public async Task ClearWallpaperAsync()
        {
            HasWallpaper = false;
            try
            {
                IStorageItem item = await ApplicationData.Current.LocalFolder.TryGetItemAsync(WallpaperFileName);
                if (item != null)
                {
                    await item.DeleteAsync();
                }
            }
            catch
            {
            }
            NotifyAppearanceChanged();
        }

        public async Task<Windows.UI.Xaml.Media.Imaging.BitmapImage> LoadWallpaperBitmapAsync()
        {
            if (!HasWallpaper) return null;
            try
            {
                IStorageItem item = await ApplicationData.Current.LocalFolder.TryGetItemAsync(WallpaperFileName);
                StorageFile file = item as StorageFile;
                if (file == null) return null;
                using (var stream = await file.OpenAsync(FileAccessMode.Read))
                {
                    var bmp = new Windows.UI.Xaml.Media.Imaging.BitmapImage();
                    bmp.DecodePixelWidth = 1080;
                    await bmp.SetSourceAsync(stream);
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        public async Task InitializeAsync()
        {
            if (_loaded)
            {
                return;
            }
            await LoadSitesAsync();
            if (_sites.Count == 0)
            {
                _sites.Add(new SiteAccount
                {
                    Name = "Discourse Meta",
                    BaseUrl = "https://meta.discourse.org",
                    IgnoreCertificateErrors = true
                });
                await SaveSitesAsync();
                SetActiveSiteId(_sites[0].Id);
            }
            _loaded = true;
        }

        public SiteAccount GetActiveSite()
        {
            string activeId = ApplicationData.Current.LocalSettings.Values[KeyActiveSiteId] as string;
            SiteAccount found = null;
            if (!string.IsNullOrEmpty(activeId))
            {
                found = _sites.FirstOrDefault(s => s.Id == activeId);
            }
            if (found == null && _sites.Count > 0)
            {
                found = _sites[0];
                SetActiveSiteId(found.Id);
            }
            return found;
        }

        public void SetActiveSiteId(string siteId)
        {
            ApplicationData.Current.LocalSettings.Values[KeyActiveSiteId] = siteId ?? "";
        }

        public SiteAccount FindSiteById(string siteId)
        {
            return _sites.FirstOrDefault(s => s.Id == siteId);
        }

        public async Task AddOrUpdateSiteAsync(SiteAccount site)
        {
            if (site == null)
            {
                return;
            }
            site.BaseUrl = SiteAccount.NormalizeBaseUrl(site.BaseUrl);
            int idx = _sites.FindIndex(s => s.Id == site.Id);
            if (idx >= 0)
            {
                _sites[idx] = site;
            }
            else
            {
                _sites.Add(site);
            }
            await SaveSitesAsync();
        }

        public async Task RemoveSiteAsync(string siteId)
        {
            _sites.RemoveAll(s => s.Id == siteId);
            if (_sites.Count == 0)
            {
                _sites.Add(new SiteAccount
                {
                    Name = "Discourse Meta",
                    BaseUrl = "https://meta.discourse.org",
                    IgnoreCertificateErrors = true
                });
            }
            if (GetActiveSite() == null || _sites.All(s => s.Id != (ApplicationData.Current.LocalSettings.Values[KeyActiveSiteId] as string)))
            {
                SetActiveSiteId(_sites[0].Id);
            }
            await SaveSitesAsync();
        }

        private async Task LoadSitesAsync()
        {
            _sites = new List<SiteAccount>();
            try
            {
                IStorageItem item = await ApplicationData.Current.LocalFolder.TryGetItemAsync(SitesFileName);
                StorageFile file = item as StorageFile;
                if (file == null)
                {
                    return;
                }
                string raw = await FileIO.ReadTextAsync(file);
                JsonArray arr;
                if (JsonArray.TryParse(raw, out arr))
                {
                    foreach (IJsonValue val in arr)
                    {
                        if (val != null && val.ValueType == JsonValueType.Object)
                        {
                            SiteAccount site = SiteAccount.FromJson(val.GetObject());
                            if (!string.IsNullOrWhiteSpace(site.BaseUrl))
                            {
                                _sites.Add(site);
                            }
                        }
                    }
                }
            }
            catch
            {
                _sites = new List<SiteAccount>();
            }
        }

        public async Task SaveSitesAsync()
        {
            var arr = new JsonArray();
            foreach (SiteAccount site in _sites)
            {
                arr.Add(site.ToJson());
            }
            StorageFile file = await ApplicationData.Current.LocalFolder.CreateFileAsync(
                SitesFileName, CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteTextAsync(file, arr.Stringify());
        }

        public async Task SavePendingAuthAsync(PendingUserApiAuth pending)
        {
            if (pending == null)
            {
                return;
            }
            var obj = new JsonObject();
            obj["siteId"] = JsonValue.CreateStringValue(pending.SiteId ?? "");
            obj["siteBaseUrl"] = JsonValue.CreateStringValue(pending.SiteBaseUrl ?? "");
            obj["clientId"] = JsonValue.CreateStringValue(pending.ClientId ?? "");
            obj["nonce"] = JsonValue.CreateStringValue(pending.Nonce ?? "");
            obj["privateKey"] = JsonValue.CreateStringValue(pending.PrivateKeyPkcs8Base64 ?? "");
            StorageFile file = await ApplicationData.Current.LocalFolder.CreateFileAsync(
                PendingAuthFileName, CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteTextAsync(file, obj.Stringify());
        }

        public async Task<PendingUserApiAuth> LoadPendingAuthAsync()
        {
            try
            {
                IStorageItem item = await ApplicationData.Current.LocalFolder.TryGetItemAsync(PendingAuthFileName);
                StorageFile file = item as StorageFile;
                if (file == null)
                {
                    return null;
                }
                string raw = await FileIO.ReadTextAsync(file);
                JsonObject obj = JsonHelper.TryParseObject(raw);
                if (obj == null)
                {
                    return null;
                }
                return new PendingUserApiAuth
                {
                    SiteId = JsonHelper.GetString(obj, "siteId"),
                    SiteBaseUrl = JsonHelper.GetString(obj, "siteBaseUrl"),
                    ClientId = JsonHelper.GetString(obj, "clientId"),
                    Nonce = JsonHelper.GetString(obj, "nonce"),
                    PrivateKeyPkcs8Base64 = JsonHelper.GetString(obj, "privateKey")
                };
            }
            catch
            {
                return null;
            }
        }

        public async Task ClearPendingAuthAsync()
        {
            try
            {
                IStorageItem item = await ApplicationData.Current.LocalFolder.TryGetItemAsync(PendingAuthFileName);
                if (item != null)
                {
                    await item.DeleteAsync();
                }
            }
            catch
            {
            }
        }
    }
}
