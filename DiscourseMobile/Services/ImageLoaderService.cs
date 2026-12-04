using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Storage.Streams;
using Windows.UI.Xaml.Media.Imaging;

namespace DiscourseMobile.Services
{
    public class ImageLoaderService
    {
        private const int MaxCacheBytes = 20 * 1024 * 1024; // 20 MB cap for Lumia 950 memory safety

        private readonly DiscourseHttpClient _http;
        private readonly Dictionary<string, byte[]> _cache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _lruOrder = new LinkedList<string>();
        private readonly Dictionary<string, Task<byte[]>> _inflight = new Dictionary<string, Task<byte[]>>(StringComparer.OrdinalIgnoreCase);
        private int _currentCacheBytes;

        public ImageLoaderService(DiscourseHttpClient http)
        {
            _http = http;
        }

        public void ClearCache()
        {
            lock (_cache)
            {
                _cache.Clear();
                _lruOrder.Clear();
                _currentCacheBytes = 0;
            }
        }

        public string ResolveAvatarUrl(string avatarTemplate, int size = 96)
        {
            if (string.IsNullOrWhiteSpace(avatarTemplate))
            {
                return "";
            }
            string replaced = avatarTemplate.Replace("{size}", size.ToString());
            return _http.ResolveUrl(replaced);
        }

        public async Task<byte[]> FetchImageBytesAsync(string urlOrPath)
        {
            string url = _http.ResolveUrl(urlOrPath);
            if (string.IsNullOrWhiteSpace(url))
            {
                return null;
            }

            // W10M 14393 does not support SvgImageSource
            string lowerPath = url;
            int qIdx = lowerPath.IndexOf('?');
            if (qIdx >= 0)
            {
                lowerPath = lowerPath.Substring(0, qIdx);
            }
            if (lowerPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            lock (_cache)
            {
                byte[] cached;
                if (_cache.TryGetValue(url, out cached))
                {
                    return cached;
                }
            }

            Task<byte[]> fetchTask;
            bool startedByMe = false;
            lock (_inflight)
            {
                if (!_inflight.TryGetValue(url, out fetchTask))
                {
                    fetchTask = _http.GetBytesAsync(url);
                    _inflight[url] = fetchTask;
                    startedByMe = true;
                }
            }

            byte[] data = null;
            try
            {
                data = await fetchTask;
            }
            finally
            {
                if (startedByMe)
                {
                    lock (_inflight)
                    {
                        _inflight.Remove(url);
                    }
                }
            }

            if (data != null && data.Length > 0 && data.Length <= 5 * 1024 * 1024)
            {
                lock (_cache)
                {
                    if (!_cache.ContainsKey(url))
                    {
                        _cache[url] = data;
                        _lruOrder.AddLast(url);
                        _currentCacheBytes += data.Length;
                        EvictIfNeeded();
                    }
                }
            }

            return data;
        }

        /// <summary>
        /// Must be called on the UI thread (creates and decodes a BitmapImage).
        /// </summary>
        public async Task<BitmapImage> LoadBitmapAsync(string urlOrPath, int decodePixelWidth = 0)
        {
            byte[] bytes = await FetchImageBytesAsync(urlOrPath);
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }
            return await BytesToBitmapAsync(bytes, decodePixelWidth);
        }

        public static async Task<BitmapImage> BytesToBitmapAsync(byte[] bytes, int decodePixelWidth = 0)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }
            try
            {
                using (var stream = new InMemoryRandomAccessStream())
                {
                    using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
                    {
                        writer.WriteBytes(bytes);
                        await writer.StoreAsync();
                        writer.DetachStream();
                    }
                    stream.Seek(0);
                    var bmp = new BitmapImage();
                    if (decodePixelWidth > 0)
                    {
                        bmp.DecodePixelWidth = decodePixelWidth;
                    }
                    await bmp.SetSourceAsync(stream);
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        private void EvictIfNeeded()
        {
            while (_currentCacheBytes > MaxCacheBytes && _lruOrder.Count > 0)
            {
                string oldestKey = _lruOrder.First.Value;
                _lruOrder.RemoveFirst();
                byte[] removed;
                if (_cache.TryGetValue(oldestKey, out removed))
                {
                    _currentCacheBytes -= removed.Length;
                    _cache.Remove(oldestKey);
                }
            }
        }
    }
}
