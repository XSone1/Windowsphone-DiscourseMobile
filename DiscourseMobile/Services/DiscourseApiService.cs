using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DiscourseMobile.Models;
using Windows.Data.Json;

namespace DiscourseMobile.Services
{
    public class TopicsPageResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public List<TopicSummary> Topics { get; set; }
        public bool HasMore { get; set; }

        public TopicsPageResult()
        {
            Topics = new List<TopicSummary>();
        }
    }

    public class TopicDetailResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public TopicDetail Topic { get; set; }
    }

    public class DiscourseApiService
    {
        private readonly DiscourseHttpClient _http;
        private readonly Dictionary<int, CategoryItem> _categoryMap = new Dictionary<int, CategoryItem>();
        private List<CategoryItem> _categoriesCache = new List<CategoryItem>();

        public DiscourseHttpClient Http
        {
            get { return _http; }
        }

        public DiscourseApiService(DiscourseHttpClient http)
        {
            _http = http;
        }

        public void ResetSiteCache()
        {
            _categoryMap.Clear();
            _categoriesCache = new List<CategoryItem>();
        }

        public async Task<string> FetchSiteTitleAsync()
        {
            HttpResponseData res = await _http.GetJsonAsync("/about.json");
            if (res.IsSuccess)
            {
                JsonObject root = JsonHelper.TryParseObject(res.Body);
                JsonObject about = JsonHelper.GetObject(root, "about");
                string title = JsonHelper.GetString(about, "title");
                if (!string.IsNullOrWhiteSpace(title))
                {
                    return title;
                }
            }
            return "";
        }

        public async Task<CurrentUserInfo> GetCurrentUserAsync()
        {
            HttpResponseData res = await _http.GetJsonAsync("/session/current.json");
            if (!res.IsSuccess)
            {
                return null;
            }
            JsonObject root = JsonHelper.TryParseObject(res.Body);
            JsonObject user = JsonHelper.GetObject(root, "current_user");
            if (user == null)
            {
                return null;
            }
            return new CurrentUserInfo
            {
                Id = JsonHelper.GetInt(user, "id"),
                Username = JsonHelper.GetString(user, "username"),
                Name = JsonHelper.GetString(user, "name"),
                AvatarTemplate = JsonHelper.GetString(user, "avatar_template"),
                UnreadNotifications = JsonHelper.GetInt(user, "unread_notifications")
            };
        }

        public async Task<ApiOperationResult> LoginWithPasswordAsync(string login, string password, string secondFactorToken = "")
        {
            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                return new ApiOperationResult { Success = false, ErrorMessage = "请输入用户名/邮箱和密码。" };
            }

            string csrf = await _http.EnsureCsrfTokenAsync(true);
            if (string.IsNullOrEmpty(csrf))
            {
                return new ApiOperationResult
                {
                    Success = false,
                    ErrorMessage = "无法获取站点 CSRF 令牌，该站点可能拦截了直接登录或启用了 Cloudflare 验证。请改用「官方 User API Key」或「手动导入 Cookie」。"
                };
            }

            var fields = new Dictionary<string, string>();
            fields["login"] = login.Trim();
            fields["password"] = password;
            if (!string.IsNullOrWhiteSpace(secondFactorToken))
            {
                fields["second_factor_token"] = secondFactorToken.Trim();
                fields["second_factor_method"] = "1";
            }

            HttpResponseData res = await _http.PostFormAsync("/session", fields, true);
            if (!res.IsSuccess)
            {
                return new ApiOperationResult
                {
                    Success = false,
                    ErrorMessage = res.ErrorMessage ?? "登录失败。"
                };
            }

            JsonObject obj = JsonHelper.TryParseObject(res.Body);
            string err = JsonHelper.GetString(obj, "error");
            if (!string.IsNullOrEmpty(err))
            {
                return new ApiOperationResult { Success = false, ErrorMessage = err };
            }

            JsonObject userObj = JsonHelper.GetObject(obj, "user");
            string username = JsonHelper.GetString(userObj, "username", login.Trim());

            string exportedCookies = _http.ExportCurrentCookiesString();
            if (string.IsNullOrWhiteSpace(exportedCookies))
            {
                return new ApiOperationResult
                {
                    Success = false,
                    ErrorMessage = "服务器返回成功但未获得有效登录 Cookie，请尝试 User API Key 方式登录。"
                };
            }

            _http.Account.AuthType = DiscourseAuthType.SessionCookie;
            _http.Account.SessionCookie = exportedCookies;
            _http.Account.Username = username;

            return new ApiOperationResult { Success = true };
        }

        public async Task<List<CategoryItem>> GetCategoriesAsync(bool forceRefresh = false)
        {
            if (!forceRefresh && _categoriesCache.Count > 0)
            {
                return _categoriesCache;
            }

            HttpResponseData res = await _http.GetJsonAsync("/categories.json?include_subcategories=true");
            if (!res.IsSuccess)
            {
                return _categoriesCache;
            }

            var list = new List<CategoryItem>();
            JsonObject root = JsonHelper.TryParseObject(res.Body);
            JsonObject catList = JsonHelper.GetObject(root, "category_list");
            JsonArray categories = JsonHelper.GetArray(catList, "categories");
            if (categories != null)
            {
                foreach (IJsonValue val in categories)
                {
                    if (val == null || val.ValueType != JsonValueType.Object)
                    {
                        continue;
                    }
                    JsonObject cObj = val.GetObject();
                    CategoryItem item = ParseCategory(cObj, 0);
                    list.Add(item);
                    _categoryMap[item.Id] = item;

                    JsonArray subs = JsonHelper.GetArray(cObj, "subcategory_list");
                    if (subs != null)
                    {
                        foreach (IJsonValue subVal in subs)
                        {
                            if (subVal != null && subVal.ValueType == JsonValueType.Object)
                            {
                                CategoryItem sub = ParseCategory(subVal.GetObject(), item.Id);
                                list.Add(sub);
                                _categoryMap[sub.Id] = sub;
                            }
                        }
                    }
                }
            }

            _categoriesCache = list;
            return list;
        }

        private static CategoryItem ParseCategory(JsonObject obj, int parentId)
        {
            return new CategoryItem
            {
                Id = JsonHelper.GetInt(obj, "id"),
                Name = JsonHelper.GetString(obj, "name"),
                Slug = JsonHelper.GetString(obj, "slug"),
                ColorHex = JsonHelper.GetString(obj, "color", "0078D7"),
                Description = JsonHelper.GetString(obj, "description_text"),
                TopicCount = JsonHelper.GetInt(obj, "topic_count"),
                ParentCategoryId = parentId
            };
        }

        public async Task<TopicsPageResult> GetTopicsAsync(string feedType, int page = 0, CategoryItem category = null)
        {
            if (_categoryMap.Count == 0)
            {
                // Populate category colors/names opportunistically without failing the topic fetch
                try
                {
                    await GetCategoriesAsync(false);
                }
                catch
                {
                }
            }

            string path;
            if (category != null && category.Id > 0)
            {
                string slug = string.IsNullOrEmpty(category.Slug) ? "category" : category.Slug;
                path = "/c/" + Uri.EscapeDataString(slug) + "/" + category.Id + ".json?page=" + page;
            }
            else
            {
                string feed = string.IsNullOrWhiteSpace(feedType) ? "latest" : feedType;
                if (feed == "top")
                {
                    path = "/top.json?period=weekly&page=" + page;
                }
                else
                {
                    path = "/" + feed + ".json?page=" + page;
                }
            }

            HttpResponseData res = await _http.GetJsonAsync(path);
            if (!res.IsSuccess)
            {
                return new TopicsPageResult
                {
                    Success = false,
                    ErrorMessage = res.ErrorMessage
                };
            }

            JsonObject root = JsonHelper.TryParseObject(res.Body);
            if (root == null)
            {
                return new TopicsPageResult
                {
                    Success = false,
                    ErrorMessage = "站点返回的不是有效的 Discourse JSON 数据（请检查网址是否正确，或是否被防火墙拦截）。"
                };
            }

            // Build user ID -> username map
            var userMap = new Dictionary<int, string>();
            JsonArray users = JsonHelper.GetArray(root, "users");
            if (users != null)
            {
                foreach (IJsonValue uVal in users)
                {
                    if (uVal != null && uVal.ValueType == JsonValueType.Object)
                    {
                        JsonObject uObj = uVal.GetObject();
                        int uid = JsonHelper.GetInt(uObj, "id");
                        string uname = JsonHelper.GetString(uObj, "username");
                        if (uid > 0 && !string.IsNullOrEmpty(uname))
                        {
                            userMap[uid] = uname;
                        }
                    }
                }
            }

            JsonObject topicList = JsonHelper.GetObject(root, "topic_list");
            JsonArray topicsArr = JsonHelper.GetArray(topicList, "topics");
            string moreUrl = JsonHelper.GetString(topicList, "more_topics_url");

            var result = new TopicsPageResult
            {
                Success = true,
                HasMore = !string.IsNullOrEmpty(moreUrl)
            };

            if (topicsArr != null)
            {
                foreach (IJsonValue tVal in topicsArr)
                {
                    if (tVal == null || tVal.ValueType != JsonValueType.Object)
                    {
                        continue;
                    }
                    JsonObject tObj = tVal.GetObject();
                    int catId = JsonHelper.GetInt(tObj, "category_id");
                    CategoryItem cat;
                    _categoryMap.TryGetValue(catId, out cat);

                    string author = "";
                    JsonArray posters = JsonHelper.GetArray(tObj, "posters");
                    if (posters != null && posters.Count > 0 && posters[0].ValueType == JsonValueType.Object)
                    {
                        int firstUserId = JsonHelper.GetInt(posters[0].GetObject(), "user_id");
                        userMap.TryGetValue(firstUserId, out author);
                    }

                    int postsCount = JsonHelper.GetInt(tObj, "posts_count", 1);
                    int replyCount = JsonHelper.GetInt(tObj, "reply_count", Math.Max(0, postsCount - 1));

                    var summary = new TopicSummary
                    {
                        Id = JsonHelper.GetInt(tObj, "id"),
                        Title = JsonHelper.GetString(tObj, "title"),
                        Slug = JsonHelper.GetString(tObj, "slug"),
                        PostsCount = postsCount,
                        ReplyCount = replyCount,
                        Views = JsonHelper.GetInt(tObj, "views"),
                        LikeCount = JsonHelper.GetInt(tObj, "like_count"),
                        Pinned = JsonHelper.GetBool(tObj, "pinned"),
                        Closed = JsonHelper.GetBool(tObj, "closed"),
                        CategoryId = catId,
                        CategoryName = cat != null ? cat.Name : "",
                        CategoryColorHex = cat != null ? cat.ColorHex : "0078D7",
                        AuthorUsername = author,
                        LastPosterUsername = JsonHelper.GetString(tObj, "last_poster_username"),
                        LastPostedAt = JsonHelper.GetString(tObj, "last_posted_at", JsonHelper.GetString(tObj, "created_at")),
                        Excerpt = StripBasicHtml(JsonHelper.GetString(tObj, "excerpt")),
                        Tags = JsonHelper.GetStringList(tObj, "tags")
                    };
                    result.Topics.Add(summary);
                }
            }

            return result;
        }

        public async Task<TopicDetailResult> GetTopicDetailAsync(int topicId)
        {
            HttpResponseData res = await _http.GetJsonAsync("/t/" + topicId + ".json");
            if (!res.IsSuccess)
            {
                return new TopicDetailResult
                {
                    Success = false,
                    ErrorMessage = res.ErrorMessage
                };
            }

            JsonObject root = JsonHelper.TryParseObject(res.Body);
            if (root == null)
            {
                return new TopicDetailResult
                {
                    Success = false,
                    ErrorMessage = "无法解析主题数据。"
                };
            }

            int catId = JsonHelper.GetInt(root, "category_id");
            CategoryItem cat;
            _categoryMap.TryGetValue(catId, out cat);

            var detail = new TopicDetail
            {
                Id = JsonHelper.GetInt(root, "id", topicId),
                Title = JsonHelper.GetString(root, "title"),
                Slug = JsonHelper.GetString(root, "slug"),
                CategoryId = catId,
                CategoryName = cat != null ? cat.Name : "",
                PostsCount = JsonHelper.GetInt(root, "posts_count"),
                Views = JsonHelper.GetInt(root, "views"),
                LikeCount = JsonHelper.GetInt(root, "like_count"),
                Closed = JsonHelper.GetBool(root, "closed"),
                Tags = JsonHelper.GetStringList(root, "tags")
            };

            JsonObject postStream = JsonHelper.GetObject(root, "post_stream");
            detail.StreamPostIds = JsonHelper.GetIntList(postStream, "stream");
            JsonArray postsArr = JsonHelper.GetArray(postStream, "posts");
            if (postsArr != null)
            {
                foreach (IJsonValue pVal in postsArr)
                {
                    if (pVal != null && pVal.ValueType == JsonValueType.Object)
                    {
                        detail.Posts.Add(ParsePost(pVal.GetObject(), detail.Id));
                    }
                }
            }

            return new TopicDetailResult
            {
                Success = true,
                Topic = detail
            };
        }

        public async Task<List<PostItem>> GetPostsByIdsAsync(int topicId, IList<int> postIds)
        {
            var list = new List<PostItem>();
            if (postIds == null || postIds.Count == 0)
            {
                return list;
            }

            var sb = new StringBuilder();
            sb.Append("/t/").Append(topicId).Append("/posts.json?");
            for (int i = 0; i < postIds.Count; i++)
            {
                if (i > 0) sb.Append('&');
                sb.Append("post_ids[]=").Append(postIds[i]);
            }

            HttpResponseData res = await _http.GetJsonAsync(sb.ToString());
            if (!res.IsSuccess)
            {
                return list;
            }

            JsonObject root = JsonHelper.TryParseObject(res.Body);
            JsonObject postStream = JsonHelper.GetObject(root, "post_stream");
            JsonArray postsArr = JsonHelper.GetArray(postStream, "posts");
            if (postsArr != null)
            {
                foreach (IJsonValue pVal in postsArr)
                {
                    if (pVal != null && pVal.ValueType == JsonValueType.Object)
                    {
                        list.Add(ParsePost(pVal.GetObject(), topicId));
                    }
                }
            }
            return list;
        }

        private static PostItem ParsePost(JsonObject obj, int fallbackTopicId)
        {
            int likeCount = 0;
            bool likedByMe = false;
            JsonArray actions = JsonHelper.GetArray(obj, "actions_summary");
            if (actions != null)
            {
                foreach (IJsonValue aVal in actions)
                {
                    if (aVal != null && aVal.ValueType == JsonValueType.Object)
                    {
                        JsonObject aObj = aVal.GetObject();
                        if (JsonHelper.GetInt(aObj, "id") == 2) // 2 = Like in Discourse
                        {
                            likeCount = JsonHelper.GetInt(aObj, "count");
                            likedByMe = JsonHelper.GetBool(aObj, "acted");
                            break;
                        }
                    }
                }
            }

            JsonObject replyToUser = JsonHelper.GetObject(obj, "reply_to_user");
            string replyToUsername = JsonHelper.GetString(replyToUser, "username");

            return new PostItem
            {
                Id = JsonHelper.GetInt(obj, "id"),
                TopicId = JsonHelper.GetInt(obj, "topic_id", fallbackTopicId),
                PostNumber = JsonHelper.GetInt(obj, "post_number"),
                Username = JsonHelper.GetString(obj, "username"),
                DisplayName = JsonHelper.GetString(obj, "name"),
                AvatarTemplate = JsonHelper.GetString(obj, "avatar_template"),
                CreatedAt = JsonHelper.GetString(obj, "created_at"),
                CookedHtml = JsonHelper.GetString(obj, "cooked"),
                RawMarkdown = JsonHelper.GetString(obj, "raw"),
                ReplyToPostNumber = JsonHelper.GetInt(obj, "reply_to_post_number"),
                ReplyToUsername = replyToUsername,
                CanEdit = JsonHelper.GetBool(obj, "can_edit"),
                CanDelete = JsonHelper.GetBool(obj, "can_delete"),
                IsStaff = JsonHelper.GetBool(obj, "staff") || JsonHelper.GetBool(obj, "admin"),
                LikeCount = likeCount,
                LikedByMe = likedByMe
            };
        }

        public async Task<ApiOperationResult> ReplyToTopicAsync(int topicId, string rawMarkdown, int replyToPostNumber = 0)
        {
            if (string.IsNullOrWhiteSpace(rawMarkdown))
            {
                return new ApiOperationResult { Success = false, ErrorMessage = "回帖内容不能为空。" };
            }

            var payload = new JsonObject();
            payload["topic_id"] = JsonValue.CreateNumberValue(topicId);
            payload["raw"] = JsonValue.CreateStringValue(rawMarkdown);
            if (replyToPostNumber > 0)
            {
                payload["reply_to_post_number"] = JsonValue.CreateNumberValue(replyToPostNumber);
            }

            HttpResponseData res = await _http.PostJsonAsync("/posts.json", payload.Stringify(), true);
            if (!res.IsSuccess)
            {
                return new ApiOperationResult { Success = false, ErrorMessage = res.ErrorMessage };
            }

            JsonObject obj = JsonHelper.TryParseObject(res.Body);
            return new ApiOperationResult
            {
                Success = true,
                CreatedTopicId = JsonHelper.GetInt(obj, "topic_id", topicId),
                CreatedPostNumber = JsonHelper.GetInt(obj, "post_number")
            };
        }

        public async Task<ApiOperationResult> CreateTopicAsync(string title, string rawMarkdown, int categoryId)
        {
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(rawMarkdown))
            {
                return new ApiOperationResult { Success = false, ErrorMessage = "标题和正文不能为空。" };
            }

            var payload = new JsonObject();
            payload["title"] = JsonValue.CreateStringValue(title.Trim());
            payload["raw"] = JsonValue.CreateStringValue(rawMarkdown);
            if (categoryId > 0)
            {
                payload["category"] = JsonValue.CreateNumberValue(categoryId);
            }

            HttpResponseData res = await _http.PostJsonAsync("/posts.json", payload.Stringify(), true);
            if (!res.IsSuccess)
            {
                return new ApiOperationResult { Success = false, ErrorMessage = res.ErrorMessage };
            }

            JsonObject obj = JsonHelper.TryParseObject(res.Body);
            return new ApiOperationResult
            {
                Success = true,
                CreatedTopicId = JsonHelper.GetInt(obj, "topic_id"),
                CreatedPostNumber = JsonHelper.GetInt(obj, "post_number", 1)
            };
        }

        public async Task<ApiOperationResult> ToggleLikePostAsync(int postId, bool currentlyLiked)
        {
            HttpResponseData res;
            if (currentlyLiked)
            {
                res = await _http.DeleteAsync("/post_actions/" + postId + ".json?post_action_type_id=2", true);
            }
            else
            {
                var payload = new JsonObject();
                payload["id"] = JsonValue.CreateNumberValue(postId);
                payload["post_action_type_id"] = JsonValue.CreateNumberValue(2);
                res = await _http.PostJsonAsync("/post_actions.json", payload.Stringify(), true);
            }

            return new ApiOperationResult
            {
                Success = res.IsSuccess,
                ErrorMessage = res.ErrorMessage
            };
        }

        public async Task<List<SearchResultItem>> SearchAsync(string query)
        {
            var list = new List<SearchResultItem>();
            if (string.IsNullOrWhiteSpace(query))
            {
                return list;
            }

            HttpResponseData res = await _http.GetJsonAsync("/search.json?q=" + Uri.EscapeDataString(query.Trim()));
            if (!res.IsSuccess)
            {
                return list;
            }

            JsonObject root = JsonHelper.TryParseObject(res.Body);
            var topicTitles = new Dictionary<int, string>();
            JsonArray topics = JsonHelper.GetArray(root, "topics");
            if (topics != null)
            {
                foreach (IJsonValue tVal in topics)
                {
                    if (tVal != null && tVal.ValueType == JsonValueType.Object)
                    {
                        JsonObject tObj = tVal.GetObject();
                        topicTitles[JsonHelper.GetInt(tObj, "id")] = JsonHelper.GetString(tObj, "title");
                    }
                }
            }

            JsonArray posts = JsonHelper.GetArray(root, "posts");
            if (posts != null)
            {
                foreach (IJsonValue pVal in posts)
                {
                    if (pVal != null && pVal.ValueType == JsonValueType.Object)
                    {
                        JsonObject pObj = pVal.GetObject();
                        int tid = JsonHelper.GetInt(pObj, "topic_id");
                        string title;
                        if (!topicTitles.TryGetValue(tid, out title))
                        {
                            title = "主题 #" + tid;
                        }
                        list.Add(new SearchResultItem
                        {
                            TopicId = tid,
                            PostNumber = JsonHelper.GetInt(pObj, "post_number", 1),
                            TopicTitle = title,
                            Blurb = StripBasicHtml(JsonHelper.GetString(pObj, "blurb")),
                            Username = JsonHelper.GetString(pObj, "username"),
                            CreatedAt = JsonHelper.GetString(pObj, "created_at")
                        });
                    }
                }
            }

            return list;
        }

        public async Task<List<NotificationItem>> GetNotificationsAsync()
        {
            var list = new List<NotificationItem>();
            HttpResponseData res = await _http.GetJsonAsync("/notifications.json");
            if (!res.IsSuccess)
            {
                return list;
            }

            JsonObject root = JsonHelper.TryParseObject(res.Body);
            JsonArray arr = JsonHelper.GetArray(root, "notifications");
            if (arr != null)
            {
                foreach (IJsonValue val in arr)
                {
                    if (val != null && val.ValueType == JsonValueType.Object)
                    {
                        JsonObject obj = val.GetObject();
                        JsonObject data = JsonHelper.GetObject(obj, "data");
                        list.Add(new NotificationItem
                        {
                            Id = JsonHelper.GetInt(obj, "id"),
                            NotificationType = JsonHelper.GetInt(obj, "notification_type"),
                            Read = JsonHelper.GetBool(obj, "read"),
                            TopicId = JsonHelper.GetInt(obj, "topic_id"),
                            PostNumber = JsonHelper.GetInt(obj, "post_number", 1),
                            TopicTitle = JsonHelper.GetString(data, "topic_title", JsonHelper.GetString(obj, "fancy_title")),
                            ActingUsername = JsonHelper.GetString(data, "original_username", JsonHelper.GetString(data, "display_username")),
                            CreatedAt = JsonHelper.GetString(obj, "created_at")
                        });
                    }
                }
            }

            return list;
        }

        public static string StripBasicHtml(string html)
        {
            if (string.IsNullOrWhiteSpace(html))
            {
                return "";
            }
            var sb = new StringBuilder(html.Length);
            bool insideTag = false;
            for (int i = 0; i < html.Length; i++)
            {
                char c = html[i];
                if (c == '<')
                {
                    insideTag = true;
                }
                else if (c == '>')
                {
                    insideTag = false;
                }
                else if (!insideTag)
                {
                    sb.Append(c);
                }
            }
            return System.Net.WebUtility.HtmlDecode(sb.ToString()).Trim();
        }
    }
}
