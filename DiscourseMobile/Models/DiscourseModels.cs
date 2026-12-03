using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace DiscourseMobile.Models
{
    public class CategoryItem
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Slug { get; set; }
        public string ColorHex { get; set; }
        public string Description { get; set; }
        public int TopicCount { get; set; }
        public int ParentCategoryId { get; set; }

        public string DisplayTitle
        {
            get { return ParentCategoryId > 0 ? "  ↳ " + Name : Name; }
        }
    }

    public class TopicSummary
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Slug { get; set; }
        public int PostsCount { get; set; }
        public int ReplyCount { get; set; }
        public int Views { get; set; }
        public int LikeCount { get; set; }
        public bool Pinned { get; set; }
        public bool Closed { get; set; }
        public int CategoryId { get; set; }
        public string CategoryName { get; set; }
        public string CategoryColorHex { get; set; }
        public string AuthorUsername { get; set; }
        public string LastPosterUsername { get; set; }
        public string LastPostedAt { get; set; }
        public string Excerpt { get; set; }
        public List<string> Tags { get; set; }

        public TopicSummary()
        {
            Tags = new List<string>();
        }

        public string RelativeTime
        {
            get { return JsonHelper.FormatRelativeTime(LastPostedAt); }
        }

        public string StatsLine
        {
            get
            {
                string prefix = "";
                if (Pinned) prefix += "[置顶] ";
                if (Closed) prefix += "[已关闭] ";
                string user = !string.IsNullOrEmpty(AuthorUsername) ? AuthorUsername : LastPosterUsername;
                return prefix + user + " · " + ReplyCount + " 回复 · " + Views + " 浏览 · " + RelativeTime;
            }
        }

        public string TagsSummary
        {
            get { return Tags != null && Tags.Count > 0 ? "#" + string.Join("  #", Tags) : ""; }
        }
    }

    public class TopicDetail
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Slug { get; set; }
        public int CategoryId { get; set; }
        public string CategoryName { get; set; }
        public int PostsCount { get; set; }
        public int Views { get; set; }
        public int LikeCount { get; set; }
        public bool Closed { get; set; }
        public List<string> Tags { get; set; }
        public List<int> StreamPostIds { get; set; }
        public List<PostItem> Posts { get; set; }

        public TopicDetail()
        {
            Tags = new List<string>();
            StreamPostIds = new List<int>();
            Posts = new List<PostItem>();
        }
    }

    public class PostItem : INotifyPropertyChanged
    {
        private bool _likedByMe;
        private int _likeCount;

        public int Id { get; set; }
        public int TopicId { get; set; }
        public int PostNumber { get; set; }
        public string Username { get; set; }
        public string DisplayName { get; set; }
        public string AvatarTemplate { get; set; }
        public string CreatedAt { get; set; }
        public string CookedHtml { get; set; }
        public string RawMarkdown { get; set; }
        public int ReplyToPostNumber { get; set; }
        public string ReplyToUsername { get; set; }
        public bool CanEdit { get; set; }
        public bool CanDelete { get; set; }
        public bool IsStaff { get; set; }

        public bool LikedByMe
        {
            get { return _likedByMe; }
            set
            {
                if (_likedByMe != value)
                {
                    _likedByMe = value;
                    OnPropertyChanged("LikedByMe");
                    OnPropertyChanged("LikeButtonText");
                }
            }
        }

        public int LikeCount
        {
            get { return _likeCount; }
            set
            {
                if (_likeCount != value)
                {
                    _likeCount = value;
                    OnPropertyChanged("LikeCount");
                    OnPropertyChanged("LikeButtonText");
                }
            }
        }

        public string AuthorHeader
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(DisplayName) &&
                    !string.Equals(DisplayName, Username, StringComparison.OrdinalIgnoreCase))
                {
                    return DisplayName + " (@" + Username + ")";
                }
                return "@" + Username;
            }
        }

        public string FloorAndTime
        {
            get
            {
                string replyHint = ReplyToPostNumber > 0
                    ? " · 回复 #" + ReplyToPostNumber + (string.IsNullOrEmpty(ReplyToUsername) ? "" : " @" + ReplyToUsername)
                    : "";
                return "#" + PostNumber + " · " + JsonHelper.FormatRelativeTime(CreatedAt) + replyHint;
            }
        }

        public string LikeButtonText
        {
            get
            {
                string heart = LikedByMe ? "♥ " : "♡ ";
                return heart + (LikeCount > 0 ? LikeCount.ToString() : "赞");
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public class NotificationItem
    {
        public int Id { get; set; }
        public int NotificationType { get; set; }
        public bool Read { get; set; }
        public int TopicId { get; set; }
        public int PostNumber { get; set; }
        public string TopicTitle { get; set; }
        public string ActingUsername { get; set; }
        public string CreatedAt { get; set; }

        public string TypeLabel
        {
            get
            {
                switch (NotificationType)
                {
                    case 1: return "提及了你";
                    case 2: return "回复了你";
                    case 3: return "引用了你";
                    case 5: return "赞了你的帖子";
                    case 6: return "发送了私信";
                    case 9: return "回复了主题";
                    case 12: return "授予了徽章";
                    default: return "新动态";
                }
            }
        }

        public string SummaryLine
        {
            get
            {
                string unreadDot = Read ? "" : "● ";
                string actor = string.IsNullOrEmpty(ActingUsername) ? "系统" : "@" + ActingUsername;
                return unreadDot + actor + " " + TypeLabel + " · " + JsonHelper.FormatRelativeTime(CreatedAt);
            }
        }
    }

    public class SearchResultItem
    {
        public int TopicId { get; set; }
        public int PostNumber { get; set; }
        public string TopicTitle { get; set; }
        public string Blurb { get; set; }
        public string Username { get; set; }
        public string CreatedAt { get; set; }

        public string MetaLine
        {
            get { return "@" + Username + " · #" + PostNumber + " · " + JsonHelper.FormatRelativeTime(CreatedAt); }
        }
    }

    public class CurrentUserInfo
    {
        public int Id { get; set; }
        public string Username { get; set; }
        public string Name { get; set; }
        public string AvatarTemplate { get; set; }
        public int UnreadNotifications { get; set; }
    }

    public class ApiOperationResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public int CreatedTopicId { get; set; }
        public int CreatedPostNumber { get; set; }
    }
}
